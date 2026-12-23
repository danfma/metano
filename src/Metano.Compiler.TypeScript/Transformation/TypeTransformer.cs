using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using Metano.Annotations;
using Metano.Compiler;
using Metano.Compiler.Analysis;
using Metano.Compiler.Caching;
using Metano.Compiler.Diagnostics;
using Metano.Compiler.Extraction;
using Metano.Compiler.Frontend.Roslyn;
using Metano.Compiler.IR;
using Metano.Compiler.Mappings;
using Metano.Compiler.TypeScript.Analysis;
using Metano.Compiler.TypeScript.AST;
using Metano.Compiler.TypeScript.Bridge;
using Metano.Compiler.TypeScript.Caching;
using Metano.Compiler.TypeScript.Transformation.Json;
using Metano.Packaging.Dependencies;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.TypeScript.Transformation;

/// <summary>
/// Transforms C# types annotated with [Transpile] into TypeScript AST source files.
/// Receives both the shared <see cref="IrCompilation"/> (canonical input from the
/// active source frontend) and the underlying Roslyn <see cref="Compilation"/> the
/// legacy bridges still walk. Fields the frontend already populates are read off
/// the IR; everything else falls back to Roslyn during the incremental migration.
/// </summary>
public sealed class TypeTransformer(IrCompilation ir, Compilation compilation)
{
    private readonly List<MetanoDiagnostic> _diagnostics = [];

    /// <summary>
    /// Guards <see cref="_diagnostics"/> against parallel writes from the
    /// per-group transformation loop (#21 — parallel TypeTransformer).
    /// Adds happen sparsely (one per diagnostic-worthy event), so a
    /// simple lock keeps order stable without the overhead of swapping
    /// the backing list to a concurrent collection.
    /// </summary>
    private readonly object _diagnosticsLock = new();

    /// <summary>
    /// How many diagnostics the group being transformed on this thread reported, deduplicated
    /// ones included. A group transforms on one thread, so the count tells whether its output
    /// must not be reused: a reused group does not run, and its diagnostics would vanish (#785).
    /// The count is attributed to the group whose transform runs on the reporting thread, not
    /// to the type the diagnostic names, so a diagnostic about another type counts for the
    /// group that triggered it.
    /// </summary>
    [ThreadStatic]
    private static int t_groupDiagnosticCount;

    private readonly System.Collections.Concurrent.ConcurrentDictionary<
        string,
        string
    > _cachedFileContents = new(StringComparer.Ordinal);

    private readonly SortedDictionary<string, string> _crossPackageDependencies = new(
        StringComparer.Ordinal
    );

    private GroupTransformFacts? _groupFacts;

    /// <summary>
    /// Per group (<see cref="GroupKey"/>), the project type each name shared by two
    /// top-level project types binds in that file (#743), resolved before the groups
    /// transform so the parallel pass only reads it.
    /// </summary>
    private IReadOnlyDictionary<
        string,
        IReadOnlyDictionary<string, IrTranspilableTypeRef>
    > _sameNameBindings =
        new Dictionary<string, IReadOnlyDictionary<string, IrTranspilableTypeRef>>();

    /// <summary>
    /// The compilation's <c>global using</c> aliases, read once before the groups
    /// transform (<see cref="UsingAliasResolver.GlobalAliases"/>).
    /// </summary>
    private IReadOnlyList<UsingAlias>? _globalAliases;

    private string? _groupCacheFingerprint;

    /// <summary>
    /// Forwarded to <see cref="TypeScriptTransformContext.UseIrBodiesWhenCovered"/>.
    /// Always <c>true</c> in production — the IR pipeline is the only path for
    /// method-body lowering now that the legacy transformers are gone. Kept as
    /// an init-only kill switch so a regression test can intentionally bypass
    /// the IR bridges and confirm the type-emission code skips the type
    /// without crashing.
    /// </summary>
    public bool UseIrBodiesWhenCovered { get; init; } = true;

    /// <summary>
    /// Forwarded to <see cref="BarrelFileGenerator.Generate"/>. When
    /// <c>true</c>, the generator emits <c>src/index.ts</c> mirroring
    /// the C# namespace hierarchy via <c>export namespace</c> blocks
    /// (opt-in; see ADR-0006 + issue #22).
    /// </summary>
    public bool NamespaceBarrels { get; init; }

    /// <summary>
    /// When <c>true</c>, <see cref="ApplyInterfacePrefixStrip"/>
    /// rewrites every interface entry in
    /// <see cref="IrCompilation.TypeNamesBySymbol"/> whose C# name
    /// matches <c>^I[A-Z]</c>, dropping the leading <c>I</c>.
    /// Collisions with sibling types in the same namespace keep the
    /// prefix and raise <c>MS0017</c>. Explicit
    /// <c>[Name(TypeScript, "…")]</c> overrides win over the strip.
    /// Opt-in via <c>--strip-interface-prefix</c>.
    /// </summary>
    public bool StripInterfacePrefix { get; init; }

    /// <summary>
    /// How a C# <c>using</c> is emitted (FR-111); forwarded to the extraction context
    /// (<see cref="TypeScriptTransformContext.UsingLowering"/>).
    /// </summary>
    public UsingLowering UsingLowering { get; init; }

    /// <summary>
    /// The single decision point for the text of every module specifier this run
    /// prints, shared by the import collector's ordering and every
    /// <see cref="Printer"/> (spec 004 Amendment A1).
    /// </summary>
    public ModuleSpecifierRenderer ModuleSpecifiers => ModuleSpecifierRenderer.Default;

    /// <summary>
    /// Output directory for the active run, supplied by the host
    /// (<see cref="Metano.Compiler.TranspilerHost"/>) so the per-group
    /// cache (ADR-0023) can live next to the generated <c>.ts</c> files.
    /// <c>null</c> disables the per-group skip path — useful for unit
    /// tests that drive the transformer with no on-disk side effects.
    /// </summary>
    public string? CacheOutputDir { get; init; }

    /// <summary>
    /// File-prefix block applied by the host at emit time. When set,
    /// per-group cache hits strip it from the disk content before
    /// re-publishing — the host re-applies the prefix on the next
    /// write so storing the prefixed form would double it.
    /// </summary>
    public string? CacheFilePrefix { get; init; }

    /// <summary>
    /// Target configuration fingerprint that participates in the
    /// per-group cache key (combines <c>NamespaceBarrels</c>,
    /// <c>StripInterfacePrefix</c>, and the host's <c>FilePrefix</c>).
    /// A flag flip invalidates the entire group cache file even when
    /// individual closure hashes still match.
    /// </summary>
    public string? CacheConfigurationFingerprint { get; init; }

    /// <summary>
    /// On a per-group cache hit (ADR-0023) the transformer reuses the
    /// content already on disk: stub <c>TsSourceFile</c>s flow
    /// through barrel + cyclic detection, but the printed output for
    /// those paths comes straight from disk so the next emit
    /// pass writes the same bytes back instead of corrupting the
    /// real file with the stub's empty body.
    /// </summary>
    public IReadOnlyDictionary<string, string> CachedFileContents => _cachedFileContents;

    /// <summary>
    /// Diagnostics collected during transformation. Includes warnings about unsupported
    /// language features and other issues that the user should know about.
    /// </summary>
    public IReadOnlyList<MetanoDiagnostic> Diagnostics => _diagnostics;

    /// <summary>
    /// Maps each cross-package npm name that was actually referenced during
    /// transformation to its npm version specifier (<c>^Major.Minor.Patch</c>, or
    /// <c>workspace:*</c> when the source assembly has no explicit version). Drained
    /// from <see cref="TypeMappingContext.CrossPackageDependencies"/> at the end of <c>TransformAll</c>
    /// and surfaced to the CLI driver so the package.json writer can merge the entries
    /// into <c>dependencies</c>.
    /// </summary>
    public IReadOnlyDictionary<string, string> CrossPackageDependencies =>
        _crossPackageDependencies;

    /// <summary>
    /// The constructor access facts and the claim results of the classes this
    /// transform emits (spec 013 FR-004), created by the setup phase of
    /// <see cref="TransformAll"/>.
    /// </summary>
    private GroupTransformFacts GroupFacts =>
        _groupFacts
        ?? throw new InvalidOperationException(
            "The overload claims are not yet initialized — TransformAll() must complete "
                + "its setup phase before any per-type helper runs."
        );

    private TsOverloadClaimsRegistry OverloadClaims => GroupFacts.OverloadClaims;

    /// <summary>
    /// Thread-safe sink for diagnostic emission (#218 / #226). Every
    /// producer routes through this single locked entry-point so the
    /// per-group parallel transform loop and any future parallel-emit
    /// PR cannot corrupt the list. Open
    /// <see cref="Metano.Compiler.Extraction.ExtractionDiagnostics"/>
    /// against this method instead of <c>_diagnostics.Add</c> so the
    /// walker's MS0024 reports share the same lock. The same IR is
    /// extracted more than once per type (runtime-requirement scan, then
    /// emission), so an identical diagnostic at the same location is kept
    /// once.
    /// </summary>
    internal void ReportDiagnostic(MetanoDiagnostic diagnostic)
    {
        t_groupDiagnosticCount++;

        lock (_diagnosticsLock)
        {
            if (!_diagnostics.Contains(diagnostic) && !IsSecondUnreifiableReadAt(diagnostic))
                _diagnostics.Add(diagnostic);
        }
    }

    /// <summary>One MS0054 per source location, whichever read of it is reported first.</summary>
    private bool IsSecondUnreifiableReadAt(MetanoDiagnostic diagnostic) =>
        diagnostic is { Code: DiagnosticCodes.UnreifiableTypeParameter, Location: { } location }
        && _diagnostics.Any(reported =>
            reported.Code == diagnostic.Code && location.Equals(reported.Location)
        );

    /// <summary>
    /// Emits the nested types of <paramref name="parent"/>. One declared at module level
    /// (<see cref="NestedTypeHoisting"/>) goes to <paramref name="moduleLocal"/>, which
    /// places it before or after the module-level owner's declarations by its load-time
    /// dependencies (<see cref="ModuleLocalPlacement"/>) once the owner is built
    /// (<see cref="BuildTypeStatements"/>):
    /// <list type="bullet">
    ///   <item>a <c>private</c> one (#412) is not part of the container's surface: it is
    ///   declared unexported under <see cref="ModuleLocalNaming"/>'s identifier, so
    ///   neither the barrel nor the package exposes it;</item>
    ///   <item>a hoisted one (spec 011 FR-040) is declared the same way and reached
    ///   through its container (<see cref="ExposeHoistedNestedTypes"/>), so
    ///   <c>Outer.Inner</c> reads as in C# without the IIFE a namespace compiles
    ///   to.</item>
    /// </list>
    /// Every other nested type becomes a member of the owner's
    /// <see cref="CompanionNamespace"/>, added to <paramref name="statements"/>, where
    /// the owner's declarations start at <paramref name="ownerStart"/>.
    /// </summary>
    private void TransformNestedTypes(
        INamedTypeSymbol parent,
        List<TsTopLevel> statements,
        int ownerStart,
        ModuleLocalDeclarations moduleLocal,
        IrToTsBridgeContext lowering,
        List<PendingClassDecoration>? classTargets = null,
        IReadOnlyList<string>? namespacePath = null
    )
    {
        var nested = parent.GetTypeMembers().Where(ShouldEmitNestedType).ToList();

        if (nested.Count == 0)
            return;

        var parentName = Context.ResolveTsName(parent);
        var companion = new CompanionNamespace(
            parentName,
            // A module-local owner is itself unexported.
            exported: !Context.NestedTypes.IsModuleLevel(parent)
        );
        IReadOnlyList<string> nestedNamespacePath = [.. (namespacePath ?? []), parentName];

        foreach (var nestedType in nested)
        {
            if (Context.NestedTypes.CollidesWithCompanionConst(nestedType))
            {
                ReportNestedTypeOfBrandedType(nestedType);

                continue;
            }

            // Use BuildTypeStatements directly so the nested type's declarations are
            // emitted without going through the file-grouping pipeline. Imports and
            // path computation are the parent file's responsibility (the parent's
            // ImportCollector already walks these statements).
            if (!Context.NestedTypes.IsModuleLevel(nestedType))
            {
                BuildTypeStatements(
                    nestedType,
                    companion.SinkFor(nestedType),
                    lowering,
                    moduleLocal: moduleLocal,
                    classTargets: classTargets,
                    namespacePath: nestedNamespacePath
                );

                continue;
            }

            BuildModuleLocalTypeStatements(
                nestedType,
                moduleLocal.SinkFor(nestedType),
                moduleLocal,
                lowering,
                classTargets
            );

            if (Context.NestedTypes.GuardsStayWithOwner(nestedType))
                EmitOwnerMemberGuards(nestedType, companion.SinkFor(nestedType));
        }

        companion.PlaceAround(statements, ownerStart);
        ExposeHoistedNestedTypes(parent, statements, moduleLocal);
    }

    private void ReportNestedTypeOfBrandedType(INamedTypeSymbol nestedType) =>
        ReportDiagnostic(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Error,
                DiagnosticCodes.UnsupportedFeature,
                $"'{nestedType.ToDisplayString()}' is not supported: the const of a [Branded] "
                    + "type cannot merge with the namespace of its nested types. Declare it "
                    + "beside the type.",
                nestedType.Locations.FirstOrDefault()
            )
        );

    /// <summary>
    /// The guards of a nested enum declared at module level, as members of its owner's
    /// namespace. A closed owner lowered to a union exports a <c>const</c>, which a
    /// namespace holding values cannot merge with (TS2300), so they are reported.
    /// </summary>
    private void EmitOwnerMemberGuards(INamedTypeSymbol nestedType, List<TsTopLevel> sink)
    {
        if (!Context.ClosedFamilies.IsLowered(nestedType.ContainingType))
        {
            sink.AddRange(new TypeGuardBuilder(Context).GenerateAsOwnerMember(nestedType));

            return;
        }

        ReportDiagnostic(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Error,
                DiagnosticCodes.UnsupportedFeature,
                $"The guards of '{nestedType.ToDisplayString()}' are not supported: the const of "
                    + "a closed type lowered to a union cannot merge with the namespace that "
                    + "holds them. Declare the enum beside the type.",
                nestedType.Locations.FirstOrDefault()
            )
        );
    }

    /// <summary>
    /// Reaches the exposed hoisted nested types of <paramref name="parent"/> through it:
    /// a static getter per value (<c>static get Inner() { return Outer$Inner; }</c>,
    /// pure and free of load order, where a <c>static readonly</c> copy would read a
    /// nested class declared after the owner), and, on the module-level owner, an
    /// erased <c>declare namespace</c> aliasing every exposed type at any depth
    /// (<c>type Inner = Outer$Inner;</c>), so <c>Outer.Inner</c> stays a type.
    /// </summary>
    private void ExposeHoistedNestedTypes(
        INamedTypeSymbol parent,
        List<TsTopLevel> statements,
        ModuleLocalDeclarations moduleLocal
    )
    {
        var exposed = moduleLocal.ExposedIn(parent);

        if (exposed.Count == 0)
            return;

        var parentName = Context.ResolveTsName(parent);

        // A closed type lowered to a union declares its runtime class as
        // `Name$Base` (spec 010 FR-C5); the namespace still merges with `Name`.
        var runtimeName = parentName + ClosedFamilyLowering.RuntimeClassSuffix;

        var index = statements.FindIndex(statement =>
            statement is TsClass cls && (cls.Name == parentName || cls.Name == runtimeName)
        );

        if (index < 0)
        {
            throw new InvalidOperationException(
                $"'{parent.ToDisplayString()}' hoists its nested types but emitted no class "
                    + $"'{parentName}' to expose them through."
            );
        }

        var owner = (TsClass)statements[index];

        var inherited = new InheritedNestedGetters(InheritedNestedGetterNames(parent));

        statements[index] = owner with
        {
            Members =
            [
                .. owner.Members,
                .. exposed.SelectMany(nested => GettersOf(nested, inherited)),
            ],
        };

        // A module-level parent is aliased by its owner's namespace (TypeAliasOf); a
        // top-level one, or a member of a companion namespace, declares its own.
        if (!Context.NestedTypes.IsModuleLevel(parent))
        {
            statements.Insert(
                index + 1,
                new TsNamespaceDeclaration(
                    parentName,
                    Functions: [],
                    Exported: owner.Exported || owner.Name == runtimeName,
                    Members: TypeAliasesOf(exposed, moduleLocal),
                    Declare: true
                )
            );
        }
    }

    /// <summary>
    /// The getters of <paramref name="nested"/> on its container: its value, and its
    /// runtime type descriptor literal (<c>Outer.Kind$runtimeType</c>, spec 011 FR-018).
    /// </summary>
    private static IEnumerable<TsGetterMember> GettersOf(
        HoistedNestedType nested,
        InheritedNestedGetters inherited
    )
    {
        var jsdoc = VisibilityTagOf(nested.Symbol);

        if (nested.HasValue)
            yield return inherited.Getter(nested.Name, nested.DeclaredName, jsdoc);

        if (nested.DescriptorName is { } descriptor)
        {
            yield return inherited.Getter(
                $"{nested.Name}{IrToTsRuntimeTypeReferences.ExportSuffix}",
                descriptor,
                jsdoc
            );
        }
    }

    /// <summary>
    /// The visibility tag of the declarations that expose a hoisted nested type:
    /// <c>/** @internal *&#47;</c> for an internal one, as for a member (FR-049, #474).
    /// </summary>
    private static TsJSDoc? VisibilityTagOf(INamedTypeSymbol nested) =>
        IrToTsVisibilityMapper.Map(IrVisibilityMapper.MapMember(nested)).JSDoc;

    /// <summary>
    /// The static getters the base classes of <paramref name="type"/> declare for their
    /// own exposed hoisted nested types, by the rule <see cref="GettersOf"/> emits them.
    /// </summary>
    private HashSet<string> InheritedNestedGetterNames(INamedTypeSymbol type)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);

        for (var baseType = type.BaseType; baseType is not null; baseType = baseType.BaseType)
        {
            var definition = baseType.OriginalDefinition;

            if (!DeclaresNestedGetters(definition))
                continue;

            foreach (var nested in definition.GetTypeMembers().Where(IsExposedHoisted))
                names.UnionWith(NestedGetterNames(nested));
        }

        return names;
    }

    private bool DeclaresNestedGetters(INamedTypeSymbol type) =>
        Context.NestedTypes.Emits(type) && Context.NestedTypes.IsExposed(type);

    private bool IsExposedHoisted(INamedTypeSymbol nested) =>
        Context.NestedTypes.IsModuleLevel(nested)
        && !SymbolHelper.IsContainerPrivateNestedType(nested);

    private IEnumerable<string> NestedGetterNames(INamedTypeSymbol nested)
    {
        var name = Context.ResolveOwnTsName(nested);

        if (nested.TypeKind is TypeKind.Class or TypeKind.Struct or TypeKind.Enum)
            yield return name;

        var hasDescriptor =
            nested.TypeKind
                is TypeKind.Enum
                    or TypeKind.Interface
                    or TypeKind.Class
                    or TypeKind.Struct
            && Context.RuntimeTypes.Reaches(RuntimeTypeReachability.KeyOf(nested));

        if (hasDescriptor)
            yield return $"{name}{IrToTsRuntimeTypeReferences.ExportSuffix}";
    }

    private static IReadOnlyList<TsTopLevel> TypeAliasesOf(
        IReadOnlyList<HoistedNestedType> exposed,
        ModuleLocalDeclarations moduleLocal
    ) => [.. exposed.SelectMany(nested => TypeAliasOf(nested, moduleLocal))];

    /// <summary>
    /// <c>type Inner&lt;T&gt; = Outer$Inner&lt;T&gt;;</c>, followed by
    /// <c>namespace Inner { … }</c> for the types exposed under it.
    /// </summary>
    private static IEnumerable<TsTopLevel> TypeAliasOf(
        HoistedNestedType nested,
        ModuleLocalDeclarations moduleLocal
    )
    {
        var typeArguments = nested
            .TypeParameters?.Select(parameter => (TsType)new TsNamedType(parameter.Name))
            .ToList();

        yield return new TsTypeAlias(
            nested.Name,
            new TsNamedType(nested.DeclaredName, typeArguments),
            TypeParameters: nested.TypeParameters,
            JSDoc: VisibilityTagOf(nested.Symbol)
        );

        var children = moduleLocal.ExposedIn(nested.Symbol);

        if (children.Count > 0)
        {
            yield return new TsNamespaceDeclaration(
                nested.Name,
                Functions: [],
                Members: TypeAliasesOf(children, moduleLocal)
            );
        }
    }

    private void BuildModuleLocalTypeStatements(
        INamedTypeSymbol type,
        List<TsTopLevel> sink,
        ModuleLocalDeclarations moduleLocal,
        IrToTsBridgeContext lowering,
        List<PendingClassDecoration>? classTargets = null
    )
    {
        var declarations = new List<TsTopLevel>();

        BuildTypeStatements(
            type,
            declarations,
            lowering,
            moduleLocal: moduleLocal,
            classTargets: classTargets,
            namespacePath: []
        );
        sink.AddRange(declarations.Select(WithoutExport));

        if (
            Context.NestedTypes.IsExposed(type)
            && HoistedNestedTypeOf(type, declarations) is { } hoisted
        )
            moduleLocal.Expose(type.ContainingType!, hoisted);
    }

    /// <summary>
    /// How the hoisted <paramref name="type"/> is reached through its container, read
    /// from its declarations: a class or an enum object carries a value, and the
    /// declaration's type parameters are the alias's.
    /// </summary>
    private HoistedNestedType? HoistedNestedTypeOf(
        INamedTypeSymbol type,
        IReadOnlyList<TsTopLevel> declarations
    )
    {
        var declaredName = Context.ResolveTsName(type);

        var named = declarations
            .Where(statement => DeclaredNameOf(statement) == declaredName)
            .ToList();

        if (named.Count == 0)
            return null;

        var hasValue = named.Any(statement => statement is TsClass or TsConstObject);
        var descriptorName = $"{declaredName}{IrToTsRuntimeTypeReferences.ExportSuffix}";

        var hasDescriptor = type.TypeKind is TypeKind.Class or TypeKind.Struct
            ? new RuntimeTypeEmitter(Context).WillDescribeClass(type, declarations)
            : declarations.Any(statement => DeclaredNameOf(statement) == descriptorName);

        var typeParameters = named
            .Select(TypeParametersOf)
            .FirstOrDefault(parameters => parameters is not null);

        return new HoistedNestedType(
            Context.ResolveOwnTsName(type),
            declaredName,
            type,
            hasValue,
            typeParameters,
            hasDescriptor ? descriptorName : null
        );
    }

    private static string? DeclaredNameOf(TsTopLevel statement) =>
        statement switch
        {
            TsClass declaration => declaration.Name,
            TsInterface declaration => declaration.Name,
            TsTypeAlias declaration => declaration.Name,
            TsConstObject declaration => declaration.Name,
            TsTopLevelStatement { Inner: TsVariableDeclaration variable } => variable.Name,
            _ => null,
        };

    private static IReadOnlyList<TsTypeParameter>? TypeParametersOf(TsTopLevel statement) =>
        statement switch
        {
            TsClass { TypeParameters.Count: > 0 } declaration => declaration.TypeParameters,
            TsInterface { TypeParameters.Count: > 0 } declaration => declaration.TypeParameters,
            TsTypeAlias { TypeParameters.Count: > 0 } declaration => declaration.TypeParameters,
            _ => null,
        };

    private static TsTopLevel WithoutExport(TsTopLevel statement) =>
        statement switch
        {
            TsClass declaration => declaration with { Exported = false },
            TsInterface declaration => declaration with { Exported = false },
            TsTypeAlias declaration => declaration with { Exported = false },
            TsFunction declaration => declaration with { Exported = false },
            TsConstObject declaration => declaration with { Exported = false },
            TsNamespaceDeclaration declaration => declaration with { Exported = false },
            TsTopLevelStatement { Inner: TsVariableDeclaration variable } declaration =>
                declaration with
                {
                    Inner = variable with { Exported = false },
                },
            // Statements with no `export` modifier of their own (side-effect
            // registrations, imports) pass through unchanged.
            _ => statement,
        };

    /// <summary>
    /// Whether a nested type is emitted (<see cref="NestedTypeHoisting.Emits"/>):
    /// whenever it is transpilable, whatever its C# accessibility. The barrel
    /// re-exports only the top-level parent, so a non-public nested type never gets
    /// its own barrel entry.
    /// </summary>
    private bool ShouldEmitNestedType(INamedTypeSymbol type) =>
        NestedTypeHoisting.IsEmitted(type, _assemblyWideTranspile, _currentAssembly);

    /// <summary>
    /// Discovers all types with [Transpile] and transforms each into a TsSourceFile.
    /// Generates namespace-based folder structure and index.ts barrel files.
    /// </summary>
    public IReadOnlyList<TsSourceFile> TransformAll()
    {
        // Body extraction (which spawns the queryable-tree walker)
        // happens here, not in the frontend — open the MS0024 sink
        // around the whole transform so reports from the walker
        // (issue #218) land in this transformer's diagnostics list
        // and surface through the host's standard merge with
        // <c>ir.Diagnostics</c>. The named using documents the
        // scope's purpose; it has no other read site.
        // Route through ReportDiagnostic so MS0024 reports from the
        // parallel per-group transform share the same lock the
        // rest of the transformer uses — bare-list binding would
        // mean two distinct monitors over one non-thread-safe list.
        using var extractionDiagnosticSink = ExtractionDiagnostics.Open(ReportDiagnostic);

        // A placeholder that drops code is an error on this target (W9-13).
        using var droppedCodePolicy = DroppedCodeDiagnostics.Use(
            new DroppedCodePolicy(MetanoDiagnosticSeverity.Error, "JavaScript")
        );

        _currentAssembly = compilation.Assembly;

        // The frontend already detects [assembly: TranspileAssembly] (semantic model
        // first, syntax-tree fallback for inline test compilations) — read it off the
        // IR rather than redoing the same probe.
        _assemblyWideTranspile = ir.AssemblyWideTranspile;

        // Copy the frontend-produced map so any in-transformer
        // rewrites (e.g., StripInterfacePrefix) stay scoped to this
        // run without mutating the shared IR.
        var typeNamesBySymbol = ir.TypeNamesBySymbol is null
            ? new Dictionary<string, string>(StringComparer.Ordinal)
            : new Dictionary<string, string>(ir.TypeNamesBySymbol, StringComparer.Ordinal);

        // Frontend owns discovery now — read the ordered entry list off the
        // IR and project it back to raw symbols for the existing per-type
        // emission helpers (GroupTypesByFile, BuildTypeStatements). The
        // synthetic-Program flag + the separate EntryPoint record carry the
        // routing metadata that used to live on the target-side
        // `_syntheticEntryPoint` field.
        var transpilableTypeEntries = ir.TranspilableTypeEntries
            ?? Array.Empty<IrTranspilableTypeEntry>();
        var transpilableTypes = transpilableTypeEntries.Select(e => e.Symbol).ToList();

        // Clone the frontend-produced TranspilableTypes map so the
        // strip pass (and any future in-transformer renamer) can
        // rewrite entries without mutating the shared IR.
        var transpilableTypesDict = ir.TranspilableTypes is null
            ? new Dictionary<string, IrTranspilableTypeRef>(StringComparer.Ordinal)
            : new Dictionary<string, IrTranspilableTypeRef>(
                ir.TranspilableTypes,
                StringComparer.Ordinal
            );

        // Opt-in `I`-prefix strip runs once per transform, mutating
        // both name dictionaries so every downstream consumer
        // (ResolveTsName, file-name derivation, the import collector
        // that walks IrTranspilableTypeRef) sees the same rewritten
        // identifier. The rename dictionary also feeds
        // IrToTsTypeMapper.NamedTypeRenames so emitted type
        // references at usage sites (method parameters, property
        // types, generic arguments) pick up the stripped identifier
        // at the emit boundary.
        var nameRenames = new Dictionary<string, string>(StringComparer.Ordinal);
        if (StripInterfacePrefix)
            ApplyInterfacePrefixStrip(
                transpilableTypes,
                typeNamesBySymbol,
                transpilableTypesDict,
                nameRenames,
                _diagnostics
            );

        ApplyStrictModeEscape(
            transpilableTypes,
            typeNamesBySymbol,
            transpilableTypesDict,
            nameRenames
        );

        // Build the explicit per-compilation context that replaces TypeMapper statics.
        // Omit the optional misses sink so the context provisions a ConcurrentHashSet;
        // the context always owns its CrossPackageDependencyLedger. Both are thread-safe
        // because the per-group transform loop below fans out across worker threads.
        var typeMappingContext = new TypeMappingContext(
            ir.BclExports,
            ir.CrossAssemblyOrigins,
            ir.AssembliesNeedingEmitPackage
        );

        // All callers now use the explicit TypeMappingContext — no static assignment needed.

        _pathNaming = new PathNaming(ir.LocalRootNamespace);

        var declarativeMappings = DeclarativeMappingRegistry.FromIr(ir);

        // The barrel-scope claims of the module-function fast paths (spec 013
        // FR-032) run once per transform, before the export registry, so the
        // registry, the emission and every call site spell the same names.
        // The claims read shape-only extracted IR, whose type mapping stages
        // no cross-package dependency.
        var moduleFunctionClaims = TsModuleFunctionClaims.Compute(
            compilation,
            _currentAssembly,
            IrTypeOriginResolverFactory.CreateUnrecorded(typeMappingContext)
        );

        foreach (var finding in moduleFunctionClaims.Findings)
            ReportDiagnostic(finding);

        var (erasableFunctionExports, synthesizedAliasesByFile) = BuildNoContainerFunctionExports(
            transpilableTypes,
            transpilableTypesDict,
            typeNamesBySymbol,
            ir.BclExports,
            ir.ExternalImports,
            ir.CrossAssemblyOrigins,
            compilation,
            ReportDiagnostic,
            typeMappingContext,
            moduleFunctionClaims
        );

        // [PlainObject] types a polymorphic JSON hierarchy tests with a
        // synthesized guard (FR-019): their `isT` is emitted and resolved
        // like a [GenerateGuard] one.
        var structuralGuards = JsonStructuralGuardTargets.Collect(
            transpilableTypes,
            _assemblyWideTranspile,
            _currentAssembly
        );

        // The runtime type descriptors (spec 011 D29): one sequential phase over
        // the frontend's questions, before any group lowers a body, so every
        // group agrees and a warm group cache keeps the phase's diagnostics.
        var emittedTypes = transpilableTypes.SelectMany(WithEmittedNestedTypes).ToList();
        var unemittedBackstop = ir.UnemittedTypes is { Count: > 0 }
            ? new UnemittedTypeBackstop(ir.UnemittedTypes, ir.Diagnostics)
            : null;

        TypeScriptTransformContext NewContext(
            RuntimeTypeReachabilityResult reachability,
            IReadOnlyDictionary<INamedTypeSymbol, JsonContextPlan?> jsonPlans
        ) =>
            new TypeScriptTransformContext(
                compilation,
                _currentAssembly,
                _assemblyWideTranspile,
                transpilableTypesDict,
                ir.ExternalImports,
                ir.BclExports,
                typeNamesBySymbol,
                MergeGuardableTypeKeys(ir.GuardableTypeKeys, structuralGuards),
                _pathNaming,
                declarativeMappings,
                ReportDiagnostic
            )
            {
                TypeMapping = typeMappingContext,
                ModuleSpecifiers = ModuleSpecifiers,
                UseIrBodiesWhenCovered = UseIrBodiesWhenCovered,
                UsingLowering = UsingLowering,
                NoContainerFunctionExports = erasableFunctionExports,
                SynthesizedAliasesByFile = synthesizedAliasesByFile,
                StructuralGuardTypes = structuralGuards.Types,
                GuardModuleTypeKeys = emittedTypes
                    .Where(type => TypeGuardBuilder.HasGuardModule(type, emittedTypes))
                    .Select(type => type.GetCrossAssemblyOriginKey())
                    .ToHashSet(StringComparer.Ordinal),
                ModuleFunctionClaims = moduleFunctionClaims,
                RuntimeTypes = reachability,
                JsonPlans = jsonPlans,
                ReifiedTypeAnalysis = ir.ReifiedTypeAnalysis,
                UnemittedBackstop = unemittedBackstop,
            };

        // The JSON contexts' plans need a context, which is built without any plan or
        // reachability (a context's contract classes are not reachability roots: a spec
        // constructs a class through its constructor and never reads its descriptor, D32; only
        // the collection types of its contracts reach descriptors, FR-028), and the context
        // every later phase reads is built once with the plans.
        _context = NewContext(
            RuntimeTypeReachabilityResult.Empty,
            new Dictionary<INamedTypeSymbol, JsonContextPlan?>(SymbolEqualityComparer.Default)
        );

        var jsonPlans = new JsonSerializerContextTransformer(Context).PlanContexts(
            emittedTypes.Where(SymbolHelper.IsJsonSerializerContext)
        );

        _context = NewContext(RuntimeTypeReachabilityResult.Empty, jsonPlans);

        var runtimeTypes = RuntimeTypeReachability.Compute(
            ir,
            compilation,
            emittedTypes,
            ReportDiagnostic,
            new JsonReachabilityInputs(JsonCollectionTypes(emittedTypes))
        );

        // A tested [PlainObject] is recognized by its synthesized guard
        // (spec 011 FR-020), emitted and resolved like a JSON one.
        structuralGuards = structuralGuards.With(
            emittedTypes.Where(type =>
                runtimeTypes.GuardedPlainObjects.Contains(RuntimeTypeReachability.KeyOf(type))
            )
        );

        // Every synthesized guard counts as emitted for the bridge's drift check,
        // the JSON ones included, so a JSON case test reads the real reachability.
        runtimeTypes = runtimeTypes with
        {
            GuardedPlainObjects = structuralGuards
                .Types.Select(RuntimeTypeReachability.KeyOf)
                .ToHashSet(),
        };

        _context = NewContext(runtimeTypes, jsonPlans);

        new PlainObjectOverlapReporter(Context, emittedTypes).Report(ir.RuntimeQuestions);

        var facts = ValidateTypesAndCollectFacts(transpilableTypes, transpilableTypesDict);

        _groupFacts = facts;

        var run = TransformGroups(transpilableTypes, nameRenames, facts);
        var files = run.Outcomes.Files.OfType<TsSourceFile>().ToList();
        var groups = run.Groups;

        // Generate index.ts barrel files per namespace folder
        var indexFiles = BarrelFileGenerator.Generate(
            files,
            new BarrelOptions(
                NamespaceBarrels,
                InitializerCycleHoists.Collect(compilation, ModulesOf(groups))
            )
        );

        files.AddRange(indexFiles);

        // Detect cyclic #/ imports between the generated files and emit MS0005
        // diagnostics for each distinct cycle. Cycles are reported as warnings — the
        // build proceeds, but the consumer sees the chain in their build log instead
        // of debugging it through tsgo's downstream error.
        CyclicReferenceDetector.DetectAndReport(files, ReportDiagnostic);

        ReportExportKeyCollisions(files);

        DrainCrossPackageMisses(typeMappingContext);
        DrainCrossPackageDependencies(typeMappingContext);

        WriteGroupCache(groups, run.Closures, run.Outcomes);

        return files;
    }

    /// <summary>
    /// Runs the whole-compilation validators — over every type, including the
    /// groups the per-group cache reuses, so a cache hit still reports — and
    /// collects the constructor access facts and the overload claims the group
    /// transforms read.
    /// </summary>
    private GroupTransformFacts ValidateTypesAndCollectFacts(
        IReadOnlyList<INamedTypeSymbol> transpilableTypes,
        IReadOnlyDictionary<string, IrTranspilableTypeRef> transpilableTypesDict
    )
    {
        // Module state of containerless classes (#314): reject the uses the
        // emitted ES module cannot keep, at their C# location. Runs over every
        // type, including the groups the per-group cache reuses below.
        new ModuleVariableValidator(
            compilation,
            transpilableTypes,
            transpilableTypesDict,
            ReportDiagnostic
        ).Validate();

        // The 64-bit interop warning (MS0065) runs before the per-group cache
        // is consulted so a cache hit still reports.
        new Int64InteropBoundaries(compilation, _assemblyWideTranspile, ReportDiagnostic).Report();

        if (UsingLowering is UsingLowering.Native)
            new ImportedDisposableDiagnostics(compilation, ReportDiagnostic).Report();

        var emittedTypes = transpilableTypes.SelectMany(WithEmittedNestedTypes).ToList();
        var jsonConstructedTypes = JsonConstructedTypesByContext(emittedTypes);

        new JsonBrandedFactoryValidator(transpilableTypes, ReportDiagnostic).Validate();

        new JsonReferencedConstructorValidator(compilation.Assembly, ReportDiagnostic).Validate(
            jsonConstructedTypes
        );

        var accessFacts = ConstructorAccessFacts.Collect(
            compilation,
            emittedTypes,
            jsonConstructedTypes,
            JsonConstructorSelection.CalledBy(jsonConstructedTypes)
        );

        return new GroupTransformFacts(
            accessFacts,
            new TsOverloadClaimsRegistry(Context, accessFacts)
        );
    }

    /// <summary>
    /// Groups the types by output file and transforms every group, reusing the
    /// ones the per-group cache still holds, then runs the import-graph pass of
    /// the reference casts. The type-mapping statics the bridges read are
    /// published for the duration of the run and restored afterwards.
    /// </summary>
    private GroupTransformRun TransformGroups(
        IReadOnlyList<INamedTypeSymbol> transpilableTypes,
        IReadOnlyDictionary<string, string> nameRenames,
        GroupTransformFacts facts
    )
    {
        // Publish the interface-prefix rename dict for the duration
        // of this transform so `IrToTsTypeMapper.MapNamed` rewrites
        // every TsNamedType identifier emitted below. The try/finally
        // guarantees the static slot is cleared even when a bridge
        // throws, keeping subsequent TransformAll runs clean.
        var previousRenames = IrToTsTypeMapper.NamedTypeRenames;
        var previousDelegatePredicate = IrTypeRefMapper.NamedDelegatePredicate;
        var previousOverloadClaims = TsOverloadCallSites.Claims;
        var previousBclOverrides = IrToTsTypeMapper.BclOverrides;
        var previousExceptionClasses = IrToTsTypeMapper.ExceptionClassesScope;

        try
        {
            TsOverloadCallSites.Claims = facts.OverloadClaims;
            IrToTsTypeMapper.NamedTypeRenames = nameRenames.Count > 0 ? nameRenames : null;
            IrToTsTypeMapper.BclOverrides = Context.BclOverrides;
            IrToTsTypeMapper.ExceptionClassesScope = Context.ExceptionClasses;

            IrTypeRefMapper.NamedDelegatePredicate = sym =>
                SymbolHelper.IsTranspilable(sym, _assemblyWideTranspile, _currentAssembly)
                || Context.OriginResolver?.Invoke(sym) is not null;

            // Group types by output file. Types decorated with
            // [EmitInFile("name")] share the same file; everything else gets
            // its own file (legacy 1:1 default). The grouping is keyed by
            // (namespace, fileName) so types with the same EmitInFile value
            // but different namespaces don't accidentally collide — that case
            // is rejected later as MS0008.
            //
            // Each group transforms independently: TransformGroup reads the
            // shared TypeScriptTransformContext (immutable after the setup
            // above), publishes its own per-group AsyncLocal slots for
            // UsingAliases, and only writes back into thread-safe sinks
            // (TypeMapping.CrossPackageMisses is a ConcurrentHashSet,
            // CrossPackageDependencies is a thread-safe ledger, and
            // _diagnostics is guarded by a lock). Parallel.For captures the
            // ambient ExecutionContext when each iteration starts so
            // AsyncLocal writes inside a worker stay isolated. The result
            // list preserves source order via the group index so downstream
            // barrels and golden tests stay deterministic.
            // Per-group skip decision (ADR-0023): for every group whose
            // closure hash matches the cached entry AND the on-disk
            // file's content hash still matches the cached value,
            // reuse the stub built from cached metadata and skip
            // TransformGroup entirely. Misses run the full transform
            // as before. The closure-hash index amortises per-type
            // hashing across groups whose closures overlap.
            //
            // ComputePerGroupClosure + LoadGroupCache run only when
            // the host enabled the cache path (CacheOutputDir set
            // AND the configuration fingerprint matches the cache
            // file's). Otherwise both stay null and every iteration
            // takes the miss branch.
            var typeGroups = GroupTypesByFile(transpilableTypes);
            List<TypeFileGroup> groups = [.. typeGroups, .. GuardModuleGroups(typeGroups)];

            _globalAliases = UsingAliasResolver.GlobalAliases(compilation);

            ReportAliasConflicts(groups);

            _sameNameBindings = ResolveSameNameTypes(
                groups,
                new SameNameTypeReferences(compilation, Context, transpilableTypes)
            );

            var cachedGroups = LoadGroupCacheIfValid();

            var perGroupClosure =
                cachedGroups is null && CacheOutputDir is null
                    ? new Dictionary<string, string>(StringComparer.Ordinal)
                    : ComputePerGroupClosure(
                        ir,
                        groups,
                        facts.AccessFacts,
                        Context.RuntimeTypes.Fingerprint()
                    );

            var outcomes = new GroupOutcomes(groups.Count);
            var skippedGroupCount = 0;

            Parallel.For(0, groups.Count, index =>
            {
                if (
                    TransformGroupOrReuseFromCache(
                        index,
                        groups,
                        cachedGroups,
                        perGroupClosure,
                        outcomes
                    )
                )
                {
                    Interlocked.Increment(ref skippedGroupCount);
                }
            });

            ImportCycleCastPass.Run(outcomes, (index, asserted) =>
                TransformGroupFresh(index, groups[index], outcomes, asserted)
            );

            if (skippedGroupCount > 0)
            {
                Console.WriteLine(
                    $"  Per-group cache: {skippedGroupCount}/{groups.Count} group(s) reused from cache."
                );
            }

            return new GroupTransformRun(groups, perGroupClosure, outcomes);
        }
        finally
        {
            IrToTsTypeMapper.NamedTypeRenames = previousRenames;
            IrTypeRefMapper.NamedDelegatePredicate = previousDelegatePredicate;
            TsOverloadCallSites.Claims = previousOverloadClaims;
            IrToTsTypeMapper.BclOverrides = previousBclOverrides;
            IrToTsTypeMapper.ExceptionClassesScope = previousExceptionClasses;
        }
    }

    /// <summary>
    /// Reports MS0030 for every pair of namespace barrels that would claim the same
    /// <c>package.json#exports</c> key (spec 008 FR-007). Raised here, at transform time,
    /// so the error stops the run before any file or cache entry is written — even with
    /// <c>--skip-package-json</c> or <c>--dry-run</c>. Executables publish no exports.
    /// </summary>
    private void ReportExportKeyCollisions(IReadOnlyList<TsSourceFile> files)
    {
        if (compilation.Options.OutputKind == OutputKind.ConsoleApplication)
            return;

        var resolution = PackageExportSubpaths.Resolve(
            files.Select(f => f.FileName),
            ir.PackageSubpathRoot
        );

        foreach (var collision in resolution.Collisions)
            ReportDiagnostic(ExportKeyCollisionDiagnostic(collision, ir.PackageSubpathRoot));
    }

    private static MetanoDiagnostic ExportKeyCollisionDiagnostic(
        ExportKeyCollision collision,
        PackageSubpathRoot subpathRoot
    ) =>
        new(
            MetanoDiagnosticSeverity.Error,
            DiagnosticCodes.ExportsSubpathKeyCollision,
            $"package.json#exports key '{collision.Key}' is claimed by the barrels of "
                + $"'{DisplayDirectory(collision.Kept.Directory)}' and "
                + $"'{DisplayDirectory(collision.Dropped.Directory)}' "
                + $"(SubpathRoot = \"{subpathRoot}\"). Rename one namespace, narrow "
                + "SubpathRoot, or drop --namespace-barrels when the root aggregation barrel "
                + "is one of them."
        );

    private static string DisplayDirectory(string directory) =>
        directory.Length == 0 ? "<output root>" : directory;

    /// <summary>
    /// Drains MS0007 cross-package misses recorded by
    /// <c>TypeMapper.ResolveOrigin</c> while mapping types. One error
    /// per unique miss; the message names the missing attribute and
    /// the producing assembly so the user knows where to fix it.
    /// </summary>
    private void DrainCrossPackageMisses(TypeMappingContext typeMappingContext)
    {
        foreach (
            var miss in typeMappingContext.CrossPackageMisses.OrderBy(
                s => s,
                StringComparer.Ordinal
            )
        )
        {
            ReportDiagnostic(
                new MetanoDiagnostic(
                    MetanoDiagnosticSeverity.Error,
                    DiagnosticCodes.CrossPackageResolution,
                    $"Cannot resolve cross-package import for type '{miss}': its containing "
                        + $"assembly declares [TranspileAssembly] but no [EmitPackage] for the "
                        + $"JavaScript target. Add [assembly: EmitPackage(\"<package-name>\")] to "
                        + $"the producing project so consumers can import this type."
                )
            );
        }
    }

    /// <summary>
    /// Drains the auto-generated cross-package dependency map. The
    /// map is already pre-formatted (string → version specifier),
    /// populated by three paths in <c>TypeMapper</c> / <c>ImportCollector</c>
    /// for transformed groups and restored from the group cache for reused
    /// ones; the CLI driver merges it into the consumer's <c>package.json</c>.
    /// </summary>
    private void DrainCrossPackageDependencies(TypeMappingContext typeMappingContext)
    {
        var writtenVersions = typeMappingContext.CrossPackageDependencies.SnapshotWrittenVersions();

        foreach (var (packageName, version) in writtenVersions)
        {
            _crossPackageDependencies[packageName] = version;
        }

        ReportPackageVersionConflicts(typeMappingContext.CrossPackageDependencies);
    }

    /// <summary>Reports MS0007 for each package declared at disagreeing versions.</summary>
    private void ReportPackageVersionConflicts(CrossPackageDependencyLedger dependencies)
    {
        foreach (var conflict in dependencies.Conflicts)
        {
            var versions = string.Join(
                ", ",
                conflict.DeclaredVersions.Select(version => $"'{version}'")
            );

            ReportDiagnostic(
                new MetanoDiagnostic(
                    MetanoDiagnosticSeverity.Warning,
                    DiagnosticCodes.CrossPackageResolution,
                    $"Package '{conflict.PackageName}' is declared at different versions "
                        + $"({versions}); '{conflict.WrittenVersion}' is written to package.json. "
                        + "Declare the same Version everywhere."
                )
            );
        }
    }

    private bool _assemblyWideTranspile;
    private IAssemblySymbol? _currentAssembly;
    private PathNaming _pathNaming = new("");

    /// <summary>
    /// Built once after the setup phase of <see cref="TransformAll"/> completes.
    /// All per-type transformation code reads its shared state through this context
    /// instead of touching the private fields directly. Access via <see cref="Context"/>
    /// to fail fast if a per-type helper is invoked before <see cref="TransformAll"/>.
    /// </summary>
    private TypeScriptTransformContext? _context;

    /// <summary>Non-nullable view of <see cref="_context"/> — every per-type helper goes
    /// through this property so a misuse (helper called before <see cref="TransformAll"/>
    /// finishes its setup phase) raises a clear <see cref="InvalidOperationException"/>
    /// instead of a generic <see cref="NullReferenceException"/>.</summary>
    private TypeScriptTransformContext Context =>
        _context
        ?? throw new InvalidOperationException(
            "TypeScriptTransformContext is not yet initialized — TransformAll() must "
                + "complete its setup phase before any per-type helper runs."
        );

    /// <summary>
    /// Reports the closed-family diagnostics of <paramref name="type"/> (spec 010
    /// FR-C5, <c>MS0073</c>): at the root of a family, why it keeps the plain
    /// abstract-class shape (whatever shape the root itself emits as); on a type that
    /// inherits a tag from another assembly's union, a <c>kind</c> member it declares.
    /// </summary>
    private void ReportClosedFamilyDiagnostics(INamedTypeSymbol type)
    {
        if (ClosedFamilyLowering.ConfigurationDiagnostic(type) is { } configuration)
            Context.ReportDiagnostic(configuration);

        if (
            Context.ClosedFamilies.PlanOf(type) is { } plan
            && SymbolEqualityComparer.Default.Equals(plan.Root, type.OriginalDefinition)
            && ClosedFamilyLowering.SuppressionDiagnostic(plan) is { } suppressed
        )
        {
            Context.ReportDiagnostic(suppressed);
        }

        if (Context.ClosedFamilies.InheritedTagConflict(type) is { } conflict)
            Context.ReportDiagnostic(conflict);

        if (Context.ClosedFamilies.MissingJsonTagDiagnostic(type) is { } fallback)
            Context.ReportDiagnostic(fallback);
    }

    /// <summary>
    /// Builds the top-level statements for a single type into <paramref name="sink"/>,
    /// without computing the file path or collecting imports. Returns true if the type
    /// produced any statements (and is therefore part of a file group); false if it's
    /// a no-op (e.g., <c>[Import]</c> or <c>[Ignore]</c>). <paramref name="moduleLocal"/>
    /// is the module-level collection a nested type reports its <c>private</c> nested
    /// types to; <c>null</c> for a type that is itself module-level.
    /// </summary>
    private bool BuildTypeStatements(
        INamedTypeSymbol type,
        List<TsTopLevel> sink,
        IrToTsBridgeContext lowering,
        IDictionary<INamedTypeSymbol, IrTypeDeclaration>? irCache = null,
        ModuleLocalDeclarations? moduleLocal = null,
        List<PendingClassDecoration>? classTargets = null,
        IReadOnlyList<string>? namespacePath = null
    )
    {
        // [Import] types are external — don't generate .ts files
        if (SymbolHelper.HasImport(type))
            return false;

        // [Ignore] types are ambient/declaration-only — discoverable in C# so consumers
        // can reference them in signatures, but no .ts file is generated and no import
        // is emitted. Used for structural shapes over external library types.
        if (SymbolHelper.HasIgnore(type, TargetLanguage.TypeScript))
            return false;

        // [JsCallable] interfaces are erased — they model a JS callable value,
        // not a TS type. Every `recv.Invoke(args)` call lowers to `recv(args)`
        // (see IrToTsExpressionBridge.MapCall), so the interface itself emits
        // no declaration, with or without [External]/[Import] (per research D9).
        if (SymbolHelper.HasJsCallable(type))
            return false;

        ReportClosedFamilyDiagnostics(type);

        var startCount = sink.Count;

        _ =
            TryEmitEnum(type, sink, irCache)
            || TryEmitInterface(type, sink, irCache)
            || TryEmitDelegate(type, sink, irCache)
            || TryEmitJsonSerializerContext(type, sink)
            || TryEmitTopLevelEntryPoint(type, sink, lowering)
            || TryEmitStaticModule(type, sink, lowering)
            || TryEmitBrandedViaIr(type, sink, irCache, lowering)
            || TryEmitJsTuple(type, sink, irCache)
            || TryEmitJsxComponent(type, sink, irCache, lowering)
            || TryEmitPlainObjectOrClass(type, sink, irCache, lowering);

        if (sink.Count == startCount)
            return false;

        if (
            classTargets is not null
            && type.TypeKind is TypeKind.Class or TypeKind.Struct
            && sink.FindIndex(startCount, statement => statement is TsClass) is >= 0 and var idx
            && sink[idx] is TsClass emittedClass
        )
        {
            classTargets.Add(
                new PendingClassDecoration(type, emittedClass.Name, namespacePath ?? [])
            );
        }

        EmitGuards(type, sink);

        if (
            SymbolHelper.HasPlainObject(type)
            && new RuntimeTypeEmitter(Context).PlainObjectDescriptor(
                type,
                Context.ResolveTsName(type)
            )
                is { } plainDescriptor
        )
            sink.Add(plainDescriptor);

        // Process nested types — the ones declared at module level go to the
        // module-level collection, the others to a companion namespace (declaration
        // merging makes `Outer.Inner` read just like in C#).
        var collectedModuleLocal = moduleLocal
            ?? new ModuleLocalDeclarations(type, Context.Compilation, Context.NestedTypes);

        TransformNestedTypes(
            type,
            sink,
            startCount,
            collectedModuleLocal,
            lowering,
            classTargets,
            namespacePath
        );

        // A nested caller owns the collection; the module-level type places it.
        if (moduleLocal is null)
            collectedModuleLocal.PlaceAround(sink, startCount);

        return true;
    }

    /// <summary>
    /// The guards of <paramref name="type"/>. With <c>[GenerateGuard]</c>:
    /// <c>isT</c> (narrowing predicate) and <c>assertT</c> (throwing variant),
    /// so a consumer can pick a branch or an exception at a trust boundary.
    /// A top-level <c>[StrictUnionGuard]</c> base emits its guards in its own
    /// guard module instead (<see cref="TransformGuardModule"/>, spec 011
    /// FR-029); a base with nested variants emits them here, beside its
    /// <c>variants</c> table. Without it, a <c>[PlainObject]</c>
    /// variant (or concrete base) of a polymorphic JSON hierarchy still gets
    /// <c>isT</c>, which the serializer selects it with on write (FR-019
    /// rule 1), the predicate only. Those of a nested enum declared at module level
    /// go to its owner instead (<see cref="NestedTypeHoisting.GuardsStayWithOwner"/>).
    /// </summary>
    private void EmitGuards(INamedTypeSymbol type, List<TsTopLevel> sink)
    {
        var guardBuilder = new TypeGuardBuilder(Context);

        if (HasGuardModule(type) || Context.NestedTypes.GuardsStayWithOwner(type))
            return;

        if (TypeGuardBuilder.IsStrictUnionBase(type))
        {
            sink.AddRange(guardBuilder.GenerateStrictGuard(type));

            return;
        }

        if (SymbolHelper.HasGenerateGuard(type))
        {
            sink.AddRange(guardBuilder.Generate(type));

            return;
        }

        var isStructuralGuardTarget = Context.StructuralGuardTypes.Contains(
            type.OriginalDefinition
        );

        if (isStructuralGuardTarget && guardBuilder.GeneratePredicate(type) is { } guard)
            sink.Add(guard);
    }

    /// <summary>
    /// The frontend's <c>[GenerateGuard]</c> keys plus the synthesized
    /// guards' (FR-019), so a reference to either resolves as a guard import.
    /// </summary>
    private static HashSet<string> MergeGuardableTypeKeys(
        IReadOnlySet<string>? generateGuardKeys,
        JsonStructuralGuardSet structuralGuards
    ) =>
        (generateGuardKeys ?? new HashSet<string>(StringComparer.Ordinal))
            .Concat(structuralGuards.OriginKeys)
            .ToHashSet(StringComparer.Ordinal);

    private bool TryEmitEnum(
        INamedTypeSymbol type,
        List<TsTopLevel> sink,
        IDictionary<INamedTypeSymbol, IrTypeDeclaration>? irCache
    )
    {
        if (type.TypeKind != TypeKind.Enum)
            return false;

        var enumIr = (IrEnumDeclaration)GetOrExtractIr(type, irCache)!;
        IrToTsEnumBridge.Convert(enumIr, sink);

        if (
            sink.LastOrDefault(statement => statement is TsConstObject) is TsConstObject constObject
            && new RuntimeTypeEmitter(Context).EnumDescriptor(
                type,
                enumIr,
                constObject.Entries,
                constObject.Name
            )
                is { } descriptor
        )
            sink.Add(descriptor);

        return true;
    }

    private bool TryEmitInterface(
        INamedTypeSymbol type,
        List<TsTopLevel> sink,
        IDictionary<INamedTypeSymbol, IrTypeDeclaration>? irCache
    )
    {
        if (type.TypeKind != TypeKind.Interface)
            return false;
        var ifaceIr = (IrInterfaceDeclaration)GetOrExtractIr(type, irCache)!;
        var fastPaths = OverloadClaims.InterfaceFastPathsOf(type);

        TsOverloadClaims.Report(fastPaths.Findings, type, ReportDiagnostic);

        IrToTsInterfaceBridge.Convert(ifaceIr, sink, Context.ResolveTsName(type), fastPaths);

        if (
            new RuntimeTypeEmitter(Context).InterfaceDescriptor(
                type,
                Context.ResolveTsName(type)
            ) is
            { } descriptor
        )
            sink.Add(descriptor);

        return true;
    }

    private bool TryEmitDelegate(
        INamedTypeSymbol type,
        List<TsTopLevel> sink,
        IDictionary<INamedTypeSymbol, IrTypeDeclaration>? irCache
    )
    {
        if (type.TypeKind != TypeKind.Delegate)
            return false;
        var delegateIr = (IrDelegateDeclaration)GetOrExtractIr(type, irCache)!;
        IrToTsDelegateBridge.Convert(delegateIr, sink, Context.ResolveTsName(type));
        return true;
    }

    private bool TryEmitJsonSerializerContext(INamedTypeSymbol type, List<TsTopLevel> sink)
    {
        if (!SymbolHelper.IsJsonSerializerContext(type))
            return false;

        new JsonSerializerContextTransformer(Context).Transform(type, sink);

        return true;
    }

    /// <summary>
    /// <paramref name="type"/> and its emitted nested types, transitively.
    /// </summary>
    private IEnumerable<INamedTypeSymbol> WithEmittedNestedTypes(INamedTypeSymbol type) =>
        type.GetTypeMembers()
            .Where(ShouldEmitNestedType)
            .SelectMany(WithEmittedNestedTypes)
            .Prepend(type);

    private List<ITypeSymbol> JsonCollectionTypes(IReadOnlyList<INamedTypeSymbol> emittedTypes)
    {
        var contextTransformer = new JsonSerializerContextTransformer(Context);

        return
        [
            .. emittedTypes
                .Where(SymbolHelper.IsJsonSerializerContext)
                .SelectMany(contextTransformer.CollectionTypesOf),
        ];
    }

    /// <summary>
    /// The classes each emitted <c>SerializerContext</c> constructs through its
    /// <c>TypeSpec</c>s (FR-049).
    /// </summary>
    private Dictionary<
        INamedTypeSymbol,
        IReadOnlyList<INamedTypeSymbol>
    > JsonConstructedTypesByContext(IReadOnlyList<INamedTypeSymbol> emittedTypes)
    {
        var contextTransformer = new JsonSerializerContextTransformer(Context);

        return emittedTypes
            .Where(SymbolHelper.IsJsonSerializerContext)
            .ToDictionary(
                context => context,
                context =>
                    (IReadOnlyList<INamedTypeSymbol>)
                        contextTransformer.ConstructedTypesOf(context).ToList(),
                (IEqualityComparer<INamedTypeSymbol>)SymbolEqualityComparer.Default
            );
    }

    /// <summary>
    /// C# 9+ top-level statements: the synthetic <c>&lt;Program&gt;</c>
    /// class carries the entry-point method whose body lowers to
    /// module-level code instead of a class wrapper.
    /// </summary>
    private bool TryEmitTopLevelEntryPoint(
        INamedTypeSymbol type,
        List<TsTopLevel> sink,
        IrToTsBridgeContext lowering
    )
    {
        if (ir.EntryPoint is null)
            return false;
        if (!SymbolEqualityComparer.Default.Equals(type, ir.EntryPoint.ContainingType))
            return false;
        EmitTopLevelStatements(ir.EntryPoint.Method, sink, lowering);
        return true;
    }

    /// <summary>
    /// Static classes opted into module-shape emission via
    /// <c>[ExportedAsModule]</c>, <c>[NoContainer]</c>, or by carrying
    /// any extension members. Once the opt-in matches the dispatcher
    /// stops here — even when <see cref="TryEmitModuleViaIr"/> chooses
    /// not to emit (e.g., a static class whose only method carries
    /// <c>[Import]</c>), the type must not fall through to the
    /// class/struct fallback below.
    /// </summary>
    private bool TryEmitStaticModule(
        INamedTypeSymbol type,
        List<TsTopLevel> sink,
        IrToTsBridgeContext lowering
    )
    {
        if (!IsModuleShapedStaticClass(type))
            return false;
        TryEmitModuleViaIr(type, sink, lowering);
        return true;
    }

    /// <summary>
    /// The single source of truth for "which static classes emit no class
    /// declaration of their own": static classes shaped as a module. The
    /// barrel claim pass walks exactly these types (spec 013 FR-032).
    /// </summary>
    internal static bool IsModuleShapedStaticClass(INamedTypeSymbol type) =>
        type.DeclaresModuleFunctions(Metano.Annotations.TargetLanguage.TypeScript);

    /// <summary>
    /// Class / struct / record fallback: prefer the <c>[PlainObject]</c>
    /// path when applicable, fall back to the full class emitter
    /// otherwise.
    /// </summary>
    private bool TryEmitPlainObjectOrClass(
        INamedTypeSymbol type,
        List<TsTopLevel> sink,
        IDictionary<INamedTypeSymbol, IrTypeDeclaration>? irCache,
        IrToTsBridgeContext lowering
    )
    {
        if (!type.IsRecord && type.TypeKind is not (TypeKind.Struct or TypeKind.Class))
            return false;

        if (TryEmitPlainObjectViaIr(type, sink, irCache, lowering))
            return true;

        new IrToTsClassEmitter(Context, GroupFacts.AccessFacts, OverloadClaims, lowering).Transform(
            type,
            sink
        );

        return true;
    }

    /// <summary>
    /// Per-iteration worker for the Parallel.For pass. Returns
    /// <see langword="true"/> when the group hit the cache (caller
    /// increments the skip counter); <see langword="false"/> when
    /// <see cref="TransformGroup"/> ran. Result + cacheable emission
    /// land in the shared index-keyed arrays so the caller can preserve
    /// source order after the parallel pass completes. A reused group
    /// restores the cross-package dependencies it recorded when it was
    /// last transformed (#299).
    /// </summary>
    private bool TransformGroupOrReuseFromCache(
        int index,
        IReadOnlyList<TypeFileGroup> groups,
        GroupCacheFile? cachedGroups,
        IReadOnlyDictionary<string, string> perGroupClosure,
        GroupOutcomes outcomes
    )
    {
        var group = groups[index];
        var groupKey = GroupKey(group);

        if (TryReuseFromCache(groupKey, cachedGroups, perGroupClosure, out var stub, out var entry))
        {
            Context.TypeMapping!.CrossPackageDependencies.Restore(entry.Dependencies);
            outcomes.Files[index] = stub;
            outcomes.Emissions[index] = new GroupEmission(entry.Files, entry.Dependencies);
            outcomes.CheckedCasts[index] = entry.CheckedCasts!.ToFrozenSet(StringComparer.Ordinal);

            return true;
        }

        TransformGroupFresh(index, group, outcomes, ImportCycleCastPass.NoAssertedCasts);

        return false;
    }

    /// <summary>
    /// Transforms <paramref name="group"/> and records its file, its cacheable
    /// emission and the local classes its casts check into
    /// <paramref name="outcomes"/>. Casts to the
    /// classes in <paramref name="assertedCasts"/> are asserted instead of checked.
    /// </summary>
    private void TransformGroupFresh(
        int index,
        TypeFileGroup group,
        GroupOutcomes outcomes,
        IReadOnlySet<string> assertedCasts
    )
    {
        using var dependencies = Context.TypeMapping!.CrossPackageDependencies.BeginGroup();
        var casts = new GroupCasts(assertedCasts);

        t_groupDiagnosticCount = 0;

        var produced = TransformGroup(
            group,
            IrToTsBridgeContext.ForGroup(
                Context.DeclarativeMappings,
                casts,
                Context.RuntimeTypes,
                new RuntimeTypeEmitter(Context).HasRegistrations
                    ? new RuntimeTypeRegistrationSite()
                    : null
            )
        );

        var reportedDiagnostics = t_groupDiagnosticCount > 0;

        outcomes.Files[index] = produced;
        outcomes.CheckedCasts[index] = casts.Checked;

        if (produced is null)
        {
            outcomes.Emissions[index] = GroupEmission.Empty;

            return;
        }

        // Print once: the printed bytes are what the target emits
        // AND what the cache fingerprints. Stash in
        // _cachedFileContents so the target skips its own Printer
        // call for this path.
        var printedContent = new Printer(moduleSpecifiers: ModuleSpecifiers).Print(produced);
        _cachedFileContents[produced.FileName] = printedContent;

        // A group whose casts were asserted for the import graph of this run
        // is not cached: the next run recomputes the decision from its graph.
        // Neither is a group that reported a diagnostic, so the next run reports it again.
        outcomes.Emissions[index] = new GroupEmission(
            [FileMetadataExtractor.Extract(produced, printedContent)],
            dependencies.SnapshotDependencies(),
            IsCacheable: assertedCasts.Count == 0 && !reportedDiagnostics
        );
    }

    /// <summary>
    /// Transforms a group of types that share an output file. Each type's statements
    /// are concatenated in the order the types were discovered, then a single
    /// <see cref="ImportCollector"/> pass collects imports for the merged file. The
    /// resulting <see cref="TsSourceFile"/>'s namespace is taken from the first type
    /// in the group (all types in a valid group share a namespace; conflicts are
    /// flagged as MS0008 by <see cref="GroupTypesByFile"/>).
    /// </summary>
    private TsSourceFile? TransformGroup(TypeFileGroup group, IrToTsBridgeContext lowering)
    {
        if (group.GuardModuleOf is { } strictBase)
            return TransformGuardModule(group, strictBase);

        // Per-group IR cache: each type is extracted at most once, then shared by the
        // bridge converters (BuildTypeStatements) and the runtime-requirement scanner
        // below. Without this, plain-object classes were extracted three times per group.
        var irCache = new Dictionary<INamedTypeSymbol, IrTypeDeclaration>(
            SymbolEqualityComparer.Default
        );
        var statements = new List<TsTopLevel>();
        var anyEmitted = false;

        // Per-file C# `using X = Y;` aliases substitute canonical type
        // names with the user-declared alias for the duration of this
        // group's emission. Restoring the previous slot in finally keeps
        // the AsyncLocal state clean across groups (and across parallel
        // test runs).
        var primarySyntaxTree = group
            .Types[0]
            .DeclaringSyntaxReferences.FirstOrDefault()
            ?.SyntaxTree;
        var previousAliases = IrToTsTypeMapper.UsingAliases;
        var previousFileScope = ModuleLocalNaming.FileScope;
        var previousConstructorScope = ConstructorScopeAliases.FileScope;
        var previousDeclaredNames = RuntimeTypeEmitter.FileDeclaredNames;

        try
        {
            IrToTsTypeMapper.UsingAliases = MergeAliasesForGroup(primarySyntaxTree, group.Types);

            var fileScope = group
                .Types.SelectMany(Context.NestedTypes.ModuleLevelNamesUnder)
                .ToHashSet(StringComparer.Ordinal);

            // The nested types this file declares at module level: a reference from
            // the file spells their module-local identifier (ModuleLocalNaming.Flatten).
            ModuleLocalNaming.FileScope = fileScope;
            ConstructorScopeAliases.FileScope = ConstructorScopeNamesOf(group.Types, irCache);
            RuntimeTypeEmitter.FileDeclaredNames = FileDeclaredNamesOf(group.Types, fileScope);

            var classTargets = new List<PendingClassDecoration>();

            foreach (var type in group.Types)
            {
                if (
                    BuildTypeStatements(
                        type,
                        statements,
                        lowering,
                        irCache,
                        classTargets: classTargets
                    )
                )
                    anyEmitted = true;
            }

            if (!anyEmitted)
                return null;

            var emitter = new RuntimeTypeEmitter(Context);
            emitter.DecorateGroup(statements, classTargets);

            // The function the file's GetType() calls register library classes through, declared
            // once, after the types, inside the group's naming scope (a hoisted declaration:
            // a static initializer may call it before the module has run).
            if (lowering.RuntimeTypeRegistrations is { Used: true })
                statements.Add(emitter.RegistrationsFunction());

            // Import collection runs inside the same alias scope: body-side
            // identifiers like `new ColumnWidget(...)` carry the alias text
            // only and need the AliasToCanonical map to recover the
            // imported canonical name.
            var primaryType = group.Types[0];
            var irRequirements = ScanIrRuntimeRequirements(group.Types, irCache);

            var collected = new ImportCollector(
                Context,
                irRequirements,
                _sameNameBindings.GetValueOrDefault(GroupKey(group))
            ).Collect(primaryType, statements, moduleTypes: group.Types);

            statements.InsertRange(0, collected.Imports);

            var isJsx = ContainsJsx(statements);
            var relativePath = Context.PathNaming.GetRelativePath(
                group.Namespace,
                group.FileName,
                isJsx
            );
            return new TsSourceFile(relativePath, statements, group.Namespace)
            {
                DeferredNameAliases = collected.DeferredNameAliases,
                HasModuleSideEffects = statements.Any(statement =>
                    statement is TsTopLevelStatement { RunsOnImport: true }
                ),
                IsPackageInternal = group.Types.All(SymbolHelper.IsReachedInternalType),
            };
        }
        finally
        {
            IrToTsTypeMapper.UsingAliases = previousAliases;
            ModuleLocalNaming.FileScope = previousFileScope;
            ConstructorScopeAliases.FileScope = previousConstructorScope;
            RuntimeTypeEmitter.FileDeclaredNames = previousDeclaredNames;
        }
    }

    /// <summary>
    /// The guard module of a top-level <c>[StrictUnionGuard]</c> base (spec 011
    /// FR-029): its <c>variants</c> thunk table, <c>isT</c> and <c>assertT</c>.
    /// It imports the variants' guards, which the base module never does, so
    /// importing the base first runs no variant module.
    /// </summary>
    private TsSourceFile TransformGuardModule(TypeFileGroup group, INamedTypeSymbol strictBase)
    {
        var statements = new List<TsTopLevel>(
            new TypeGuardBuilder(Context).GenerateStrictGuard(strictBase)
        );

        var collected = new ImportCollector(
            Context,
            irRuntimeRequirements: null,
            _sameNameBindings.GetValueOrDefault(GroupKey(group))
        ).Collect(strictBase, statements, fileName: group.FileName, moduleTypes: group.Types);

        statements.InsertRange(0, collected.Imports);

        return new TsSourceFile(
            Context.PathNaming.GetRelativePath(group.Namespace, group.FileName),
            statements,
            group.Namespace
        )
        {
            DeferredNameAliases = collected.DeferredNameAliases,
        };
    }

    /// <summary>
    /// Recursively scans the produced top-level statements for any
    /// <see cref="TsJsxElement"/> so <see cref="TransformGroup"/> can pick the
    /// <c>.tsx</c> extension. The decision is made post-lowering on the TS AST
    /// (per D8): returns <c>true</c> when the lowered tree contains a JSX element
    /// anywhere (a function body, a class member, a statement, or a nested
    /// expression), which selects the <c>.tsx</c> extension; files with no JSX
    /// stay <c>.ts</c>.
    /// </summary>
    private static bool ContainsJsx(IReadOnlyList<TsTopLevel> topLevels)
    {
        foreach (var node in topLevels)
        {
            if (ContainsJsxInTopLevel(node))
                return true;
        }
        return false;
    }

    private static bool ContainsJsxInTopLevel(TsTopLevel node) =>
        node switch
        {
            TsFunction func => ContainsJsxInStatements(func.Body),
            TsClass cls => cls.Members.Any(ContainsJsxInClassMember),
            TsTopLevelStatement stmt => ContainsJsxInStatement(stmt.Inner),
            _ => false,
        };

    private static bool ContainsJsxInClassMember(TsClassMember member) =>
        member switch
        {
            TsStaticBlockMember block => ContainsJsxInStatements(block.Body),
            TsMethodMember method => ContainsJsxInStatements(method.Body),
            TsGetterMember getter => ContainsJsxInStatements(getter.Body),
            TsSetterMember setter => ContainsJsxInStatements(setter.Body),
            TsFieldMember { Initializer: { } init } => ContainsJsxInExpression(init),
            _ => false,
        };

    private IReadOnlySet<string> FileDeclaredNamesOf(
        IReadOnlyList<INamedTypeSymbol> types,
        IReadOnlySet<string> fileScope
    )
    {
        var names = fileScope
            .Select(name => name.Replace(".", ModuleLocalNaming.Separator))
            .ToHashSet(StringComparer.Ordinal);

        foreach (var type in types)
        {
            if (!IsEmittedTopLevelType(type))
                continue;

            if (IsModuleShapedStaticClass(type))
            {
                AddModuleDeclaredNames(type, names);
                continue;
            }

            names.Add(Context.ResolveTsName(type));
        }

        return names;
    }

    private void AddModuleDeclaredNames(INamedTypeSymbol type, HashSet<string> names)
    {
        foreach (var fn in IrModuleFunctionExtractor.Extract(type, Context.Extraction))
        {
            if (
                fn.OverloadRef is { } overload
                && Context.ModuleFunctionClaims.ClaimOf(overload) is { } claim
            )
            {
                names.Add(claim.FastPath);
                names.Add(claim.Dispatcher);
            }
            else
            {
                names.Add(IrToTsNamingPolicy.ToFunctionName(fn));
            }
        }

        if (!type.DeclaresModuleVariables(TargetLanguage.TypeScript))
            return;

        foreach (var variable in IrModuleVariableExtractor.Extract(type, Context.Extraction))
        {
            names.Add(IrToTsNamingPolicy.ToDeclaredModuleVariableName(variable));
        }
    }

    private static bool IsEmittedTopLevelType(INamedTypeSymbol type) =>
        !SymbolHelper.HasImport(type)
        && !SymbolHelper.HasIgnore(type, TargetLanguage.TypeScript)
        && !SymbolHelper.HasJsCallable(type)
        && !SymbolHelper.HasAttribute(type, "NoEmit")
        && !type.IsAmbient();

    private static bool ContainsJsxInStatements(IReadOnlyList<TsStatement> statements)
    {
        foreach (var statement in statements)
        {
            if (ContainsJsxInStatement(statement))
                return true;
        }
        return false;
    }

    private static bool ContainsJsxInStatement(TsStatement statement) =>
        statement switch
        {
            TsReturnStatement { Expression: { } expr } => ContainsJsxInExpression(expr),
            TsLocalFunctionStatement local => ContainsJsxInStatements(local.Function.Body),
            TsExpressionStatement exprStmt => ContainsJsxInExpression(exprStmt.Expression),
            TsThrowStatement throwStmt => ContainsJsxInExpression(throwStmt.Expression),
            TsYieldStatement yieldStmt => ContainsJsxInExpression(yieldStmt.Expression),
            TsVariableDeclaration { Initializer: { } initializer } => ContainsJsxInExpression(
                initializer
            ),
            TsIfStatement ifStmt => ContainsJsxInExpression(ifStmt.Condition)
                || ContainsJsxInStatements(ifStmt.Then)
                || (ifStmt.Else is { } @else && ContainsJsxInStatements(@else)),
            TsBlockStatement block => ContainsJsxInStatements(block.Statements),
            TsTryStatement tryStmt => ContainsJsxInStatements(tryStmt.Body)
                || (tryStmt.Catch is { } handler && ContainsJsxInStatements(handler.Body))
                || (tryStmt.Finally is { } finallyBody && ContainsJsxInStatements(finallyBody)),
            TsRawStatement raw => ContainsJsxInStatements(raw.EmbeddedStatements)
                || raw.EmbeddedExpressions.Any(ContainsJsxInExpression)
                || raw.EmbeddedScopes.Any(scope =>
                    ContainsJsxInStatements(scope.Statements)
                    || scope.Expressions.Any(ContainsJsxInExpression)
                ),
            TsInlineCodeStatement inlineCode => inlineCode.Holes.Any(ContainsJsxInExpression),
            TsSwitchStatement switchStmt => ContainsJsxInExpression(switchStmt.Discriminant)
                || switchStmt.Cases.Any(c =>
                    (c.Test is { } test && ContainsJsxInExpression(test))
                    || ContainsJsxInStatements(c.Body)
                ),
            _ => false,
        };

    private static bool ContainsJsxInExpression(TsExpression expression) =>
        expression switch
        {
            TsJsxElement => true,
            TsArrowFunction arrow => ContainsJsxInStatements(arrow.Body),
            TsCallExpression call => ContainsJsxInExpression(call.Callee)
                || call.Arguments.Any(ContainsJsxInExpression),
            TsNewExpression newExpr => ContainsJsxInExpression(newExpr.Callee)
                || newExpr.Arguments.Any(ContainsJsxInExpression),
            TsArrayLiteral array => array.Elements.Any(ContainsJsxInExpression),
            TsObjectLiteral obj => obj.Properties.Any(p => ContainsJsxInExpression(p.Value)),
            TsBinaryExpression bin => ContainsJsxInExpression(bin.Left)
                || ContainsJsxInExpression(bin.Right),
            TsConditionalExpression cond => ContainsJsxInExpression(cond.Condition)
                || ContainsJsxInExpression(cond.WhenTrue)
                || ContainsJsxInExpression(cond.WhenFalse),
            TsParenthesized paren => ContainsJsxInExpression(paren.Expression),
            TsAwaitExpression await_ => ContainsJsxInExpression(await_.Expression),
            TsSpreadExpression spread => ContainsJsxInExpression(spread.Expression),
            TsPropertyAccess access => ContainsJsxInExpression(access.Object),
            TsElementAccess elem => ContainsJsxInExpression(elem.Object)
                || ContainsJsxInExpression(elem.Index),
            TsCastExpression cast => ContainsJsxInExpression(cast.Expression),
            // [Emit]/[Import] call sites (e.g. `render(() => <X/>, c)` from
            // SolidRenderer.Render) lower to a TsTemplate whose arguments carry
            // the JSX. Without recursing here the host file silently stays .ts.
            TsTemplate template => (
                template.Receiver is { } receiver && ContainsJsxInExpression(receiver)
            ) || template.Arguments.Any(ContainsJsxInExpression),
            TsTemplateLiteral literal => literal.Expressions.Any(ContainsJsxInExpression),
            TsInlineCode inlineCode => TsInlineCodeHoles
                .Of(inlineCode.Parts)
                .Any(ContainsJsxInExpression),
            _ => false,
        };

    /// <summary>
    /// Merges three alias sources in precedence order (lowest first, so
    /// later writes overwrite):
    /// <list type="number">
    ///   <item>Auto-synthesized fallbacks (Stage 2) — the implicit safety
    ///   net when a factory shadows a transpilable type.</item>
    ///   <item>User-declared <c>using X = Y;</c> aliases (Layer A).</item>
    ///   <item><c>[ImportAlias]</c> entries on a <c>file class</c>
    ///   carrier (Layer B) — most explicit, wins everything.</item>
    /// </list>
    /// </summary>
    private UsingAliasScope? MergeAliasesForGroup(
        SyntaxTree? primarySyntaxTree,
        IReadOnlyList<INamedTypeSymbol> groupTypes
    )
    {
        var layerA = UsingAliasesOf(groupTypes);

        var filePath = primarySyntaxTree?.FilePath ?? string.Empty;
        Context.SynthesizedAliasesByFile.TryGetValue(filePath, out var synthesized);
        Context.ImportAliasOverrides.TryGetValue(filePath, out var layerB);
        return ImportAliasResolver.Merge(layerA, synthesized, layerB);
    }

    /// <summary>The <c>using</c> aliases in scope of one emitted file.</summary>
    private IReadOnlyList<UsingAlias> UsingAliasesOf(IReadOnlyList<INamedTypeSymbol> groupTypes)
    {
        _globalAliases ??= UsingAliasResolver.GlobalAliases(Context.Compilation);

        return UsingAliasResolver.ResolveForGroup(
            Context.Compilation,
            _globalAliases,
            groupTypes,
            type => DeclaresType(groupTypes, type)
        );
    }

    /// <summary>
    /// Reports MS0070 for an emitted file whose files declare one alias name for two
    /// types (two files of an <c>[EmitInFile]</c> group or a partial type): the module
    /// binds the name to one of them, so the other uses would silently read it.
    /// </summary>
    private void ReportAliasConflicts(IEnumerable<TypeFileGroup> groups)
    {
        foreach (var group in groups.Where(group => group.GuardModuleOf is null))
        {
            foreach (
                var (first, second) in UsingAliasResolver.Conflicts(UsingAliasesOf(group.Types))
            )
            {
                ReportDiagnostic(
                    new MetanoDiagnostic(
                        MetanoDiagnosticSeverity.Error,
                        DiagnosticCodes.ImportedNameClash,
                        $"The alias '{second.Alias}' names both '{first.Symbol.ToDisplayString()}' "
                            + $"and '{second.Symbol.ToDisplayString()}' in '{group.FileName}'; the "
                            + "emitted module binds it to one of them. Rename one of the aliases.",
                        second.Location
                    )
                );
            }
        }
    }

    /// <summary>
    /// Whether one of a file group's types is <paramref name="type"/> or encloses it.
    /// </summary>
    private static bool DeclaresType(
        IReadOnlyList<INamedTypeSymbol> groupTypes,
        INamedTypeSymbol type
    )
    {
        for (var current = type; current is not null; current = current.ContainingType)
        {
            if (groupTypes.Contains(current.OriginalDefinition, SymbolEqualityComparer.Default))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Builds the union of <see cref="IrRuntimeRequirement"/> facts for every type in
    /// the file group. The IR scanner only needs the type's declared shape (no bodies,
    /// no compilation context), so we run it for every supported kind regardless of
    /// which emitter handled the actual TS lowering. Types that don't go through any
    /// IR extractor today (synthetic top-level entry points, [Import]/[Ignore] types)
    /// are simply skipped — the legacy walker still picks up their template-level
    /// runtime needs.
    /// </summary>
    private IReadOnlySet<IrRuntimeRequirement> ScanIrRuntimeRequirements(
        IReadOnlyList<INamedTypeSymbol> types,
        IDictionary<INamedTypeSymbol, IrTypeDeclaration> irCache
    )
    {
        var acc = new HashSet<IrRuntimeRequirement>();

        foreach (var type in types)
            ScanTypeAndEmittedNested(type, acc, irCache);

        // The core asks for HashCode wherever value equality is synthesized.
        // The synthesized hashCode references the helper itself
        // (TsRuntimeHelperReference), as UUID does, so the import follows what
        // the bridge emits: a hashCode a user field keeps leaves no unused
        // HashCode import (noUnusedLocals).
        acc.RemoveWhere(requirement => requirement.Category is IrRuntimeCategory.Hashing);

        return acc;
    }

    /// <summary>
    /// Accumulates the runtime requirements for <paramref name="type"/> and every nested
    /// type the target emits into the same file (<see cref="TypeAndEmittedNested"/>).
    /// Nested companion variants are emitted into the parent's file by
    /// <see cref="TransformNestedTypes"/>, so the helpers their bodies use (e.g.
    /// <c>valueEquals</c> for a non-strict variant field) must be imported there too.
    /// Runtime collection stays a target concern because only the target knows which
    /// nested types share the parent's file.
    /// </summary>
    private void ScanTypeAndEmittedNested(
        INamedTypeSymbol type,
        HashSet<IrRuntimeRequirement> acc,
        IDictionary<INamedTypeSymbol, IrTypeDeclaration> irCache
    )
    {
        foreach (var emitted in TypeAndEmittedNested(type))
        {
            var typeIr = ExtractIrForRequirementScan(emitted, irCache);

            if (typeIr is not null)
                acc.UnionWith(IrRuntimeRequirementScanner.Scan(typeIr));

            if (SymbolHelper.IsJsonSerializerContext(emitted))
                acc.UnionWith(
                    new JsonSerializerContextTransformer(Context).RuntimeRequirementsOf(emitted)
                );
        }
    }

    /// <summary>
    /// <paramref name="type"/> and every nested type the target emits into its file.
    /// Recursion is bounded by type-nesting depth and gated by
    /// <see cref="ShouldEmitNestedType"/> so a nested type the backend does not emit is
    /// never visited.
    /// </summary>
    private IEnumerable<INamedTypeSymbol> TypeAndEmittedNested(INamedTypeSymbol type)
    {
        // [Import]/[Ignore] types are discoverable but emit no declaration (BuildTypeStatements
        // skips them). The recursion gate ShouldEmitNestedType lets an [Import] nested variant
        // through (it is still IsTranspilable), so this guard is what drops it — without it a
        // non-emitted variant's fields would pull a spurious runtime import.
        if (SymbolHelper.HasImport(type) || SymbolHelper.HasIgnore(type, TargetLanguage.TypeScript))
            yield break;

        // Synthetic top-level entry points are wrapped in a class but emitted as
        // module-level code by EmitTopLevelStatements; the IR class extraction would
        // produce an irrelevant shape, so skip it.
        if (
            ir.EntryPoint is not null
            && SymbolEqualityComparer.Default.Equals(type, ir.EntryPoint.ContainingType)
        )
            yield break;

        yield return type;

        foreach (var nested in type.GetTypeMembers().Where(ShouldEmitNestedType))
        foreach (var emitted in TypeAndEmittedNested(nested))
            yield return emitted;
    }

    /// <summary>
    /// The names the constructor scopes of every class this file emits bind, so an
    /// imported binding they shadow takes one alias across the file
    /// (<see cref="ConstructorScopeAliases.FileScope"/>, W10-10).
    /// </summary>
    private HashSet<string> ConstructorScopeNamesOf(
        IReadOnlyList<INamedTypeSymbol> types,
        IDictionary<INamedTypeSymbol, IrTypeDeclaration> irCache
    ) =>
        types
            .SelectMany(TypeAndEmittedNested)
            .Where(type => type.TypeKind is TypeKind.Class or TypeKind.Struct)
            .Select(type => ExtractIrForRequirementScan(type, irCache))
            .OfType<IrClassDeclaration>()
            .SelectMany(ConstructorScopeAliases.BoundNamesOf)
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// A JsonSerializerContext is emitted by <see cref="JsonSerializerContextTransformer"/>
    /// from the symbol, not from IR: its IR is extracted only to collect the runtime
    /// requirements (e.g. <c>Temporal</c>) of the types it serializes. Its System.Text.Json
    /// source-generated members are never emitted, so the unsupported expressions in them
    /// must not surface as MS0001 against generated code the user cannot change.
    /// </summary>
    private IrTypeDeclaration? ExtractIrForRequirementScan(
        INamedTypeSymbol type,
        IDictionary<INamedTypeSymbol, IrTypeDeclaration> irCache
    )
    {
        if (!SymbolHelper.IsJsonSerializerContext(type))
            return GetOrExtractIr(type, irCache);

        using var muted = ExtractionDiagnostics.Suppress();

        return GetOrExtractIr(type, irCache);
    }

    /// <summary>
    /// Groups discovered types into file buckets. Types decorated with
    /// <c>[EmitInFile("name")]</c> share a bucket keyed by <c>(namespace, name)</c>;
    /// everything else falls back to its own bucket keyed by <c>(namespace, kebab-case-of-type-name)</c>.
    /// Types in the same group preserve discovery order so the file's declarations are
    /// emitted in the same order as the source assembly walked them.
    /// </summary>
    private List<TypeFileGroup> GroupTypesByFile(IReadOnlyList<INamedTypeSymbol> types)
    {
        // Use an OrderedDictionary-like structure: a list of groups + a lookup for
        // existing keys. This preserves insertion order so the output is deterministic.
        var groups = new List<TypeFileGroup>();
        var byKey = new Dictionary<(string Namespace, string FileName), TypeFileGroup>();

        // Track the namespace conflict case: same file name appears in two namespaces.
        var seenFileNames = new Dictionary<string, string>();

        foreach (var type in types)
        {
            var ns = PathNaming.GetNamespace(type);
            var explicitFile = SymbolHelper.GetEmitInFile(type);
            var fileName =
                explicitFile is not null && explicitFile.Length > 0
                    ? SymbolHelper.ToKebabCase(explicitFile)
                    : SymbolHelper.ToKebabCase(Context.ResolveTsName(type));

            // MS0008: when a type opts into [EmitInFile], the file name must be unique
            // per namespace. If we've seen the same file name in a different namespace,
            // that's an ambiguous folder placement.
            if (
                explicitFile is not null
                && seenFileNames.TryGetValue(fileName, out var firstNs)
                && firstNs != ns
            )
            {
                ReportDiagnostic(
                    new MetanoDiagnostic(
                        MetanoDiagnosticSeverity.Error,
                        DiagnosticCodes.EmitInFileConflict,
                        $"[EmitInFile(\"{explicitFile}\")] on type '{type.ToDisplayString()}' "
                            + $"conflicts with another type that uses the same file name in namespace "
                            + $"'{firstNs}'. Co-located types must share a namespace.",
                        type.Locations.FirstOrDefault()
                    )
                );
                continue;
            }
            seenFileNames.TryAdd(fileName, ns);

            var key = (ns, fileName);
            if (!byKey.TryGetValue(key, out var group))
            {
                group = new TypeFileGroup(ns, fileName, new List<INamedTypeSymbol>());
                byKey[key] = group;
                groups.Add(group);
            }
            group.Types.Add(type);
        }

        return groups.ConvertAll(group =>
            group with
            {
                Types = [.. CoLocatedTypeOrder.BasesFirst(group.Types)],
            }
        );
    }

    private bool HasGuardModule(INamedTypeSymbol type) =>
        Context.GuardModuleTypeKeys.Contains(type.GetCrossAssemblyOriginKey());

    /// <summary>
    /// One guard-module group per top-level <c>[StrictUnionGuard]</c> base with
    /// variants, beside the base's file: <c>shape.ts</c> → <c>shape.guard.ts</c>
    /// (spec 011 FR-029).
    /// </summary>
    private IEnumerable<TypeFileGroup> GuardModuleGroups(IEnumerable<TypeFileGroup> groups)
    {
        var guards = new TypeGuardBuilder(Context);

        foreach (var group in groups)
        {
            foreach (var type in group.Types.Where(HasGuardModule))
            {
                if (guards.StrictVariantsOf(type) is not { Count: > 0 } variants)
                    continue;

                yield return new TypeFileGroup(
                    group.Namespace,
                    group.FileName + TypeScriptTransformContext.GuardModuleSuffix,
                    [type, .. variants]
                )
                {
                    GuardModuleOf = type,
                };
            }
        }
    }

    /// <summary>
    /// The module path (relative, without extension) every grouped type is emitted
    /// to, the key the barrel orders its lines by.
    /// </summary>
    private IReadOnlyDictionary<INamedTypeSymbol, string> ModulesOf(
        IEnumerable<TypeFileGroup> groups
    )
    {
        var modules = new Dictionary<INamedTypeSymbol, string>(SymbolEqualityComparer.Default);

        foreach (var group in groups)
        {
            var module = ModulePath.Of(
                Context.PathNaming.GetRelativePath(group.Namespace, group.FileName, false)
            );

            foreach (var type in group.Types)
                modules.TryAdd(type, module);
        }

        return modules;
    }

    private sealed record TypeFileGroup(
        string Namespace,
        string FileName,
        List<INamedTypeSymbol> Types
    )
    {
        /// <summary>
        /// The <c>[StrictUnionGuard]</c> base whose guard module this group
        /// emits (spec 011 FR-029): the file holds only the base's guards, and
        /// <see cref="Types"/> lists the base and its variants, whose guards it
        /// imports, so the group's cache closure covers them.
        /// </summary>
        public INamedTypeSymbol? GuardModuleOf { get; init; }
    }

    /// <summary>
    /// What the setup phase hands the group transforms: the constructor access
    /// facts and the overload claims of the classes this transform emits.
    /// </summary>
    private sealed record GroupTransformFacts(
        ConstructorAccessFacts AccessFacts,
        TsOverloadClaimsRegistry OverloadClaims
    );

    /// <summary>
    /// One run of the per-group transform: the groups by output file, the closure
    /// hash of each group the per-group cache keys (empty when the cache is off),
    /// and what each group produced.
    /// </summary>
    private sealed record GroupTransformRun(
        IReadOnlyList<TypeFileGroup> Groups,
        IReadOnlyDictionary<string, string> Closures,
        GroupOutcomes Outcomes
    );

    /// <summary>
    /// Reports the MS0070 clashes of every group (#504) and returns, per group, the
    /// project type each shared name binds (#743). Runs over every group, the groups the
    /// per-group cache reuses included, so a cache hit still reports; a guard module
    /// binds only the types it declares.
    /// </summary>
    private Dictionary<
        string,
        IReadOnlyDictionary<string, IrTranspilableTypeRef>
    > ResolveSameNameTypes(IEnumerable<TypeFileGroup> groups, SameNameTypeReferences references)
    {
        var bindings = new Dictionary<string, IReadOnlyDictionary<string, IrTranspilableTypeRef>>(
            StringComparer.Ordinal
        );

        if (references.IsEmpty)
            return bindings;

        var validator = new SameNameTypeClashValidator(Context);

        foreach (var group in groups)
        {
            // A guard module refers only to the base and the variants it declares, never
            // to what their bodies reference: no clash to report, only declared bindings.
            if (group.GuardModuleOf is not null)
            {
                bindings[GroupKey(group)] = references.BindingsIn(group.Types, []);

                continue;
            }

            var primaryTree = group.Types[0].DeclaringSyntaxReferences.FirstOrDefault()?.SyntaxTree;

            var groupReferences = references.In(
                group.Types,
                MergeAliasesForGroup(primaryTree, group.Types)
            );

            foreach (
                var finding in validator.Validate(group.FileName, group.Types, groupReferences)
            )
                ReportDiagnostic(finding);

            bindings[GroupKey(group)] = references.BindingsIn(group.Types, groupReferences);
        }

        return bindings;
    }

    private static string GroupKey(TypeFileGroup group) => $"{group.Namespace}/{group.FileName}";

    /// <summary>
    /// Builds the per-group closure hash map (ADR-0023). The signature
    /// hash index is amortised: a type appearing in N groups gets
    /// hashed once. A group whose constructors depend on another file
    /// (FR-049: a <c>SerializerContext</c> or a derived class elsewhere) also
    /// keys on <paramref name="constructorAccessFacts"/> for its types. Every
    /// group keys on the whole runtime type reachability
    /// (<paramref name="runtimeTypesFingerprint"/>, spec 011 D29): a descriptor
    /// read in any body depends on it.
    /// </summary>
    private static Dictionary<string, string> ComputePerGroupClosure(
        IrCompilation ir,
        IReadOnlyList<TypeFileGroup> groups,
        ConstructorAccessFacts constructorAccessFacts,
        string runtimeTypesFingerprint
    )
    {
        var allTypes = groups
            .SelectMany(g => g.Types)
            .Distinct(SymbolEqualityComparer.Default)
            .Cast<INamedTypeSymbol>();

        var sigIndex = GroupClosureHasher.BuildSignatureHashIndex(allTypes);
        var graph = IrTypeDependencyGraph.Build(ir);

        var result = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var group in groups)
        {
            var fqns = group.Types.Select(IrTypeDependencyGraph.QualifiedName);
            var closure = GroupClosureHasher.HashGroupClosure(fqns, graph, sigIndex);
            var constructorFacts = constructorAccessFacts.FingerprintOf(group.Types);

            var parts = new[] { closure, constructorFacts, runtimeTypesFingerprint }.Where(part =>
                part.Length > 0
            );

            result[GroupKey(group)] = string.Join("|", parts);
        }

        return result;
    }

    /// <summary>
    /// Loads the per-group cache only when the host enabled the
    /// cache path AND the cached configuration fingerprint matches
    /// the current run's. A mismatch discards every entry so a
    /// flag flip (e.g., toggling <c>--strip-interface-prefix</c>) or
    /// a different <c>--file-prefix</c> never serves stale bytes.
    /// </summary>
    private GroupCacheFile? LoadGroupCacheIfValid()
    {
        if (CacheOutputDir is null)
            return null;
        var cache = GroupCacheFile.TryRead(CacheOutputDir);
        if (cache is null)
            return null;
        if (
            !string.Equals(
                cache.ConfigurationFingerprint,
                GroupCacheFingerprint(),
                StringComparison.Ordinal
            )
        )
            return null;
        return cache;
    }

    /// <summary>
    /// The inputs that discard the whole group cache when they change: the configuration,
    /// the identity of every referenced package (name and <c>SubpathRoot</c>), every
    /// dependency version a group can record, every reference, the declarations of the
    /// current assembly and what the reified type analysis learned from its bodies. A group's closure hash covers the types its signatures depend on,
    /// while a body also spells what it calls: fast-path names, parameter names and default
    /// values declared in another file or in a referenced project
    /// (<see cref="DeclarationSurfaceHasher"/>). Without the package entries a producer that
    /// changes its <c>SubpathRoot</c> or version would leave consumer groups reused with
    /// stale specifiers (spec 008) or dependencies (#299).
    /// </summary>
    private string GroupCacheFingerprint() =>
        _groupCacheFingerprint ??= BuildGroupCacheFingerprint();

    private string BuildGroupCacheFingerprint()
    {
        var referencedPackages = ir
            .CrossAssemblyOrigins.Values.Select(origin =>
                $"{origin.PackageId}:{origin.PackageSubpathRoot}"
            )
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);

        return $"{CacheConfigurationFingerprint ?? string.Empty};"
            + "runtime-types-v1;"
            + $"referencedPackages={string.Join(",", referencedPackages)};"
            + $"dependencyVersions={string.Join(",", DependencyVersionCandidates())};"
            + $"references={ReferenceFingerprint()};"
            + $"reified={ir.ReifiedTypeAnalysis.Fingerprint()};"
            + $"declarations={DeclarationSurfaceHasher.Hash(compilation)}";
    }

    private string ReferenceFingerprint()
    {
        var references = CacheKeyBuilder
            .ComputeReferenceFingerprints(compilation)
            .OrderBy(entry => entry.Key, StringComparer.Ordinal)
            .Select(entry => $"{entry.Key}={entry.Value}");

        return FileMetadataExtractor.Sha256(string.Join("\n", references));
    }

    /// <summary>
    /// Every <c>package@version</c> the run-wide inputs let a group record: each
    /// referenced <c>[EmitPackage]</c> assembly's resolved version (the explicit
    /// <c>Version</c>, else the assembly identity version, as the type-origin resolver
    /// stages it), each BCL export, and each type-level <c>[Import]</c>. Member-level
    /// <c>[Import(Version)]</c> declarations outside the current assembly are not
    /// covered; they are not part of the IR's run-wide maps.
    /// </summary>
    private IEnumerable<string> DependencyVersionCandidates()
    {
        var referencedPackageVersions = compilation
            .References.Select(compilation.GetAssemblyOrModuleSymbol)
            .OfType<IAssemblySymbol>()
            .Where(asm => !SymbolEqualityComparer.Default.Equals(asm, compilation.Assembly))
            .Select(ReferencedPackageVersion)
            .OfType<string>();

        var bclExportVersions = ir.BclExports.Values.Select(export =>
            $"{export.FromPackage}@{export.Version}"
        );

        var externalImportVersions = ir.ExternalImports.Values.Select(import =>
            $"{import.From}@{import.Version}"
        );

        return referencedPackageVersions
            .Concat(bclExportVersions)
            .Concat(externalImportVersions)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);
    }

    /// <summary>
    /// <c>package@version</c> for a referenced assembly that declares a TypeScript
    /// <c>[EmitPackage]</c>, or <c>null</c> when it declares none.
    /// </summary>
    private static string? ReferencedPackageVersion(IAssemblySymbol assembly)
    {
        var emitTargetValue = (int)TargetLanguage.TypeScript.ToEmitTarget();

        if (SymbolHelper.GetEmitPackageInfo(assembly, emitTargetValue) is not { } package)
            return null;

        var version = package.Version ?? RoslynTypeQueries.FormatAssemblyVersion(assembly);

        return $"{package.Name}@{version}";
    }

    private bool TryReuseFromCache(
        string groupKey,
        GroupCacheFile? cachedGroups,
        IReadOnlyDictionary<string, string> closures,
        [NotNullWhen(true)] out TsSourceFile? stub,
        [NotNullWhen(true)] out GroupCacheEntry? entry
    )
    {
        stub = null;
        entry = null;
        if (CacheOutputDir is null || cachedGroups is null)
            return false;
        if (!closures.TryGetValue(groupKey, out var closure))
            return false;
        if (!cachedGroups.Groups.TryGetValue(groupKey, out var cachedEntry))
            return false;
        if (!string.Equals(cachedEntry.ClosureHash, closure, StringComparison.Ordinal))
            return false;
        if (cachedEntry.Files.Count != 1)
            return false;
        var meta = cachedEntry.Files[0];
        if (!FileMetadataExtractor.IsSafeRelativePath(meta.Path))
            return false;
        var diskPath = Path.Combine(
            CacheOutputDir,
            meta.Path.Replace('/', Path.DirectorySeparatorChar)
        );
        if (!File.Exists(diskPath))
            return false;

        var diskContent = File.ReadAllText(diskPath);
        var prefixBlock = string.IsNullOrEmpty(CacheFilePrefix) ? null : CacheFilePrefix + "\n";
        if (
            prefixBlock is not null
            && diskContent.StartsWith(prefixBlock, StringComparison.Ordinal)
        )
            diskContent = diskContent[prefixBlock.Length..];

        // Content-hash gate: a hand-edited output file (or any
        // out-of-band change) flips the hash and forces a miss.
        if (
            !string.Equals(
                FileMetadataExtractor.Sha256(diskContent),
                meta.ContentHash,
                StringComparison.Ordinal
            )
        )
            return false;

        _cachedFileContents[meta.Path] = diskContent;
        stub = FileMetadataExtractor.BuildStub(meta);
        entry = cachedEntry;
        return true;
    }

    private void WriteGroupCache(
        IReadOnlyList<TypeFileGroup> groups,
        IReadOnlyDictionary<string, string> closures,
        GroupOutcomes outcomes
    )
    {
        if (CacheOutputDir is null)
            return;
        // Skip the write when the transform produced errors: the
        // host will abort emit, so persisting entries for files
        // that were never written would seed stale cache hits on
        // the next run.
        if (_diagnostics.Any(d => d.Severity == MetanoDiagnosticSeverity.Error))
            return;
        var entries = new Dictionary<string, GroupCacheEntry>(StringComparer.Ordinal);

        for (var i = 0; i < groups.Count; i++)
        {
            var key = GroupKey(groups[i]);
            if (!closures.TryGetValue(key, out var closure))
                continue;
            var emission = outcomes.Emissions[i] ?? GroupEmission.Empty;

            if (emission.Files.Count == 0 || !emission.IsCacheable)
                continue;

            entries[key] = new GroupCacheEntry(closure, emission.Files, emission.Dependencies)
            {
                CheckedCasts = outcomes.CheckedCasts[i].Order(StringComparer.Ordinal).ToList(),
            };
        }

        var cache = new GroupCacheFile(
            GroupCacheFile.CurrentFormatVersion,
            GroupCacheFingerprint(),
            entries
        );
        cache.Write(CacheOutputDir);
    }

    /// <summary>
    /// Rewrites every top-level transpilable interface whose C# name
    /// matches <c>^I[A-Z]</c> in both
    /// <paramref name="typeNamesBySymbol"/> (read by
    /// <see cref="TypeScriptTransformContext.ResolveTsName"/> and the
    /// interface-bridge <c>nameOverride</c> plumbing) and
    /// <paramref name="transpilableTypesDict"/> (read by
    /// <see cref="ImportCollector"/> + guard builder). An interface
    /// whose stripped name would collide with another top-level type
    /// in the same enclosing scope (namespace for top-level types,
    /// containing-type for nested ones) keeps the prefix and
    /// surfaces <c>MS0017</c> so the consumer notices and picks an
    /// explicit rename. Interfaces that already carry a
    /// <c>[Name(TypeScript, "…")]</c> override skip the pass — the
    /// author-chosen name wins. Nested interfaces are deliberately
    /// out of scope for this first slice; they retain their original
    /// names because the downstream lowering has not yet been
    /// audited for a rename there.
    /// </summary>
    private static void ApplyInterfacePrefixStrip(
        IReadOnlyList<INamedTypeSymbol> transpilableTypes,
        Dictionary<string, string> typeNamesBySymbol,
        Dictionary<string, IrTranspilableTypeRef> transpilableTypesDict,
        Dictionary<string, string> nameRenames,
        List<MetanoDiagnostic> diagnostics
    )
    {
        // Index the sibling space once so collision checks stay O(1).
        // The scope key is the type's *enclosing container*: the
        // containing type (`…+Outer`) when the interface is nested,
        // or the namespace display string for top-level types. Using
        // `ToDisplayString()` on the namespace would falsely collide
        // nested interfaces across different outer types that happen
        // to share a namespace.
        var scopeIndex = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var t in transpilableTypes)
        {
            var scope = GetEnclosingScopeKey(t);
            var key = t.GetCrossAssemblyOriginKey();
            if (!typeNamesBySymbol.TryGetValue(key, out var emitted))
                emitted = t.Name;
            if (!scopeIndex.TryGetValue(scope, out var bucket))
            {
                bucket = new HashSet<string>(StringComparer.Ordinal);
                scopeIndex[scope] = bucket;
            }
            bucket.Add(emitted);
        }

        foreach (var type in transpilableTypes)
        {
            if (type.TypeKind != TypeKind.Interface)
                continue;
            // Nested interfaces skip the rewrite in this slice — the
            // bridge + file-naming paths for nested types have not
            // been audited for the renamed identifier, and a mixed
            // shape (stripped top-level but prefixed nested) would
            // surprise consumers. Follow-up work can lift this.
            if (type.ContainingType is not null)
                continue;
            var key = type.GetCrossAssemblyOriginKey();
            if (!typeNamesBySymbol.TryGetValue(key, out var current))
                continue;
            // `[Name(TypeScript, "…")]` wins. If the frontend-stored
            // name differs from the Roslyn name, an override is
            // already in play — leave it alone.
            if (!string.Equals(current, type.Name, StringComparison.Ordinal))
                continue;
            if (!LooksLikeInterfacePrefix(current))
                continue;

            var stripped = current[1..];
            var scope = GetEnclosingScopeKey(type);
            var siblings = scopeIndex[scope];
            if (siblings.Contains(stripped))
            {
                var ns = type.ContainingNamespace is { IsGlobalNamespace: false } nsSymbol
                    ? nsSymbol.ToDisplayString()
                    : null;
                var location = ns is null ? "the global namespace" : $"namespace '{ns}'";
                diagnostics.Add(
                    new MetanoDiagnostic(
                        MetanoDiagnosticSeverity.Warning,
                        DiagnosticCodes.InterfacePrefixCollision,
                        $"Cannot strip the 'I' prefix from '{current}' in {location} — "
                            + $"another top-level type named '{stripped}' already lives in "
                            + $"the same scope. Keeping the prefixed name. Rename the "
                            + $"conflicting type or set [Name(TypeScript, \"…\")] to resolve.",
                        type.Locations.FirstOrDefault()
                    )
                );
                continue;
            }

            typeNamesBySymbol[key] = stripped;
            siblings.Remove(current);
            siblings.Add(stripped);
            RewriteTranspilableTypeEntry(transpilableTypesDict, current, stripped);
            nameRenames[current] = stripped;
        }
    }

    /// <summary>
    /// A top-level type named like a strict-mode reserved word
    /// (<c>class @implements</c>) is declared under a module-level binding, an
    /// identifier position, so it takes the escaped name (<c>implements_</c>) in
    /// the same dictionaries the interface-prefix strip rewrites. A <c>[Name]</c>
    /// override wins.
    /// </summary>
    private static void ApplyStrictModeEscape(
        IReadOnlyList<INamedTypeSymbol> transpilableTypes,
        Dictionary<string, string> typeNamesBySymbol,
        Dictionary<string, IrTranspilableTypeRef> transpilableTypesDict,
        Dictionary<string, string> nameRenames
    )
    {
        foreach (var type in transpilableTypes.Where(t => t.ContainingType is null))
        {
            var key = type.GetCrossAssemblyOriginKey();

            if (
                !typeNamesBySymbol.TryGetValue(key, out var current)
                || current != type.Name
                || TypeScriptTransformContext.EscapedOwnName(type) is var escaped
                    && escaped == current
            )
                continue;

            typeNamesBySymbol[key] = escaped;
            RewriteTranspilableTypeEntry(transpilableTypesDict, current, escaped);
            nameRenames[current] = escaped;
        }
    }

    /// <summary>
    /// Propagates the rewritten name into
    /// <see cref="TypeScriptTransformContext.TranspilableTypes"/>.
    /// The frontend registers each entry under its source name (and
    /// its TS alias when they diverge). Under the strip, the source
    /// name (<c>IIssueRepository</c>) goes away from the dict and
    /// the stripped form (<c>IssueRepository</c>) becomes the
    /// consumer-visible key, with <c>TsName</c> + <c>FileName</c>
    /// updated so the import collector emits the rewritten file
    /// path and identifier.
    /// </summary>
    private static void RewriteTranspilableTypeEntry(
        Dictionary<string, IrTranspilableTypeRef> dict,
        string sourceName,
        string stripped
    )
    {
        if (!dict.TryGetValue(sourceName, out var entry))
            return;
        var rewrittenFileName = string.Equals(entry.FileName, SymbolHelper.ToKebabCase(sourceName))
            ? SymbolHelper.ToKebabCase(stripped)
            : entry.FileName;
        var updated = entry with { TsName = stripped, FileName = rewrittenFileName };
        dict.Remove(sourceName);
        dict[stripped] = updated;
    }

    private static string GetEnclosingScopeKey(INamedTypeSymbol type) =>
        type.ContainingType is { } outer
            ? outer.ToDisplayString()
            : (
                type.ContainingNamespace is { IsGlobalNamespace: false } ns
                    ? ns.ToDisplayString()
                    : string.Empty
            );

    /// <summary>
    /// Matches <c>^I[A-Z]</c> — captures <c>IFoo</c> and
    /// <c>ISO8601</c> alike. <c>[Name(TypeScript, "…")]</c> is the
    /// documented escape hatch for names users explicitly want to
    /// keep (<c>IOrder</c> that is not an interface, acronym-led
    /// names).
    /// </summary>
    private static bool LooksLikeInterfacePrefix(string name) =>
        name.Length >= 2 && name[0] == 'I' && char.IsUpper(name[1]);

    /// <summary>
    /// Lowers an <c>[ExportedAsModule]</c> static class (or any static class
    /// holding extension methods / extension blocks) through
    /// <see cref="IrToTsModuleBridge"/>. The body of a single
    /// <c>[ModuleEntryPoint]</c> is unwrapped as top-level module statements
    /// after the regular functions. Returns <c>true</c> when the type was
    /// handled (even if only diagnostics were emitted) and <c>false</c> only
    /// when the body coverage probe rejects it — at which point the caller
    /// produces no output for the type.
    /// </summary>
    private bool TryEmitModuleViaIr(
        INamedTypeSymbol type,
        List<TsTopLevel> sink,
        IrToTsBridgeContext lowering
    )
    {
        if (!Context.UseIrBodiesWhenCovered)
            return false;
        // Walk members once to find the entry point AND surface the
        // multiple-[ModuleEntryPoint] diagnostic.
        IMethodSymbol? entryPoint = null;
        var diagnosed = false;
        foreach (var member in type.GetMembers())
        {
            if (member is IMethodSymbol m && SymbolHelper.HasModuleEntryPoint(m))
            {
                if (entryPoint is not null)
                {
                    ReportInvalidEntryPoint(
                        m,
                        $"Type '{type.Name}' declares multiple [ModuleEntryPoint] "
                            + "methods. Only one is allowed per class."
                    );
                    diagnosed = true;
                    continue;
                }
                entryPoint = m;
            }
        }

        var functions = IrModuleFunctionExtractor
            .Extract(type, Context.Extraction)
            .Select(OutParameterLowering.Lower)
            // IrModuleFunctionExtractor emits every public method. Strip the
            // entry point — its body is unwrapped separately below.
            .Where(f =>
                entryPoint is null
                || !string.Equals(f.Name, entryPoint.Name, StringComparison.Ordinal)
            )
            .ToList();

        // Validate + extract entry point body. Invalid signatures surface
        // diagnostics here and the entry point is dropped; ordinary module
        // functions still emit so the rest of the file is salvageable.
        IReadOnlyList<IrStatement>? entryBody = null;
        if (entryPoint is not null)
        {
            if (entryPoint.Parameters.Length > 0)
            {
                ReportInvalidEntryPoint(
                    entryPoint,
                    $"[ModuleEntryPoint] method '{entryPoint.Name}' must have no parameters."
                );
                entryPoint = null;
                diagnosed = true;
            }
            else if (!IsValidEntryPointReturn(entryPoint.ReturnType))
            {
                ReportInvalidEntryPoint(
                    entryPoint,
                    $"[ModuleEntryPoint] method '{entryPoint.Name}' must return void, Task, "
                        + $"or ValueTask. Found: {entryPoint.ReturnType.ToDisplayString()}."
                );
                entryPoint = null;
                diagnosed = true;
            }
            else
            {
                var export = SymbolHelper.GetExportVarFromBody(entryPoint);

                (entryBody, var pinnedCollisions) = ExtractMethodBody(entryPoint, export?.Name);

                // A local promoted by [ExportVarFromBody] is the module's
                // surface, so it keeps its name and the colliding binding is
                // renamed instead. Only a collision the rename cannot resolve
                // (the other binding is not renamable either) is reported,
                // against the attribute's C# argument (#398); a collision
                // between two other bindings is MS0003, reported by the
                // disambiguator itself.
                if (pinnedCollisions.Count > 0 && export is { } pinned)
                {
                    ReportInvalidEntryPoint(
                        entryPoint,
                        $"[ExportVarFromBody(\"{pinned.Name}\")] on '{entryPoint.Name}' names a "
                            + $"local whose emitted name collides with another binding that "
                            + "cannot be renamed; rename one of them so the exported name is "
                            + "unambiguous."
                    );
                }

                if (entryBody is null || !IrBodyCoverageProbe.IsFullyCovered(entryBody))
                {
                    ReportUnsupportedBody(
                        entryPoint,
                        $"[ModuleEntryPoint] body of '{type.Name}.{entryPoint.Name}' contains "
                            + "constructs that the IR pipeline does not model yet; the type was skipped."
                    );
                    return true;
                }
            }
        }

        var variables = ExtractDeclarableModuleVariables(type, ref diagnosed);

        // No work to do: when a diagnostic was already raised, swallow the
        // type so the caller's `sink.Count == startCount` check skips file
        // emission without falling back to a now-deleted legacy path.
        if (functions.Count == 0 && entryBody is null && variables.Count == 0)
            return diagnosed;

        if (ReportModuleNameCollisions(type, functions, variables))
            return true;

        if (ReportUndispatchedOverloads(type, functions))
            return true;

        foreach (var fn in functions)
        {
            if (fn.Body is null || !IrBodyCoverageProbe.IsFullyCovered(fn.Body))
            {
                ReportUnsupportedBody(
                    type,
                    $"Module function '{type.Name}.{fn.Name}' contains constructs that the IR "
                        + "pipeline does not model yet; the type was skipped."
                );
                return true;
            }
        }

        // Module state first: C# runs static initializers before any member of
        // the class is used, and the functions below may read it.
        IrToTsModuleBridge.ConvertVariables(variables, sink, Context.BclOverrides, lowering);

        EmitModuleFunctions(type, functions, sink, lowering);

        // Entry point body flows as top-level module statements after the
        // ordinary functions, so it can reference them.
        if (entryBody is not null && entryPoint is not null)
        {
            var exportInfo = SymbolHelper.GetExportVarFromBody(entryPoint);
            if (exportInfo is { AsDefault: true, InPlace: true })
            {
                ReportInvalidEntryPoint(
                    entryPoint,
                    $"[ExportVarFromBody(\"{exportInfo.Name}\")] on "
                        + $"'{entryPoint.Name}' cannot combine AsDefault = true with "
                        + $"InPlace = true. Default exports must be emitted as a "
                        + $"separate trailing statement; set InPlace = false."
                );
                exportInfo = null;
            }

            var lowered = IrToTsStatementBridge.MapBody(entryBody, lowering).ToList();

            // The attribute names the C# local, so the declaration is matched
            // on the IR body — under the C# name, exactly as written (#390).
            // MapBody lowers one IR statement per TS statement, so the index
            // carries over; the export names the emitted binding, which is
            // what the trailing form references.
            var exportLocalIndex = exportInfo is null
                ? -1
                : IndexOfLocal(entryBody, exportInfo.Name);

            ApplyBodyExport(lowered, exportLocalIndex, exportInfo, entryPoint, sink);
        }

        return true;
    }

    /// <summary>
    /// Emits the lowered entry-point body with the export folded into the
    /// matched declaration: in place (an exported declaration) or as a
    /// trailing export statement referencing the emitted binding. An IR local
    /// that was not found, or whose lowering is not a variable declaration,
    /// cannot be exported — reported instead of silently dropped.
    /// </summary>
    private void ApplyBodyExport(
        List<TsStatement> lowered,
        int exportLocalIndex,
        SymbolHelper.ExportVarFromBodyInfo? exportInfo,
        IMethodSymbol entryPoint,
        List<TsTopLevel> sink
    )
    {
        TsModuleExport? trailingExport = null;

        if (exportInfo is { } export)
        {
            if (lowered.ElementAtOrDefault(exportLocalIndex) is TsVariableDeclaration declaration)
            {
                if (export.InPlace)
                    lowered[exportLocalIndex] = declaration with { Exported = true };
                else
                    trailingExport = new TsModuleExport(declaration.Name, export.AsDefault);
            }
            else
            {
                ReportInvalidEntryPoint(
                    entryPoint,
                    $"[ExportVarFromBody(\"{export.Name}\")] on "
                        + $"'{entryPoint.Name}' could not export the local variable named "
                        + $"'{export.Name}': it was not found in the entry point body, "
                        + "or it does not lower to a variable declaration."
                );
            }
        }

        foreach (var statement in lowered)
            sink.Add(new TsTopLevelStatement(statement, RunsOnImport: true));

        if (trailingExport is not null)
            sink.Add(trailingExport);
    }

    /// <summary>
    /// The position of the <c>IrVariableDeclaration</c> naming
    /// <paramref name="localName"/> (the C# spelling), or <c>-1</c> when the
    /// body declares no such local.
    /// </summary>
    private static int IndexOfLocal(IReadOnlyList<IrStatement> body, string localName)
    {
        for (var i = 0; i < body.Count; i++)
        {
            if (DeclaresLocal(body[i], localName))
                return i;
        }

        return -1;
    }

    private static bool DeclaresLocal(IrStatement statement, string localName) =>
        statement is IrVariableDeclaration declaration && declaration.Name == localName;

    /// <summary>
    /// The static fields and auto-properties a module-shaped class declares as module
    /// variables (<see cref="SymbolHelper.DeclaresModuleVariables"/>). A computed static property
    /// has no variable form, so it is reported as unsupported (setting
    /// <paramref name="diagnosed"/>) and left out.
    /// </summary>
    private IReadOnlyList<IrMemberDeclaration> ExtractDeclarableModuleVariables(
        INamedTypeSymbol type,
        ref bool diagnosed
    )
    {
        if (!type.DeclaresModuleVariables(TargetLanguage.TypeScript))
            return [];

        var members = IrModuleVariableExtractor.Extract(type, Context.Extraction);

        var variables = new List<IrMemberDeclaration>(members.Count);

        foreach (var member in members)
        {
            if (member is IrPropertyDeclaration property && IsComputed(property))
            {
                ReportComputedModuleProperty(type, property);
                diagnosed = true;

                continue;
            }

            variables.Add(member);
        }

        return variables;
    }

    private static bool IsComputed(IrPropertyDeclaration property) =>
        property.Semantics is { HasGetterBody: true } or { HasSetterBody: true };

    private void ReportComputedModuleProperty(
        INamedTypeSymbol type,
        IrPropertyDeclaration property
    ) =>
        Context.ReportDiagnostic(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Error,
                DiagnosticCodes.UnsupportedFeature,
                $"Static property '{type.Name}.{property.Name}' has a getter or setter body, "
                    + "which a static class emitted as a module cannot declare: its call sites read "
                    + "a module variable. Use a field, an auto-property or a method instead.",
                type.GetMembers(property.Name)
                    .OfType<IPropertySymbol>()
                    .FirstOrDefault(symbol => symbol.Parameters.Length == 0)
                    ?.Locations.FirstOrDefault()
            )
        );

    /// <summary>
    /// Emits a module file's functions, grouping each dispatched overload
    /// group (spec 013 FR-032) into one exported dispatcher plus one
    /// exported fast path per overload, and the single functions today's
    /// shape. The group key is the overload identity the extractor recorded
    /// on every member (<see cref="IrOverloadRef"/>), so the group and its
    /// claimed names are decided once for the whole module. A member whose
    /// barrel claim is missing — a type the barrel enumeration does not
    /// cover — stays single and reports MS0001, since a dispatcher without
    /// claimed fast paths could not branch.
    /// </summary>
    private void EmitModuleFunctions(
        INamedTypeSymbol type,
        IReadOnlyList<IrModuleFunction> functions,
        List<TsTopLevel> sink,
        IrToTsBridgeContext lowering
    )
    {
        var singles = new List<IrModuleFunction>();
        var groups = new Dictionary<(IrTypeKey Type, string Member), List<IrModuleFunction>>();

        foreach (var fn in functions)
        {
            if (
                fn.OverloadRef is not { } overload
                || Context.ModuleFunctionClaims.ClaimOf(overload) is null
            )
            {
                if (fn.OverloadRef is { } unresolved)
                {
                    Context.ReportDiagnostic(
                        new MetanoDiagnostic(
                            MetanoDiagnosticSeverity.Warning,
                            DiagnosticCodes.UnsupportedFeature,
                            $"The dispatched module group '{unresolved.MemberName}' of "
                                + $"'{unresolved.DeclaringType.MetadataName}' has no barrel claim; the "
                                + "overloads are emitted as separate exports and calls keep the "
                                + "runtime dispatcher (spec 013 FR-032)."
                        )
                    );
                }

                singles.Add(fn);
                continue;
            }

            var key = (overload.DeclaringType, overload.MemberName);

            if (!groups.TryGetValue(key, out var group))
            {
                group = [];
                groups[key] = group;
            }

            group.Add(fn);
        }

        IrToTsModuleBridge.Convert(singles, sink, lowering);

        foreach (var (key, group) in groups)
        {
            Context.AmbiguousDispatch.ReportFunctions(
                type,
                key.Member,
                group.Select(FunctionOverloadShape.Of).ToList()
            );

            ShadowedOverloadReporter.ReportFunctions(
                type,
                group,
                Context.ModuleFunctionClaims,
                lowering,
                Context.ReportDiagnostic
            );

            IrToTsModuleBridge.ConvertDispatchedGroup(
                group,
                Context.ModuleFunctionClaims,
                sink,
                lowering
            );
        }
    }

    /// <summary>
    /// A module variable and a module function share the module's one value
    /// namespace, so the same emitted name on both would declare it twice
    /// (TS2451). Reports MS0001 for each such name and returns whether any was
    /// found.
    /// </summary>
    private bool ReportModuleNameCollisions(
        INamedTypeSymbol type,
        IReadOnlyList<IrModuleFunction> functions,
        IReadOnlyList<IrMemberDeclaration> variables
    )
    {
        var functionNames = functions
            .Select(IrToTsNamingPolicy.ToFunctionName)
            .ToHashSet(StringComparer.Ordinal);
        var collisions = variables
            .Where(variable =>
                functionNames.Contains(IrToTsNamingPolicy.ToDeclaredModuleVariableName(variable))
            )
            .ToList();

        foreach (var variable in collisions)
        {
            Context.ReportDiagnostic(
                new MetanoDiagnostic(
                    MetanoDiagnosticSeverity.Error,
                    DiagnosticCodes.UnsupportedFeature,
                    $"Module variable '{type.Name}.{variable.Name}' and a module function of "
                        + $"'{type.Name}' are emitted under the same name. Add a "
                        + "[Name(\"...\")] override on one of them.",
                    type.GetMembers(variable.Name)
                        .FirstOrDefault(member => member is not IMethodSymbol)
                        ?.Locations.FirstOrDefault()
                )
            );
        }

        return collisions.Count > 0;
    }

    /// <summary>
    /// Reports module functions emitted under one name outside any dispatched group:
    /// the overloads of a C# 14 <c>extension</c> block member, which the extraction
    /// does not group (#551). Emitting both would declare the function twice (TS2393),
    /// so the type is skipped until block overloads dispatch (#156).
    /// </summary>
    private bool ReportUndispatchedOverloads(
        INamedTypeSymbol type,
        IReadOnlyList<IrModuleFunction> functions
    )
    {
        var duplicates = functions
            .Where(function => function.OverloadRef is null)
            .GroupBy(IrToTsNamingPolicy.ToFunctionName, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .ToList();

        foreach (var group in duplicates)
        {
            Context.ReportDiagnostic(
                new MetanoDiagnostic(
                    MetanoDiagnosticSeverity.Error,
                    DiagnosticCodes.UnsupportedFeature,
                    $"'{type.Name}' emits {group.Count()} module functions named "
                        + $"'{group.Key}': overloads of a C# 14 extension block member are not "
                        + "supported yet. Rename the overloads in C# so each has its own name.",
                    ExtensionBlockMemberLocation(type, group.First().Name, ordinal: 1)
                )
            );
        }

        return duplicates.Count > 0;
    }

    /// <summary>
    /// The location of the <paramref name="ordinal"/>-th (zero-based) method named
    /// <paramref name="name"/> declared inside an extension block of
    /// <paramref name="type"/>, or the type's own location.
    /// </summary>
    private static Location? ExtensionBlockMemberLocation(
        INamedTypeSymbol type,
        string name,
        int ordinal
    ) =>
        type.DeclaringSyntaxReferences.SelectMany(reference =>
                reference.GetSyntax().DescendantNodes().OfType<MethodDeclarationSyntax>()
            )
            .Where(method =>
                method.Identifier.ValueText == name
                && method.Parent?.Kind().ToString() == "ExtensionBlockDeclaration"
            )
            .Skip(ordinal)
            .FirstOrDefault()
            ?.Identifier.GetLocation()
        ?? type.Locations.FirstOrDefault();

    private void ReportInvalidEntryPoint(IMethodSymbol method, string message) =>
        Context.ReportDiagnostic(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Error,
                DiagnosticCodes.InvalidModuleEntryPoint,
                message,
                method.Locations.FirstOrDefault()
            )
        );

    private void ReportUnsupportedBody(ISymbol contextSymbol, string message) =>
        Context.ReportUnsupportedBody(contextSymbol, message);

    /// <summary>
    /// Lowers C# 9+ top-level statements into module-level TS statements. The
    /// synthetic entry point's declaring syntax is the
    /// <see cref="CompilationUnitSyntax"/> that hosts the
    /// <see cref="GlobalStatementSyntax"/> nodes; we walk those directly so
    /// the <c>const x = …</c> promotion + <c>out</c>-argument lowering that
    /// <see cref="IrStatementExtractor.ExtractStatements(IReadOnlyList{StatementSyntax})"/>
    /// applies match the body-extraction path.
    /// </summary>
    private void EmitTopLevelStatements(
        IMethodSymbol syntheticEntryPoint,
        List<TsTopLevel> sink,
        IrToTsBridgeContext lowering
    )
    {
        var syntaxRef = syntheticEntryPoint.DeclaringSyntaxReferences.FirstOrDefault();
        if (syntaxRef is null)
            return;

        var tree = syntaxRef.SyntaxTree;
        var semanticModel = Context.Compilation.GetSemanticModel(tree);
        var stmtExtractor = new IrStatementExtractor(semanticModel, Context.Extraction);

        // GlobalStatementSyntax is always a direct child of CompilationUnitSyntax —
        // walking ChildNodes avoids descending into the bodies of nested types,
        // local functions, or lambdas declared in the file.
        var globalStatements = ((CompilationUnitSyntax)tree.GetRoot())
            .Members.OfType<GlobalStatementSyntax>()
            .Select(g => g.Statement)
            .ToList();

        var irBody = stmtExtractor.ExtractStatements(globalStatements).Statements;

        foreach (var ts in IrToTsStatementBridge.MapBody(irBody, lowering))
            sink.Add(new TsTopLevelStatement(ts, RunsOnImport: true));
    }

    /// <summary>
    /// The extraction context for a method body, with the pinned locals of a
    /// <c>[ExportVarFromBody]</c> export folded into the local-naming
    /// decision so the export is never renamed (#398).
    /// </summary>
    private IrExtractionContext ExtractionContextFor(IReadOnlySet<ISymbol> pinnedLocals) =>
        pinnedLocals.Count == 0
            ? Context.Extraction
            : Context.Extraction with
            {
                LocalNaming = IrToTsNamingPolicy.LocalNaming with { PinnedLocals = pinnedLocals },
            };

    /// <summary>
    /// Extracts a method body with the TypeScript local-naming policy, so
    /// camelCase collisions inside the body are renamed (#398).
    /// <paramref name="exportedLocalName"/> names the <c>[ExportVarFromBody]</c>
    /// export, whose local keeps its emitted name; the returned collision set
    /// names the emitted names of the pinned locals no rename could free.
    /// </summary>
    private (
        IReadOnlyList<IrStatement>? Body,
        IReadOnlySet<string> PinnedCollisions
    ) ExtractMethodBody(IMethodSymbol method, string? exportedLocalName)
    {
        var syntax =
            method.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax()
            as MethodDeclarationSyntax;

        if (syntax is null || (syntax.Body is null && syntax.ExpressionBody is null))
            return (null, new HashSet<string>());

        var model = Context.Compilation.GetSemanticModel(syntax.SyntaxTree);
        var pinnedLocals = ExportedLocalsOf(syntax.Body, exportedLocalName, model);
        var extractor = new IrStatementExtractor(model, ExtractionContextFor(pinnedLocals));
        var body = extractor.ExtractBody(syntax.Body, syntax.ExpressionBody, method.ReturnsVoid);

        return (body.Statements, body.LocalNames.PinnedCollisions);
    }

    /// <summary>
    /// The local an <c>[ExportVarFromBody]</c> export promotes: the one
    /// declared directly in the entry point's own body block under the
    /// exported name. A same-named local of a nested scope (a lambda, an
    /// inner block) is a different symbol and stays renamable.
    /// </summary>
    private static IReadOnlySet<ISymbol> ExportedLocalsOf(
        BlockSyntax? body,
        string? exportedLocalName,
        SemanticModel model
    )
    {
        var pinned = new HashSet<ISymbol>(SymbolEqualityComparer.Default);

        if (body is null || exportedLocalName is null)
            return pinned;

        var declarators = body
            .Statements.OfType<LocalDeclarationStatementSyntax>()
            .SelectMany(statement => statement.Declaration.Variables)
            .Where(declarator => declarator.Identifier.ValueText == exportedLocalName);

        foreach (var declarator in declarators)
        {
            if (model.GetDeclaredSymbol(declarator) is { } local)
                pinned.Add(local);
        }

        return pinned;
    }

    private static bool IsValidEntryPointReturn(ITypeSymbol returnType)
    {
        if (returnType.SpecialType == SpecialType.System_Void)
            return true;
        var original = returnType.OriginalDefinition.ToDisplayString();
        return original is "System.Threading.Tasks.Task" or "System.Threading.Tasks.ValueTask";
    }

    private bool TryEmitPlainObjectViaIr(
        INamedTypeSymbol type,
        List<TsTopLevel> sink,
        IDictionary<INamedTypeSymbol, IrTypeDeclaration>? irCache,
        IrToTsBridgeContext lowering
    )
    {
        if (!SymbolHelper.HasPlainObject(type))
            return false;

        var ir = (IrClassDeclaration)GetOrExtractIr(type, irCache)!;

        IteratorProtocolDiagnostics.ReportConflictingNext(type, ir, ReportDiagnostic);
        IteratorProtocolDiagnostics.ReportPlainObjectIteration(type, ir, ReportDiagnostic);
        IteratorProtocolDiagnostics.ReportHandWrittenAsyncEnumerator(type, ReportDiagnostic);
        IndexerDiagnostics.Report(type, ir, ReportDiagnostic);
        PlainObjectOverloads.ReportCollisions(type, ir, ReportDiagnostic);
        PlainObjectAccessorDiagnostics.Report(type, ir, ReportDiagnostic);

        if (IrConstructorExtractor.ObjectArgsProblem(type) is { } objectArgsProblem)
            ReportUnsupportedBody(type, objectArgsProblem);

        return IrToTsPlainObjectBridge.Convert(ir, sink, lowering);
    }

    /// <summary>
    /// Routes <c>[JsTuple]</c> records/structs through
    /// <see cref="IrToTsJsTupleBridge"/> — the array-shape sibling of
    /// <c>[PlainObject]</c>. Emits a positional tuple type alias
    /// (<c>export type T = [T0, T1, …]</c>). A <c>[JsTuple, Import]</c> type
    /// never reaches here: <see cref="BuildTypeStatements"/> short-circuits on
    /// <c>[Import]</c> so the reference resolves to the imported library tuple.
    /// </summary>
    private bool TryEmitJsTuple(
        INamedTypeSymbol type,
        List<TsTopLevel> sink,
        IDictionary<INamedTypeSymbol, IrTypeDeclaration>? irCache
    )
    {
        if (!SymbolHelper.HasJsTuple(type))
            return false;

        var ir = (IrClassDeclaration)GetOrExtractIr(type, irCache)!;
        return IrToTsJsTupleBridge.Convert(ir, sink);
    }

    /// <summary>
    /// Routes <c>[Branded]</c> structs through
    /// <see cref="IrToTsBrandedBridge"/>. The IR class extractor already
    /// records <see cref="IrTypeSemantics.IsBranded"/> +
    /// <see cref="IrTypeSemantics.BrandedUnderlyingType"/>, so the bridge has
    /// every piece it needs to emit the brand alias + companion namespace.
    /// </summary>
    private bool TryEmitBrandedViaIr(
        INamedTypeSymbol type,
        List<TsTopLevel> sink,
        IDictionary<INamedTypeSymbol, IrTypeDeclaration>? irCache,
        IrToTsBridgeContext lowering
    )
    {
        if (OverloadClaims.CompanionPlanOf(type) is not { } plan)
            return false;

        var ir = (IrClassDeclaration)GetOrExtractIr(type, irCache)!;

        TsOverloadClaims.Report(plan.Findings, type, ReportDiagnostic);
        TsOverloadClaims.Report(BrandedUnemittedMembers.FindingsOf(type), type, ReportDiagnostic);

        foreach (var dispatcher in plan.Groups.OfType<TsCompanionDispatcher>())
        {
            Context.AmbiguousDispatch.ReportFunctions(
                type,
                dispatcher.MemberName,
                dispatcher.FastPaths.Select(f => FunctionOverloadShape.Of(f.Method)).ToList()
            );
        }

        IrToTsBrandedBridge.Convert(ir, plan, sink, lowering);

        return true;
    }

    /// <summary>
    /// Routes a JSX component record (<see cref="IrTypeSemantics.IsJsxComponent"/>)
    /// through <see cref="IrToTsJsxComponentBridge"/>, emitting a props type alias
    /// + function component instead of a class. Runs before the class/plain-object
    /// branch so a component never emits a class, <c>equals</c>/<c>hashCode</c>/
    /// <c>with</c>, or constructor. Honors <c>[Name]</c> via
    /// <see cref="TypeScriptTransformContext.ResolveTsName(INamedTypeSymbol)"/>,
    /// which also renames the props type (<c>&lt;Name&gt;Props</c>).
    /// </summary>
    private bool TryEmitJsxComponent(
        INamedTypeSymbol type,
        List<TsTopLevel> sink,
        IDictionary<INamedTypeSymbol, IrTypeDeclaration>? irCache,
        IrToTsBridgeContext lowering
    )
    {
        if (type.TypeKind is not (TypeKind.Class or TypeKind.Struct))
            return false;
        if (
            GetOrExtractIr(type, irCache)
            is not IrClassDeclaration { Semantics.IsJsxComponent: true } ir
        )
            return false;

        IrToTsJsxComponentBridge.Convert(
            ir,
            Context.ResolveTsName(type),
            sink,
            WithClassTypeArguments(type, ir, lowering)
        );

        return true;
    }

    /// <summary>
    /// A generic component's lowering binds its type parameters as a class's instance
    /// members do: a local function reading one captures the instance, which is what
    /// reports it.
    /// </summary>
    private IrToTsBridgeContext WithClassTypeArguments(
        INamedTypeSymbol type,
        IrClassDeclaration ir,
        IrToTsBridgeContext lowering
    ) =>
        Context.ReifiedTypeAnalysis.TypeArgumentSlotOf(type) is { } slotName
        && ir.TypeParameters is { Count: > 0 } typeParameters
            ? lowering.WithTypeParameters(
                TsTypeParameterScope.ForClassSlot(
                    slotName,
                    [.. typeParameters.Select(typeParameter => typeParameter.Name)]
                )
            )
            : lowering;

    /// <summary>
    /// Returns the IR for <paramref name="type"/>, reusing the per-group cache when
    /// supplied. Returns <c>null</c> for type kinds the IR pipeline doesn't model
    /// (delegates, type parameters). Callers that already gated on a known kind can
    /// safely cast the result.
    /// </summary>
    private IrTypeDeclaration? GetOrExtractIr(
        INamedTypeSymbol type,
        IDictionary<INamedTypeSymbol, IrTypeDeclaration>? irCache
    )
    {
        if (irCache is not null && irCache.TryGetValue(type, out var cached))
            return cached;

        IrTypeDeclaration? ir = type.TypeKind switch
        {
            TypeKind.Enum => IrEnumExtractor.Extract(type, Context.Extraction),
            TypeKind.Interface => IrInterfaceExtractor.Extract(type, Context.Extraction),
            TypeKind.Class or TypeKind.Struct => IrClassExtractor.Extract(type, Context.Extraction),
            TypeKind.Delegate => IrDelegateExtractor.Extract(type, Context.Extraction),
            _ => null,
        };

        var normalized = ir is null
            ? null
            : IrEmissionNormalizer.Normalize(ir, Context.NestedTypes.ModuleLevelName(type));

        if (normalized is not null && irCache is not null)
            irCache[type] = normalized;

        return normalized;
    }

    internal static bool IsExceptionType(INamedTypeSymbol type)
    {
        var current = type.BaseType;
        while (current is not null)
        {
            if (current.ToDisplayString() == "System.Exception")
                return true;
            current = current.BaseType;
        }

        return false;
    }

    internal static TsAccessibility MapAccessibility(Accessibility accessibility) =>
        accessibility switch
        {
            Accessibility.Private => TsAccessibility.Private,
            Accessibility.Protected or Accessibility.ProtectedOrInternal =>
                TsAccessibility.Protected,
            _ => TsAccessibility.Public,
        };

    /// <summary>
    /// Builds the camelCase-name → declaring-type lookup the import collector
    /// uses to resolve cross-module references to <c>[NoContainer]</c> static
    /// methods. Without it the collector — which keys imports off
    /// <see cref="IrTranspilableTypeRef.TsName"/> — cannot bridge a flattened
    /// call site (<c>column(args)</c>) back to the file the function was
    /// emitted into. Honors <c>[Name]</c> overrides through the same TS
    /// naming policy <see cref="IrToTsModuleBridge"/> uses on the emit side
    /// so both halves agree on the function identifier.
    /// </summary>
    private static (
        IReadOnlyDictionary<string, NoContainerExport> Exports,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> SynthesizedAliasesByFile
    ) BuildNoContainerFunctionExports(
        IReadOnlyList<INamedTypeSymbol> transpilableTypes,
        IReadOnlyDictionary<string, IrTranspilableTypeRef> transpilableTypesDict,
        IReadOnlyDictionary<string, string> typeNamesBySymbol,
        IReadOnlyDictionary<string, IrBclExport> bclExports,
        IReadOnlyDictionary<string, IrExternalImport> externalImports,
        IReadOnlyDictionary<string, IrTypeOrigin> crossAssemblyOrigins,
        Compilation compilation,
        Action<MetanoDiagnostic> reportDiagnostic,
        TypeMappingContext typeMappingContext,
        TsModuleFunctionClaims moduleFunctionClaims
    )
    {
        var reservedNames = BuildReservedImportNames(
            transpilableTypes,
            transpilableTypesDict,
            typeNamesBySymbol,
            bclExports,
            externalImports
        );

        var exports = new Dictionary<string, NoContainerExport>(StringComparer.Ordinal);
        var claimedFactoryNames = new Dictionary<string, IMethodSymbol>(StringComparer.Ordinal);
        var synthesizedAliasesByFile = new Dictionary<string, Dictionary<string, string>>(
            StringComparer.Ordinal
        );

        foreach (var type in transpilableTypes)
        {
            if (!SymbolHelper.IsContainerless(type))
                continue;

            if (
                TypeScriptTransformContext.TranspilableTypeOf(
                    transpilableTypesDict,
                    typeNamesBySymbol,
                    type
                )
                is not { } typeRef
            )
                continue;

            var barrelClaims = moduleFunctionClaims.ClaimedNamesOf(type);

            foreach (var member in type.GetMembers().OfType<IMethodSymbol>())
            {
                if (!SymbolHelper.IsExportedModuleFunction(member, TargetLanguage.TypeScript))
                    continue;

                var fnName = IrToTsNamingPolicy.ToFunctionName(member);

                if (
                    TryResolveImportNameCollision(
                        member,
                        fnName,
                        reservedNames,
                        compilation,
                        synthesizedAliasesByFile,
                        reportDiagnostic
                    )
                )
                    continue;

                // A dispatched group's members share the dispatcher name, so
                // the registry exports it once with every claimed fast path
                // (spec 013 FR-032). Each claimed name goes through the same
                // cross-type clash report as a single function's, so a
                // same-name member of another type still reports MS0020; a
                // name the type itself already claimed (the second overload
                // of the group) just adds nothing. The barrel claim pass
                // already decided which names each member claimed.
                if (barrelClaims.TryGetValue(member, out var claim))
                {
                    var claimedNames =
                        claim.FastPath == claim.Dispatcher
                            ? [claim.Dispatcher]
                            : new[] { claim.Dispatcher, claim.FastPath };

                    // The second overload of a group re-enters with the names
                    // the first one claimed — same owner, so no clash. A name
                    // another type claimed reports MS0020 and skips the
                    // export, exactly as a single-function clash does.
                    var clash = claimedNames.FirstOrDefault(name =>
                        claimedFactoryNames.TryGetValue(name, out var prior)
                        && !SymbolEqualityComparer.Default.Equals(
                            prior.ContainingType,
                            member.ContainingType
                        )
                    );

                    if (clash is not null)
                    {
                        TryReportFactoryCollision(
                            member,
                            clash,
                            claimedFactoryNames,
                            reportDiagnostic
                        );
                        continue;
                    }

                    foreach (var claimedName in claimedNames)
                    {
                        if (claimedFactoryNames.ContainsKey(claimedName))
                            continue;

                        exports.Add(claimedName, new NoContainerExport(typeRef));
                        claimedFactoryNames.Add(claimedName, member);
                    }

                    continue;
                }

                if (
                    TryReportFactoryCollision(member, fnName, claimedFactoryNames, reportDiagnostic)
                )
                    continue;

                exports.Add(fnName, new NoContainerExport(typeRef));
                claimedFactoryNames.Add(fnName, member);
            }
        }

        // Cross-assembly [NoContainer] static classes shipped from a
        // referenced [TranspileAssembly] + [EmitPackage] library. The
        // consumer's flatten lowers their static-method calls to bare
        // identifiers (`UI.Foo(x)` → `foo(x)`), but the type itself is
        // not in `transpilableTypesDict` (own-assembly only). Without
        // this scan, the consumer file emits the call but never imports
        // the function — `tsc` errors. The per-assembly filter mirrors
        // `CSharpSourceFrontend.EnumerateTranspilableReferencedAssemblies`.
        // (#178)
        var emitTargetValue = (int)TargetLanguage.TypeScript.ToEmitTarget();
        foreach (var reference in compilation.References)
        {
            if (compilation.GetAssemblyOrModuleSymbol(reference) is not IAssemblySymbol asm)
                continue;
            if (SymbolEqualityComparer.Default.Equals(asm, compilation.Assembly))
                continue;

            var hasTranspileAssembly = asm.GetAttributes()
                .Any(a =>
                    a.AttributeClass?.Name is "TranspileAssemblyAttribute" or "TranspileAssembly"
                );
            if (!hasTranspileAssembly)
                continue;

            var packageInfo = SymbolHelper.GetEmitPackageInfo(asm, emitTargetValue);
            if (packageInfo is null)
                continue;

            CollectTopLevelNoContainerExports(
                asm.GlobalNamespace,
                packageInfo,
                crossAssemblyOrigins,
                exports,
                typeMappingContext
            );
        }

        return (
            exports,
            synthesizedAliasesByFile.ToDictionary(
                kv => kv.Key,
                kv => (IReadOnlyDictionary<string, string>)kv.Value,
                StringComparer.Ordinal
            )
        );
    }

    private static void CollectTopLevelNoContainerExports(
        INamespaceSymbol namespaceSymbol,
        SymbolHelper.EmitPackageInfo packageInfo,
        IReadOnlyDictionary<string, IrTypeOrigin> crossAssemblyOrigins,
        Dictionary<string, NoContainerExport> exports,
        TypeMappingContext typeMappingContext
    )
    {
        foreach (var type in namespaceSymbol.GetTypeMembers())
            VisitCrossAssemblyType(
                type,
                packageInfo,
                crossAssemblyOrigins,
                exports,
                typeMappingContext
            );

        foreach (var nestedNs in namespaceSymbol.GetNamespaceMembers())
            CollectTopLevelNoContainerExports(
                nestedNs,
                packageInfo,
                crossAssemblyOrigins,
                exports,
                typeMappingContext
            );
    }

    private static void VisitCrossAssemblyType(
        INamedTypeSymbol type,
        SymbolHelper.EmitPackageInfo packageInfo,
        IReadOnlyDictionary<string, IrTypeOrigin> crossAssemblyOrigins,
        Dictionary<string, NoContainerExport> exports,
        TypeMappingContext typeMappingContext
    )
    {
        if (
            type.DeclaredAccessibility == Accessibility.Public
            && SymbolHelper.IsContainerless(type)
        )
        {
            var originKey = type.GetCrossAssemblyOriginKey();

            if (crossAssemblyOrigins.TryGetValue(originKey, out var typeOrigin))
            {
                // Stage the version hint so the import collector's
                // ConfirmCrossPackageDependency can promote this package into
                // #dependencies when it emits the function import (resolving the
                // owning type as a *type* never happens for a flattened
                // [NoContainer] facade, so the type-ref resolver path that
                // normally stages the hint is bypassed here). Mirror that
                // resolver's fallback: prefer the explicit
                // [EmitPackage(Version=...)], else the source assembly's MSBuild
                // identity version.
                if (typeOrigin.VersionHint is { Length: > 0 } versionHint)
                    typeMappingContext.CrossPackageVersionHints[packageInfo.Name] = versionHint;
                else if (type.ContainingAssembly is { } sourceAsm)
                    typeMappingContext.CrossPackageVersionHints[packageInfo.Name] =
                        RoslynTypeQueries.FormatAssemblyVersion(sourceAsm);

                // Full-namespace layout (D1, ADR-0025) minus the producer's declared
                // exports subpath root (spec 008).
                var subPath = PathNaming.ComputeExportedSubPath(
                    packageInfo.SubpathRoot,
                    typeOrigin.Namespace ?? ""
                );

                var origin = new TsTypeOrigin(packageInfo.Name, subPath);
                var stub = new IrTranspilableTypeRef(
                    Key: originKey,
                    TsName: SymbolHelper.GetNameOverride(type, TargetLanguage.TypeScript)
                        ?? type.Name,
                    Namespace: typeOrigin.Namespace ?? "",
                    FileName: SymbolHelper.ToKebabCase(
                        SymbolHelper.GetNameOverride(type, TargetLanguage.TypeScript) ?? type.Name
                    ),
                    IsStringEnum: false
                );

                foreach (var member in type.GetMembers().OfType<IMethodSymbol>())
                {
                    if (!SymbolHelper.IsExportedModuleFunction(member, TargetLanguage.TypeScript))
                        continue;

                    var fnName = IrToTsNamingPolicy.ToFunctionName(member);
                    // First-wins: own-assembly entries already registered take priority.
                    if (exports.ContainsKey(fnName))
                        continue;
                    exports.Add(fnName, new NoContainerExport(stub, origin));
                }
            }
        }

        foreach (var nested in type.GetTypeMembers())
            VisitCrossAssemblyType(
                nested,
                packageInfo,
                crossAssemblyOrigins,
                exports,
                typeMappingContext
            );
    }

    /// <summary>
    /// Collects every TS identifier the import collector would already
    /// reserve in the consuming files: emitted transpilable types, BCL
    /// exports (decimal → Decimal), and <c>[Import]</c> externals. A
    /// <c>[NoContainer]</c> factory whose emitted name collides with any of
    /// these would shadow the existing import at the TS surface, breaking
    /// the consumer file in subtle ways the user would only catch at
    /// <c>tsc</c> time. <c>[NoContainer]</c> owners and <c>[Ignore]</c>
    /// types are skipped because they emit no class and contribute no
    /// surface name.
    /// </summary>
    private static IReadOnlyDictionary<string, ReservedImportName> BuildReservedImportNames(
        IReadOnlyList<INamedTypeSymbol> transpilableTypes,
        IReadOnlyDictionary<string, IrTranspilableTypeRef> transpilableTypesDict,
        IReadOnlyDictionary<string, string> typeNamesBySymbol,
        IReadOnlyDictionary<string, IrBclExport> bclExports,
        IReadOnlyDictionary<string, IrExternalImport> externalImports
    )
    {
        var reserved = new Dictionary<string, ReservedImportName>(StringComparer.Ordinal);

        foreach (var type in transpilableTypes)
        {
            if (SymbolHelper.IsContainerless(type))
                continue;
            if (SymbolHelper.HasIgnore(type, TargetLanguage.TypeScript))
                continue;

            if (
                TypeScriptTransformContext.TranspilableTypeOf(
                    transpilableTypesDict,
                    typeNamesBySymbol,
                    type
                )
                is not { } typeRef
            )
                continue;

            reserved[typeRef.TsName] = new ReservedImportName(
                ReservedImportKind.TranspilableType,
                type.ToDisplayString(),
                typeRef
            );
        }

        foreach (var entry in bclExports.Values)
        {
            if (entry.ExportedName.Length == 0)
                continue;
            reserved.TryAdd(
                entry.ExportedName,
                new ReservedImportName(
                    ReservedImportKind.BclExport,
                    $"{entry.ExportedName} (from {entry.FromPackage})"
                )
            );
        }

        foreach (var entry in externalImports.Values)
        {
            if (entry.Name.Length == 0)
                continue;
            reserved.TryAdd(
                entry.Name,
                new ReservedImportName(
                    ReservedImportKind.ExternalImport,
                    $"{entry.Name} (from {entry.From})"
                )
            );
        }

        foreach (var helper in WellKnownRuntimeHelpers)
            reserved.TryAdd(
                helper,
                new ReservedImportName(
                    ReservedImportKind.RuntimeHelper,
                    $"{helper} (metano-runtime)"
                )
            );

        return reserved;
    }

    /// <summary>
    /// Names the TS target injects from <c>metano-runtime</c> through the
    /// import collector. A factory name shadowing one of these would
    /// produce a duplicate-binding TS error or — worse — silently
    /// re-route runtime helper references to a user-defined function.
    /// </summary>
    private static readonly IReadOnlySet<string> WellKnownRuntimeHelpers = new HashSet<string>(
        StringComparer.Ordinal
    )
    {
        "Grouping",
        IrRuntimeRequirementToTsImport.ImportedNameOf("HashCode"),
        "HashSet",
        "UUID",
        "bindReceiver",
        IrRuntimeRequirementToTsImport.ImportedNameOf("RecordCopy"),
        RuntimeHelperExports.DelegateAdd,
        RuntimeHelperExports.DelegateBind,
        RuntimeHelperExports.DelegateEquals,
        RuntimeHelperExports.DelegateRemove,
    };

    private enum ReservedImportKind
    {
        TranspilableType,
        BclExport,
        ExternalImport,
        RuntimeHelper,
    }

    private readonly record struct ReservedImportName(
        ReservedImportKind Kind,
        string Description,
        IrTranspilableTypeRef? OwnerRef = null
    );

    /// <summary>
    /// Returns <c>true</c> when a diagnostic was reported for
    /// <paramref name="factory"/> shadowing an import name the consumer
    /// file already binds, signaling the caller to skip the export.
    /// </summary>
    /// <summary>
    /// Detects a clash between an <c>[NoContainer]</c> factory name and a
    /// reserved import slot. Layered resolution:
    /// <list type="number">
    ///   <item>If the factory's source file already aliases the colliding
    ///   canonical via <c>using X = Y;</c>, the user's choice wins —
    ///   silent pass-through, factory survives.</item>
    ///   <item>If the colliding slot is a transpilable type and we know
    ///   its emit metadata, synthesize a path-derived alias
    ///   (<c>Column</c> from <c>#/mvu/widgets</c> → <c>ColumnFromWidgets</c>),
    ///   register it for the factory's source file, and emit MS0022
    ///   (Info) so the user can pin it.</item>
    ///   <item>Otherwise (BCL export, external <c>[Import]</c>, runtime
    ///   helper, or a transpilable target without enough metadata),
    ///   fall back to the original MS0020 error — there is no obvious
    ///   alias to derive.</item>
    /// </list>
    /// Returns <c>true</c> when the caller should skip exporting the
    /// factory (Layer 3 only); cases 1 and 2 keep the export valid.
    /// </summary>
    private static bool TryResolveImportNameCollision(
        IMethodSymbol factory,
        string factoryName,
        IReadOnlyDictionary<string, ReservedImportName> reservedNames,
        Compilation compilation,
        Dictionary<string, Dictionary<string, string>> synthesizedAliasesByFile,
        Action<MetanoDiagnostic> reportDiagnostic
    )
    {
        if (!reservedNames.TryGetValue(factoryName, out var reserved))
            return false;

        var factoryTree = factory.DeclaringSyntaxReferences.FirstOrDefault()?.SyntaxTree;
        var factoryFilePath = factoryTree?.FilePath ?? string.Empty;

        if (
            UsingAliasResolver
                .ResolveForTree(factoryTree, compilation, fileTypes: [factory.ContainingType])
                .Any(alias => alias.Target.Name == factoryName)
        )
            return false;

        if (reserved.OwnerRef is { } ownerRef)
        {
            var alias = SuggestAliasFromOwnerRef(factoryName, ownerRef);
            if (!synthesizedAliasesByFile.TryGetValue(factoryFilePath, out var fileAliases))
            {
                fileAliases = new Dictionary<string, string>(StringComparer.Ordinal);
                synthesizedAliasesByFile[factoryFilePath] = fileAliases;
            }
            fileAliases[factoryName] = alias;

            var owner = factory.ContainingType!.Name;
            reportDiagnostic(
                new MetanoDiagnostic(
                    MetanoDiagnosticSeverity.Info,
                    DiagnosticCodes.AliasedImportConflict,
                    $"[NoContainer] static method '{owner}.{factory.Name}' resolves to TS factory "
                        + $"name '{factoryName}', which collides with transpilable type "
                        + $"'{reserved.Description}'. Imported as '{alias}' inside this file. "
                        + $"Pin the alias deterministically with a 'using {alias} = …;' "
                        + "directive to silence this notice.",
                    factory.Locations.FirstOrDefault()
                )
            );
            return false;
        }

        var ownerName = factory.ContainingType!.Name;
        reportDiagnostic(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Error,
                DiagnosticCodes.NoContainerFactoryNameClash,
                $"[NoContainer] static method '{ownerName}.{factory.Name}' resolves to TS factory "
                    + $"name '{factoryName}', which collides with {DescribeReservedKind(reserved.Kind)} "
                    + $"'{reserved.Description}'. Drop the [Name] override or pick a name that "
                    + "does not match an emitted type or imported symbol.",
                factory.Locations.FirstOrDefault()
            )
        );
        return true;
    }

    private static string SuggestAliasFromOwnerRef(string canonical, IrTranspilableTypeRef ownerRef)
    {
        var lastSegment =
            ownerRef.Namespace.LastIndexOf('.') is var dot && dot >= 0
                ? ownerRef.Namespace[(dot + 1)..]
                : ownerRef.Namespace;
        if (string.IsNullOrEmpty(lastSegment))
            return canonical + "Imported";
        return canonical + "From" + Capitalize(lastSegment);
    }

    private static string Capitalize(string value) =>
        value.Length switch
        {
            0 => value,
            1 => value.ToUpperInvariant(),
            _ => char.ToUpperInvariant(value[0]) + value[1..],
        };

    /// <summary>
    /// Anchored on the second occurrence — same convention as MS0008
    /// (<c>EmitInFileConflict</c>). Returns <c>true</c> when a diagnostic
    /// was reported, signaling the caller to skip the export.
    /// </summary>
    private static bool TryReportFactoryCollision(
        IMethodSymbol factory,
        string factoryName,
        IReadOnlyDictionary<string, IMethodSymbol> claimedFactoryNames,
        Action<MetanoDiagnostic> reportDiagnostic
    )
    {
        if (!claimedFactoryNames.TryGetValue(factoryName, out var priorFactory))
            return false;
        var priorOwner = priorFactory.ContainingType!.Name;
        var newOwner = factory.ContainingType!.Name;
        reportDiagnostic(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Error,
                DiagnosticCodes.NoContainerFactoryNameClash,
                $"[NoContainer] static method '{newOwner}.{factory.Name}' resolves to TS factory "
                    + $"name '{factoryName}', which is already exported by "
                    + $"'{priorOwner}.{priorFactory.Name}'. Rename one via [Name(\"...\")].",
                factory.Locations.FirstOrDefault()
            )
        );
        return true;
    }

    private static string DescribeReservedKind(ReservedImportKind kind) =>
        kind switch
        {
            ReservedImportKind.TranspilableType => "transpilable type",
            ReservedImportKind.BclExport => "BCL export",
            ReservedImportKind.ExternalImport => "[Import] external",
            ReservedImportKind.RuntimeHelper => "metano-runtime helper",
            _ => "imported symbol",
        };
}
