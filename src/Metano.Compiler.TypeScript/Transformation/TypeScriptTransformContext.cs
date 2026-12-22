using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Metano.Annotations;
using Metano.Compiler;
using Metano.Compiler.Diagnostics;
using Metano.Compiler.Extraction;
using Metano.Compiler.IR;
using Metano.Compiler.Mappings;
using Metano.Compiler.TypeScript.AST;
using Metano.Compiler.TypeScript.Bridge;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.TypeScript.Transformation;

/// <summary>
/// Immutable shared state passed to every TypeScript-target transformer / builder during a
/// single transpilation run. Built once after the discovery + bootstrap phase of
/// <see cref="TypeTransformer.TransformAll"/> and read-only thereafter.
///
/// Holds:
/// <list type="bullet">
///   <item>The Roslyn <see cref="Compilation"/> + current assembly + assembly-wide transpile flag</item>
///   <item>The discovered transpilable type map (by both C# and TS name)</item>
///   <item>External import / BCL export / guard-name lookup tables</item>
///   <item>The <see cref="Transformation.PathNaming"/> helper carrying the project's root namespace</item>
///   <item>The <see cref="Transformation.DeclarativeMappingRegistry"/> with all <c>[MapMethod]</c>/<c>[MapProperty]</c> entries collected from referenced assemblies</item>
///   <item>A diagnostic reporter callback that drains into <c>TypeTransformer.Diagnostics</c></item>
/// </list>
///
/// Helpers and builders extracted from <see cref="TypeTransformer"/> take a single
/// <see cref="TypeScriptTransformContext"/> instead of growing parameter lists or
/// reaching into the transformer's private fields.
/// </summary>
public sealed class TypeScriptTransformContext(
    Compilation compilation,
    IAssemblySymbol? currentAssembly,
    bool assemblyWideTranspile,
    IReadOnlyDictionary<string, IrTranspilableTypeRef> transpilableTypes,
    IReadOnlyDictionary<string, IrExternalImport> externalImportMap,
    IReadOnlyDictionary<string, IrBclExport> bclExportMap,
    IReadOnlyDictionary<string, string> typeNamesBySymbol,
    IReadOnlySet<string> guardableTypeKeys,
    PathNaming pathNaming,
    DeclarativeMappingRegistry declarativeMappings,
    Action<MetanoDiagnostic> reportDiagnostic
)
{
    /// <summary>The suffix of a strict base's guard module file (<c>shape.guard.ts</c>).</summary>
    public const string GuardModuleSuffix = ".guard";

    private IReadOnlyDictionary<string, IrTranspilableTypeRef>? _extensionHelperFunctions;
    private IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? _importAliasOverrides;
    private BclExportTypeOverrides? _bclOverrides;
    private BclExceptionClasses? _exceptionClasses;
    private IrTypeOriginResolver? _originResolver;

    public Compilation Compilation { get; } = compilation;
    public IAssemblySymbol? CurrentAssembly { get; } = currentAssembly;
    public bool AssemblyWideTranspile { get; } = assemblyWideTranspile;

    /// <summary>The single decision point for the text of every module specifier.</summary>
    public required ModuleSpecifierRenderer ModuleSpecifiers { get; init; }

    /// <summary>
    /// How a C# <c>using</c> is emitted (FR-111): <see cref="UsingLowering.Native"/> keeps
    /// each <c>IDisposable</c> resource as a TypeScript <c>using</c> declaration
    /// (<see cref="IrExtractionContext.EmitsUsingDeclarations"/>);
    /// <see cref="UsingLowering.TryFinally"/> keeps the 3.3.0 <c>try</c>/<c>finally</c>.
    /// </summary>
    public UsingLowering UsingLowering { get; init; }

    /// <summary>
    /// The runtime classes of the BCL exceptions, read from the
    /// <c>[ExportFromBcl]</c> entries in scope (spec 011 FR-014): the one
    /// resolver behind the type position, <c>extends</c>, construction, the
    /// type tests and the extraction port
    /// <see cref="IrExtractionContext.HasExceptionRuntimeClass"/>.
    /// </summary>
    public BclExceptionClasses ExceptionClasses =>
        _exceptionClasses ??= new BclExceptionClasses(TypeMapping!.BclExportMap);

    /// <summary>
    /// Frontend-built projection of every current-assembly top-level
    /// transpilable type, indexed under both its C# source name and its
    /// TS alias. Resolves a bare identifier (walked out of the generated
    /// target AST) to <see cref="IrTranspilableTypeRef"/> emit metadata
    /// — origin key, namespace, on-disk file name, string-enum flag —
    /// without going back to the Roslyn symbol table. Consulted by the
    /// import collector (to decide whether to emit a local import) and
    /// the guard builder (to decide whether a field type has its own
    /// guard to recurse into).
    /// </summary>
    public IReadOnlyDictionary<string, IrTranspilableTypeRef> TranspilableTypes { get; } =
        transpilableTypes;

    /// <summary>
    /// The runtime type descriptors this transform emits (spec 011 FR-027, D29),
    /// computed once before the group transforms by
    /// <see cref="Analysis.RuntimeTypeReachability"/>.
    /// </summary>
    internal Analysis.RuntimeTypeReachabilityResult RuntimeTypes { get; init; } =
        Analysis.RuntimeTypeReachabilityResult.Empty;

    public Compiler.Analysis.ReifiedTypeAnalysisResult ReifiedTypeAnalysis { get; init; } =
        Compiler.Analysis.ReifiedTypeParameterAnalysis.Disabled;

    /// <summary>JSON contracts planned once, before reachability and group emission.</summary>
    internal IReadOnlyDictionary<INamedTypeSymbol, Json.JsonContextPlan?> JsonPlans { get; init; } =
        new Dictionary<INamedTypeSymbol, Json.JsonContextPlan?>(SymbolEqualityComparer.Default);

    /// <summary>
    /// Emitted-TypeScript <c>MS0002</c> backstop tracking unemitted types and
    /// deduplicating against frontend diagnostics and per-file emissions.
    /// </summary>
    internal UnemittedTypeBackstop? UnemittedBackstop { get; init; }

    /// <summary>
    /// The keys of the top-level <c>[StrictUnionGuard]</c> bases whose guards
    /// live in their own <c>&lt;base-file&gt;.guard</c> module (spec 011
    /// FR-029), so a guard reference to one imports it from there.
    /// </summary>
    public IReadOnlySet<string> GuardModuleTypeKeys { get; init; } =
        new HashSet<string>(StringComparer.Ordinal);

    /// <summary>
    /// Maps the camelCase emitted name of every transpilable extension
    /// helper (classic <c>(this T)</c> method, C# 14 <c>extension(T) { … }</c>
    /// member) to the <see cref="IrTranspilableTypeRef"/> of the static
    /// class that hosts it. The import collector queries this when a call
    /// site references a helper unqualified — the lowering pass drops the
    /// static-class prefix, so the resulting <c>squared(n)</c> needs to
    /// resolve back to its owning file (<c>./int-ext</c>) at import time.
    /// Built lazily on first access from <see cref="Compilation"/> against
    /// <see cref="TranspilableTypes"/> so the registry stays in sync with
    /// the project's emitted-file layout.
    /// </summary>
    public IReadOnlyDictionary<string, IrTranspilableTypeRef> ExtensionHelperFunctions =>
        _extensionHelperFunctions ??= BuildExtensionHelperFunctions();

    /// <summary>
    /// Which nested types this transform declares at module level (spec 011 FR-040).
    /// </summary>
    internal NestedTypeHoisting NestedTypes =>
        field ??= new NestedTypeHoisting(AssemblyWideTranspile, CurrentAssembly);

    /// <summary>
    /// The TypeScript shape of every C# 15 <c>closed</c> family the transform meets
    /// (spec 010 FR-C5), decided once per family root.
    /// </summary>
    internal Bridge.ClosedFamilyLowering ClosedFamilies =>
        field ??= new Bridge.ClosedFamilyLowering(ResolveOwnTsName);

    private IReadOnlyDictionary<string, IrTranspilableTypeRef> BuildExtensionHelperFunctions()
    {
        var map = new Dictionary<string, IrTranspilableTypeRef>(StringComparer.Ordinal);
        var firstClaim = new Dictionary<string, ISymbol>(StringComparer.Ordinal);
        if (CurrentAssembly is null)
            return map;

        foreach (var type in EnumerateTopLevelStaticTypes(CurrentAssembly.GlobalNamespace))
        {
            if (TranspilableTypeOf(TranspilableTypes, TypeNamesBySymbol, type) is not { } ownerRef)
                continue;

            foreach (var member in type.GetMembers())
                RegisterStaticClassMember(
                    member,
                    type,
                    ownerRef,
                    map,
                    firstClaim,
                    ModuleFunctionClaims,
                    ReportDiagnostic
                );
        }

        return map;
    }

    private static void RegisterStaticClassMember(
        ISymbol member,
        INamedTypeSymbol ownerType,
        IrTranspilableTypeRef ownerRef,
        Dictionary<string, IrTranspilableTypeRef> map,
        Dictionary<string, ISymbol> firstClaim,
        TsModuleFunctionClaims moduleFunctionClaims,
        Action<MetanoDiagnostic> reportDiagnostic
    )
    {
        switch (member)
        {
            case IMethodSymbol method
                when method.IsExtensionMethod
                    && method.IsExportedModuleFunction(TargetLanguage.TypeScript):
                Register(
                    IrToTsNamingPolicy.ToFunctionName(method),
                    method,
                    ownerRef,
                    map,
                    firstClaim,
                    reportDiagnostic
                );

                // A dispatched extension group also exports one claimed fast
                // path per overload (spec 013 FR-032); a call site lowers to
                // the bare fast-path name, so the import collector must
                // resolve it to the declaring file like the dispatcher. The
                // barrel claim pass already decided which names it claimed.
                if (
                    moduleFunctionClaims
                        .ClaimedNamesOf(ownerType)
                        .TryGetValue(method, out var claim)
                )
                {
                    Register(claim.FastPath, method, ownerRef, map, firstClaim, reportDiagnostic);
                }

                break;

            // Classic extension property: Roslyn surfaces it as an
            // `IPropertySymbol` on a static class with the receiver in
            // `Parameters[0]`. The call-site rewrite lowers reads to
            // `prop$get(receiver)` so the registry must resolve those
            // helpers for cross-file imports.
            case IPropertySymbol prop
                when prop.DeclaredAccessibility == Accessibility.Public
                    && !prop.IsIndexer
                    && prop.Parameters.Length > 0:
                Register(
                    ResolvePropertyHelperName(prop),
                    prop,
                    ownerRef,
                    map,
                    firstClaim,
                    reportDiagnostic
                );
                break;

            case INamedTypeSymbol { IsExtension: true } nested:
                foreach (var nestedMember in nested.GetMembers())
                    RegisterExtensionBlockMember(
                        nestedMember,
                        ownerRef,
                        map,
                        firstClaim,
                        reportDiagnostic
                    );
                break;
        }
    }

    private static void RegisterExtensionBlockMember(
        ISymbol member,
        IrTranspilableTypeRef ownerRef,
        Dictionary<string, IrTranspilableTypeRef> map,
        Dictionary<string, ISymbol> firstClaim,
        Action<MetanoDiagnostic> reportDiagnostic
    )
    {
        // Only what other files can import.
        if (!member.IsExportedExtensionBlockMember(TargetLanguage.TypeScript))
            return;

        switch (member)
        {
            case IMethodSymbol { MethodKind: MethodKind.Ordinary } method:
                Register(
                    IrToTsNamingPolicy.ToFunctionName(method),
                    method,
                    ownerRef,
                    map,
                    firstClaim,
                    reportDiagnostic
                );
                break;

            // An extension operator's module function (#761, decision W9-8):
            // registered like the block's methods, so two classes exporting
            // one name report MS0021 at the declaration.
            case IMethodSymbol { MethodKind: MethodKind.UserDefinedOperator } op
                when ExtensionOperatorFunctionNameOf(op) is { } operatorName:
                Register(operatorName, op, ownerRef, map, firstClaim, reportDiagnostic);
                break;

            // An extension property, or an extension indexer
            // (`extension(R r) { public T this[int i] { … } }`), whose reads
            // lower to `count$get(self)` / `item$get(self, index)` and writes
            // to `count$set(self, value)` / `item$set(self, index, value)`. An
            // indexer's helper base name is its metadata name
            // (`IrExtensionConventions.AccessorBaseName`: the `[IndexerName]`
            // override when present, default `Item`), so the registry keys
            // agree with the helper names emitted by `IrModuleFunctionExtractor`.
            case IPropertySymbol prop:
                Register(
                    ResolvePropertyHelperName(prop),
                    prop,
                    ownerRef,
                    map,
                    firstClaim,
                    reportDiagnostic
                );

                if (prop.SetMethod is not null)
                {
                    Register(
                        ResolvePropertySetterHelperName(prop),
                        prop,
                        ownerRef,
                        map,
                        firstClaim,
                        reportDiagnostic
                    );
                }

                break;
        }
    }

    /// <summary>
    /// The names of the public extension accessors <paramref name="staticType"/>
    /// exports for other files to import: the getter helpers of its classic
    /// extension properties and the helpers of its C# 14 extension blocks' methods,
    /// operators, properties and indexers.
    /// </summary>
    internal static IEnumerable<string> ExportedExtensionAccessorNames(INamedTypeSymbol staticType)
    {
        foreach (var member in staticType.GetMembers())
        {
            switch (member)
            {
                case IPropertySymbol
                {
                    DeclaredAccessibility: Accessibility.Public,
                    IsIndexer: false,
                    Parameters.Length: > 0,
                } property:
                    yield return ResolvePropertyHelperName(property);

                    break;

                case INamedTypeSymbol { IsExtension: true } block:
                    foreach (var name in ExtensionBlockHelperNames(block))
                        yield return name;

                    break;
            }
        }
    }

    private static IEnumerable<string> ExtensionBlockHelperNames(INamedTypeSymbol block)
    {
        foreach (var member in block.GetMembers())
        {
            if (!member.IsExportedExtensionBlockMember(TargetLanguage.TypeScript))
                continue;

            switch (member)
            {
                case IMethodSymbol { MethodKind: MethodKind.Ordinary } method:
                    yield return IrToTsNamingPolicy.ToFunctionName(method);

                    break;

                case IMethodSymbol { MethodKind: MethodKind.UserDefinedOperator } op
                    when ExtensionOperatorFunctionNameOf(op) is { } operatorName:
                    yield return operatorName;

                    break;

                case IPropertySymbol property:
                    yield return ResolvePropertyHelperName(property);

                    if (property.SetMethod is not null)
                        yield return ResolvePropertySetterHelperName(property);

                    break;
            }
        }
    }

    /// <summary>The class a registered member belongs to, named for a diagnostic.</summary>
    private static string OwnerNameOf(ISymbol member) =>
        member.DeclaringClass()?.Name ?? "<global>";

    /// <summary>
    /// The module function name of an extension operator the TypeScript
    /// target lowers; <c>null</c> for one it reports as unsupported.
    /// </summary>
    private static string? ExtensionOperatorFunctionNameOf(IMethodSymbol op) =>
        ExtensionOperators.ContainerOf(op) is { } container
        && ExtensionOperators.UnsupportedReasonOf(op, container, TargetLanguage.TypeScript) is null
            ? Bridge.TsOperatorNaming.ExtensionOperatorFunctionName(op)
            : null;

    private static string ResolvePropertyHelperName(IPropertySymbol property) =>
        AccessorHelperBaseName(property) + IrExtensionConventions.PropertyGetterSuffix;

    private static string ResolvePropertySetterHelperName(IPropertySymbol property) =>
        AccessorHelperBaseName(property) + IrExtensionConventions.PropertySetterSuffix;

    /// <summary>
    /// The emitted base name of an extension property's or indexer's helpers:
    /// its <c>[Name]</c> when that renames the whole helper, else the camelCased
    /// <see cref="IrExtensionConventions.AccessorBaseName"/> (which carries the
    /// suffix a <c>[Name]</c> pins on an indexer sharing its name with another).
    /// </summary>
    private static string AccessorHelperBaseName(IPropertySymbol property) =>
        IrExtensionConventions.WholeHelperNameOverride(property, TargetLanguage.TypeScript)
        ?? TypeScriptNaming.ToCamelCase(
            IrExtensionConventions.AccessorBaseName(property, TargetLanguage.TypeScript)
        );

    /// <summary>
    /// Records <paramref name="ownerRef"/> as the import target for
    /// <paramref name="helperName"/>, or raises <c>MS0021</c> when a
    /// different static class already claimed the same emitted name.
    /// First-write wins so the previously-registered import keeps
    /// flowing; the user resolves the clash by adding <c>[Name]</c> on
    /// either side.
    /// </summary>
    private static void Register(
        string helperName,
        ISymbol member,
        IrTranspilableTypeRef ownerRef,
        Dictionary<string, IrTranspilableTypeRef> map,
        Dictionary<string, ISymbol> firstClaim,
        Action<MetanoDiagnostic> reportDiagnostic
    )
    {
        if (firstClaim.TryGetValue(helperName, out var prior))
        {
            if (SymbolEqualityComparer.Default.Equals(prior.ContainingType, member.ContainingType))
                return;
            // Roslyn surfaces C# 14 `extension(R r) { … }` members twice: once
            // inside a synthetic empty-name nested type and once lifted onto
            // the static class. Same source — collapse to one registration.
            if (AreSameLogicalExtensionMember(prior, member))
                return;
            var priorOwner = OwnerNameOf(prior);
            var newOwner = OwnerNameOf(member);
            reportDiagnostic(
                new MetanoDiagnostic(
                    MetanoDiagnosticSeverity.Error,
                    DiagnosticCodes.ExtensionHelperNameClash,
                    $"Extension helper '{newOwner}.{member.Name}' resolves to TS export "
                        + $"name '{helperName}', which is already exported by "
                        + $"'{priorOwner}.{prior.Name}'. Add a [Name(\"...\")] override on "
                        + "one of them so the import collector can pick the right module.",
                    member.Locations.FirstOrDefault()
                )
            );
            return;
        }

        map[helperName] = ownerRef;
        firstClaim[helperName] = member;
    }

    private static bool AreSameLogicalExtensionMember(ISymbol a, ISymbol b)
    {
        if (!string.Equals(a.Name, b.Name, StringComparison.Ordinal))
            return false;
        var aOwner = a.ContainingType;
        var bOwner = b.ContainingType;
        if (aOwner is null || bOwner is null)
            return false;
        var aLogical = string.IsNullOrEmpty(aOwner.Name) ? aOwner.ContainingType : aOwner;
        var bLogical = string.IsNullOrEmpty(bOwner.Name) ? bOwner.ContainingType : bOwner;
        return SymbolEqualityComparer.Default.Equals(aLogical, bLogical);
    }

    internal static IEnumerable<INamedTypeSymbol> EnumerateTopLevelStaticTypes(
        INamespaceSymbol root
    )
    {
        foreach (var member in root.GetMembers())
        {
            switch (member)
            {
                case INamespaceSymbol ns:
                    foreach (var nested in EnumerateTopLevelStaticTypes(ns))
                        yield return nested;
                    break;

                case INamedTypeSymbol { IsStatic: true } type:
                    yield return type;
                    break;
            }
        }
    }

    public IReadOnlyDictionary<string, IrExternalImport> ExternalImportMap { get; } =
        externalImportMap;

    /// <summary>
    /// Where each name a class's constructor scope binds is declared (its
    /// parameter, else the constructor), keyed by the emitted class name: the
    /// import collector reports an unaliasable shadowed read there (W10-1b).
    /// Concurrent: classes are emitted in parallel.
    /// </summary>
    public ConcurrentDictionary<
        (string ClassName, string Name),
        Location
    > ConstructorScopeBindings { get; } = new();

    public IReadOnlyDictionary<string, IrBclExport> BclExportMap { get; } = bclExportMap;
    public IReadOnlyDictionary<string, string> TypeNamesBySymbol { get; } = typeNamesBySymbol;
    public IReadOnlySet<string> GuardableTypeKeys { get; } = guardableTypeKeys;
    public PathNaming PathNaming { get; } = pathNaming;
    public DeclarativeMappingRegistry DeclarativeMappings { get; } = declarativeMappings;
    public Action<MetanoDiagnostic> ReportDiagnostic { get; } = reportDiagnostic;

    /// <summary>
    /// The <c>MS0063</c> reporter every dispatcher emission shares: the class
    /// emitter, the module-function groups and the branded companions.
    /// </summary>
    internal AmbiguousDispatchReporter AmbiguousDispatch { get; } = new(reportDiagnostic);

    /// <summary>
    /// Per-export lookup for <c>[NoContainer]</c> static methods: the
    /// emitted (camelCase) function name maps back to its declaring
    /// type's <see cref="IrTranspilableTypeRef"/>. Populated by
    /// <see cref="TypeTransformer.TransformAll"/> after type discovery
    /// and consumed by <see cref="ImportCollector"/> so a flattened
    /// cross-module call site (<c>column(args)</c> referencing a
    /// function emitted in <c>mvu/ui.ts</c>) collects the right
    /// <c>import { column } from "./ui"</c> line. Without this map the
    /// collector — which keys imports off type names — cannot resolve
    /// a bare lowercase identifier back to a transpilable origin.
    /// </summary>
    public IReadOnlyDictionary<
        string,
        NoContainerExport
    > NoContainerFunctionExports { get; init; } =
        new Dictionary<string, NoContainerExport>(StringComparer.Ordinal);

    /// <summary>
    /// Per-source-file synthesized alias map keyed by the absolute file
    /// path. Populated when <c>BuildNoContainerFunctionExports</c> detects a
    /// factory shadowing an imported transpilable type and falls back to
    /// auto-aliasing (Stage 2 of #181). Consumed by
    /// <c>TransformGroup</c> when seeding <c>UsingAliasScope</c> so the
    /// synthesized alias flows through every emit site exactly the way a
    /// user-declared <c>using X = Y;</c> would.
    /// </summary>
    public IReadOnlyDictionary<
        string,
        IReadOnlyDictionary<string, string>
    > SynthesizedAliasesByFile { get; init; } =
        new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);

    /// <summary>
    /// Per-source-file alias map produced by <c>[ImportAlias]</c>
    /// attributes on file-scoped <c>file class TsModule</c> carriers.
    /// Built lazily once per context from the live <c>Compilation</c> so
    /// the registry stays in sync with the source tree on every transform
    /// pass. Layer B in #181's two-layer model: takes precedence over the
    /// user's <c>using</c> aliases (Layer A) and the auto-synthesized
    /// fallback (Stage 2).
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> ImportAliasOverrides =>
        _importAliasOverrides ??= ImportAliasResolver.BuildPerFileAliases(
            Compilation,
            TargetLanguage.TypeScript
        );

    /// <summary>
    /// The barrel-scope claims of the module-function fast paths (spec 013
    /// FR-032), computed once per transform and shared by the module
    /// emission, the export registry and the call sites, so a dispatched
    /// module group spells the same names everywhere.
    /// </summary>
    public required Bridge.TsModuleFunctionClaims ModuleFunctionClaims { get; init; }

    /// <summary>
    /// Recognizes a referenced identifier as the TypeScript guard
    /// function for a transpilable type — i.e. an <c>is{Name}</c>
    /// import where the underlying type is in
    /// <see cref="GuardableTypeKeys"/>. Returns the guarded type's
    /// IR projection so callers can compute file paths / namespaces
    /// without re-looking it up. The <c>is</c> prefix is the TypeScript
    /// naming convention and stays target-local; the IR ships only the
    /// guardable-type set.
    /// </summary>
    public bool TryResolveGuardImport(
        string candidate,
        [NotNullWhen(true)] out IrTranspilableTypeRef? guarded
    ) => TryResolveGuardImport(candidate, TranspilableTypes.GetValueOrDefault, out guarded);

    /// <summary>
    /// <see cref="TryResolveGuardImport(string, out IrTranspilableTypeRef?)"/> with the
    /// guarded type's name resolved by <paramref name="projectTypeNamed"/>: a file that
    /// binds a name two project types share resolves it to the one it names (#743).
    /// </summary>
    public bool TryResolveGuardImport(
        string candidate,
        Func<string, IrTranspilableTypeRef?> projectTypeNamed,
        [NotNullWhen(true)] out IrTranspilableTypeRef? guarded
    )
    {
        guarded = null;

        if (!candidate.StartsWith("is", StringComparison.Ordinal) || candidate.Length <= 2)
            return false;

        var guessedTsName = candidate[2..];

        if (projectTypeNamed(guessedTsName) is not { } resolved)
            return false;

        if (!GuardableTypeKeys.Contains(resolved.Key))
            return false;

        guarded = resolved;

        return true;
    }

    /// <summary>
    /// Resolves the target-facing TypeScript name for a Roslyn type
    /// symbol without needing a constructed
    /// <see cref="TypeScriptTransformContext"/> instance. Used during
    /// the early setup phase of <c>TypeTransformer.TransformAll</c>
    /// where the context does not yet exist; in every other call site
    /// prefer the instance method so future changes stay in one place.
    /// A name that is still the C# name takes the strict-mode escape
    /// (<see cref="EscapedOwnName"/>), so a type from a referenced package
    /// resolves to the name its own package declared it under.
    /// </summary>
    internal static string ResolveTsName(
        IReadOnlyDictionary<string, string>? typeNamesBySymbol,
        INamedTypeSymbol type
    ) =>
        typeNamesBySymbol is not null
        && typeNamesBySymbol.TryGetValue(type.GetCrossAssemblyOriginKey(), out var name)
        && name != type.Name
            ? name
            : EscapedOwnName(type);

    /// <summary>
    /// The C# name of <paramref name="type"/> as its module declares it: a
    /// top-level type is a module-level binding, an identifier position, so a
    /// strict-mode reserved word is escaped (<c>class let</c> → <c>let_</c>,
    /// #791); a nested type is reached as a member and keeps its name. The
    /// producer's declaration and every consumer, in any package, read this rule.
    /// </summary>
    internal static string EscapedOwnName(INamedTypeSymbol type) =>
        type.ContainingType is null ? TypeScriptNaming.EscapeIfReserved(type.Name) : type.Name;

    /// <summary>
    /// The project-type entry of <paramref name="type"/>, looked up by its emitted
    /// name: a <c>[Name]</c>-renamed type's C# name may be another type's emitted
    /// name (<c>[Name("Signals")] static class Signal</c> beside <c>Signal&lt;T&gt;</c>,
    /// #776), so a lookup by <see cref="ISymbol.Name"/> could find the other type.
    /// </summary>
    internal static IrTranspilableTypeRef? TranspilableTypeOf(
        IReadOnlyDictionary<string, IrTranspilableTypeRef> transpilableTypes,
        IReadOnlyDictionary<string, string>? typeNamesBySymbol,
        INamedTypeSymbol type
    ) => transpilableTypes.GetValueOrDefault(ResolveTsName(typeNamesBySymbol, type));

    /// <summary>
    /// The identifier <paramref name="type"/> is declared under in its TypeScript
    /// module: the module-local identifier of a nested type declared at module level
    /// (a <c>private</c> one, #412, or a hoisted one, <see cref="NestedTypes"/>),
    /// otherwise its own name (<see cref="ResolveOwnTsName"/>). Declarations and the
    /// identifiers that must match them (predicate types, <c>instanceof</c> operands)
    /// read this.
    /// </summary>
    public string ResolveTsName(INamedTypeSymbol type) =>
        NestedTypes.ModuleLevelName(type) ?? ResolveOwnTsName(type);

    /// <summary>
    /// The target-facing name of <paramref name="type"/> itself, read from the
    /// frontend-populated <see cref="TypeNamesBySymbol"/> dictionary so
    /// <c>[Name(TypeScript, …)]</c> overrides are honored, falling back to
    /// <see cref="ISymbol.Name"/> for BCL types and anything the frontend did not
    /// precompute. Names derived from the type read it (JSON TypeInfo getters,
    /// <c>is{Name}</c>/<c>assert{Name}</c> guards, discriminator literals), never the
    /// module-local identifier of a <c>private</c> nested type
    /// (<see cref="ResolveTsName(INamedTypeSymbol)"/>), which only declarations and
    /// references spell.
    /// </summary>
    public string ResolveOwnTsName(INamedTypeSymbol type) => ResolveTsName(TypeNamesBySymbol, type);

    /// <summary>
    /// Reports MS0001 (UnsupportedFeature) for an IR-pipeline body the bridge
    /// can't lower. Used as the graceful-failure signal from
    /// <c>IrToTsClassEmitter</c> and <c>TypeTransformer</c> when the legacy
    /// fallbacks are gone but the IR coverage probe still rejects the body —
    /// surfaces the gap at build time instead of crashing or silently dropping
    /// output.
    /// </summary>
    public void ReportUnsupportedBody(ISymbol contextSymbol, string message) =>
        ReportDiagnostic(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Error,
                DiagnosticCodes.UnsupportedFeature,
                message,
                contextSymbol.Locations.FirstOrDefault()
            )
        );

    /// <summary>
    /// The per-compilation type mapping context. Provides explicit access to the mutable
    /// state that <see cref="TypeMapper"/> needs during transformation, replacing the
    /// legacy <c>[ThreadStatic]</c> fields.
    /// </summary>
    public TypeMappingContext? TypeMapping { get; init; }

    /// <summary>
    /// Switches method-body lowering between the IR pipeline (default,
    /// <c>true</c>) and a no-op stub used by tests that want to verify the IR
    /// path is the single source of truth. With the legacy expression/dispatcher
    /// transformers removed, flipping this to <c>false</c> causes constructor
    /// and overload dispatchers to throw — there is no longer-existing fallback
    /// to fall through to.
    /// </summary>
    public bool UseIrBodiesWhenCovered { get; init; } = true;

    /// <summary>
    /// The <c>[PlainObject]</c> types (original definitions) whose <c>isT</c>
    /// guard a polymorphic JSON hierarchy synthesizes without
    /// <c>[GenerateGuard]</c> (spec 009 FR-019 rule 1). Their keys are also in
    /// <see cref="GuardableTypeKeys"/>, so guard references resolve to them.
    /// </summary>
    public IReadOnlySet<INamedTypeSymbol> StructuralGuardTypes { get; init; } =
        new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);

    /// <summary>
    /// The extraction context the core extractors receive, built once here:
    /// the cross-package origin resolver, this compilation, the TypeScript
    /// target and its local-naming decision
    /// (<see cref="Bridge.IrToTsNamingPolicy.LocalNaming"/>) for the
    /// local-name disambiguator (#398). Emitters, bridges and the transformer
    /// pass this object instead of re-threading the individual inputs.
    /// </summary>
    public IrExtractionContext Extraction =>
        new(OriginResolver, Compilation, TsGroupingPolicy.Instance, IrToTsNamingPolicy.LocalNaming)
        {
            EmitsConstructorSelectors = TsConstructorSelectorShapes.EmitsSelectors,
            EmitsBrandedFastPath = TsCompanionPlan.EmitsFastPathFor,
            EmitsStructZeroValue = true,
            LowersTemporalOperators = true,
            UnappliedOperatorDiagnostic = IrToTsExpressionBridge.UnappliedTemporalOperator,
            ErasesCancellationToken = true,
            LowersParamsToRestParameters = true,
            KeepsEmptyBlockComments = true,
            EmitsUsingDeclarations = UsingLowering is UsingLowering.Native,
            HasExceptionRuntimeClass = ExceptionClasses.HasRuntimeClass,
            UnprintableTextReason = TsUnprintableText.ReasonOf,
            EmittedMemberName = IrToTsNamingPolicy.DeclaredNameOf,
            KeepsArgumentEvaluationOrder = true,
            FormatStrings = TsFormatStrings.Instance,
            LowersInterpolatedStringHandlers = true,
            LowersGenericArrayCreation = true,
            RejectsRectangularArrayCreation = true,
            LowersStaticallySatisfiedPatterns = true,
            LowersLocalFunctions = true,
            LowersByDeclarativeMapping = DeclarativeMappings.HasJsMappingFor,
            LowersMappedMember = DeclarativeMappings.HasJsMappingFor,
            ReifiedTypeAnalysis = ReifiedTypeAnalysis,
        };

    /// <summary>
    /// Shared <see cref="IrToTsTypeOverrides"/> that applies <c>[ExportFromBcl]</c>
    /// mappings (decimal → Decimal from decimal.js, etc.) when lowering an
    /// <see cref="IrTypeRef"/> through <see cref="IrToTsTypeMapper"/>. Tracks
    /// per-package usage in <see cref="TypeMappingContext.CrossPackageDependencies"/>
    /// so the CLI driver emits the right <c>package.json#dependencies</c>.
    /// Created once per compilation and reused across every emitter / bridge /
    /// builder that lowers type refs.
    /// </summary>
    public BclExportTypeOverrides BclOverrides =>
        _bclOverrides ??= new BclExportTypeOverrides(
            TypeMapping!.BclExportMap,
            TypeMapping.CrossPackageDependencies
        );

    /// <summary>
    /// Shared <see cref="IrTypeOriginResolver"/> that records cross-assembly
    /// type origins + drains cross-package misses into the current
    /// <see cref="TypeMappingContext"/>. Created once per compilation so the
    /// closure isn't rebuilt on every <see cref="IrTypeRefMapper.Map"/> call.
    /// A named type with an <c>[ExportFromBcl]</c> entry (the full display
    /// string of its original definition) falls back to an origin naming the
    /// export's package, so the collector imports it from there and never by
    /// name match (issue #477).
    /// </summary>
    public IrTypeOriginResolver OriginResolver => _originResolver ??= ComposeOriginResolver();

    private IrTypeOriginResolver ComposeOriginResolver()
    {
        var crossPackage = IrTypeOriginResolverFactory.Create(TypeMapping!);

        return type => crossPackage(type) ?? BclExportOriginOf(type);
    }

    /// <summary>
    /// The origin of the <c>[ExportFromBcl]</c> entry for
    /// <paramref name="type"/>, keyed by the full display string of its
    /// original definition — only the exact BCL symbol matches, so a user
    /// <c>Numerics.Decimal</c> keeps no package origin (issue #477). No
    /// origin when the entry names no package: the declaration binds the
    /// name, not an import (the base emitter emitted none).
    /// </summary>
    private IrTypeOrigin? BclExportOriginOf(INamedTypeSymbol type) =>
        TypeMapping!.BclExportMap.TryGetValue(
            type.OriginalDefinition.ToDisplayString(),
            out var entry
        )
        && entry.FromPackage.Length > 0
            ? new IrTypeOrigin(entry.FromPackage)
            : null;
}

/// <summary>
/// Bundle keyed by a flattened <c>[NoContainer]</c> function name (the
/// camelCased member identifier the consumer file references). Carries
/// the owning type's transpilable shape (namespace / file name) for
/// own-assembly resolution and an optional <see cref="TsTypeOrigin"/>
/// for cross-assembly entries — the latter routes the consumer's import
/// line through the originating <c>[EmitPackage]</c> instead of a
/// project-relative path.
/// </summary>
public sealed record NoContainerExport(
    IrTranspilableTypeRef Owner,
    TsTypeOrigin? CrossPackageOrigin = null
);

/// <summary>
/// Thread-safe emitted-TypeScript <c>MS0002</c> backstop shared across
/// <see cref="TypeScriptTransformContext"/> passes for a single transpilation.
/// </summary>
internal sealed class UnemittedTypeBackstop(
    IReadOnlyDictionary<string, IrUnemittedType> unemittedTypes,
    IReadOnlyList<MetanoDiagnostic> frontendDiagnostics
)
{
    private readonly IReadOnlyDictionary<string, IrUnemittedType> _unemittedTypes = unemittedTypes;

    private readonly HashSet<(string FilePath, string Message)> _frontendByFile =
        frontendDiagnostics
            .Where(d => d.Code == DiagnosticCodes.UnresolvedType)
            .Select(d => (d.Location?.SourceTree?.FilePath ?? string.Empty, d.Message))
            .ToHashSet();

    private readonly HashSet<string> _frontendMessages = frontendDiagnostics
        .Where(d => d.Code == DiagnosticCodes.UnresolvedType)
        .Select(d => d.Message)
        .ToHashSet(StringComparer.Ordinal);

    private readonly ConcurrentDictionary<(string OutputFileKey, string TsName), byte> _reported =
        new();

    public bool TryReport(
        INamedTypeSymbol currentType,
        IReadOnlyList<INamedTypeSymbol> moduleTypes,
        string outputFileKey,
        string typeName,
        [NotNullWhen(true)] out MetanoDiagnostic? diagnostic
    )
    {
        var rootName = ImportCollectionSink.RootOf(typeName);

        if (
            !_unemittedTypes.TryGetValue(rootName, out var unemitted)
            || IsReportedByFrontend(moduleTypes, unemitted.Message)
            || !_reported.TryAdd((outputFileKey, unemitted.TsName), 0)
        )
        {
            diagnostic = null;
            return false;
        }

        diagnostic = new MetanoDiagnostic(
            MetanoDiagnosticSeverity.Warning,
            DiagnosticCodes.UnresolvedType,
            unemitted.Message,
            currentType.Locations.FirstOrDefault()
        );
        return true;
    }

    /// <summary>
    /// An <c>[EmitInFile]</c> module merges types from several source files, and the
    /// frontend reports at whichever file spells the reference, so every type of the
    /// module is checked.
    /// </summary>
    private bool IsReportedByFrontend(
        IReadOnlyList<INamedTypeSymbol> moduleTypes,
        string message
    ) => moduleTypes.Any(type => IsReportedInFilesOf(type, message));

    private bool IsReportedInFilesOf(INamedTypeSymbol type, string message)
    {
        if (type.DeclaringSyntaxReferences.IsDefaultOrEmpty)
            return _frontendMessages.Contains(message);

        return type.DeclaringSyntaxReferences.Any(reference =>
            _frontendByFile.Contains((reference.SyntaxTree.FilePath ?? string.Empty, message))
        );
    }
}
