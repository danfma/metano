using System.Collections.Concurrent;
using System.Collections.Frozen;
using Metano.Annotations;
using Metano.Compiler.Extraction;
using Metano.Compiler.Frontend.Roslyn;
using Metano.Compiler.IR;
using Metano.Compiler.TypeScript.AST;
using Metano.Compiler.TypeScript.Transformation;
using Metano.Packaging.Dependencies;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// The claim results (<see cref="TsOverloadClaims"/>) of every class one
/// transform emits, computed once per declaring type and cached, so a class's
/// own emission and every class that inherits from it read the same names
/// (spec 013 DECIDED-18). Shared by the parallel per-file transforms.
/// <para>
/// A class's claims are a function of its shape — its IR is extracted
/// without bodies (names, visibility, parameters), so the result is the same
/// whichever file asks first, and a base declared in another project, whose
/// syntax this compilation cannot bind, is read the same way — and of one
/// compilation-wide fact: which non-public factories code outside the class
/// body calls (FR-011, <see cref="ConstructorAccessFacts"/>). That fact is
/// known only for this compilation's types; a base from another project is
/// judged by its declared accessibility, so a factory its own package widened
/// reads narrower here, and FR-026 then qualifies a derived factory it could
/// have kept — a different name, never a clash.
/// </para>
/// <para>
/// Call sites reach the constructor claims by overload identity
/// (<see cref="ConstructorNamesOf(IrOverloadRef)"/>), which finds the
/// declaring type by its <see cref="IrTypeKey"/>.
/// </para>
/// </summary>
public sealed class TsOverloadClaimsRegistry(
    TypeScriptTransformContext context,
    ConstructorAccessFacts constructorAccessFacts
)
{
    private static readonly IReadOnlyDictionary<string, TsClaimedMember> NothingInherited =
        new Dictionary<string, TsClaimedMember>(StringComparer.Ordinal);

    private readonly TypeScriptTransformContext _context = context;
    private readonly ConstructorAccessFacts _constructorAccessFacts = constructorAccessFacts;
    private readonly IrToTsTypeOverrides? _typeOverrides = UnrecordedTypeOverridesOf(context);
    private readonly IrTypeOriginResolver? _shapeOriginResolver = UnrecordedOriginResolverOf(
        context
    );
    private readonly ConcurrentDictionary<INamedTypeSymbol, Lazy<TsOverloadClaims>> _claims = new(
        SymbolEqualityComparer.Default
    );
    private readonly ConcurrentDictionary<
        INamedTypeSymbol,
        Lazy<TsInterfaceFastPaths>
    > _interfaceClaims = new(SymbolEqualityComparer.Default);

    private readonly ConcurrentDictionary<
        INamedTypeSymbol,
        Lazy<TsCompanionPlan?>
    > _companionPlans = new(SymbolEqualityComparer.Default);

    private readonly Lazy<FrozenSet<string>> _consumerBoundNames = new(() =>
        ConsumerBoundNamesOf(context)
    );

    private readonly Lazy<FrozenDictionary<string, string?>> _crossPackageExportOwners = new(() =>
        CrossPackageExportOwnersOf(context)
    );

    /// <summary>
    /// Whether a class needs a claim pass: it declares an overload group or a
    /// conversion operator, whose fixed name the pass checks (baseline
    /// FR-078), it extends an emitted class whose static side it must claim
    /// against, or it lists an emitted interface whose names it must declare.
    /// </summary>
    internal static bool AppliesTo(IrClassDeclaration ir) =>
        HasOverloadGroup(ir)
        || HasConversion(ir)
        || IrToTsClassBridge.BuildExtends(ir) is TsNamedType
        || DeclaresTranspiledInterface(ir);

    /// <summary>
    /// The emitted fast-path name of a root overload (spec 013 FR-025): a
    /// class method's as its class claimed it, an interface member's as its
    /// interface declares it; <c>null</c> when this compilation cannot see
    /// the declaring type.
    /// </summary>
    internal string? RootFastPathOf(IrOverloadRef root)
    {
        if (IrTypeKeys.Find(root.DeclaringType, _context.Compilation) is not { } type)
            return null;

        // A containerless class or an extension container emits its
        // dispatched groups as module functions, whose fast paths the
        // barrel-scope claim pass names (spec 013 FR-032) — not as class
        // members.
        if (TsModuleFunctionClaims.IsModuleFunctionType(type))
        {
            var claim = _context.ModuleFunctionClaims.ClaimOf(root);

            if (claim is null || !CanSpellFastPath(type, claim.FastPath))
                return null;

            return claim.FastPath;
        }

        if (type.TypeKind == TypeKind.Interface)
            return InterfaceFastPathsOf(type).NameAt(root.MemberName, root.Ordinal);

        // A branded wrapper over a primitive emits its static groups as the
        // functions of its companion namespace, named by the companion's
        // plan (#569); any other wrapper is an ordinary class.
        return CompanionPlanOf(type) is { } companion
            ? companion.FastPathAt(root.MemberName, root.Ordinal)
            : For(type).FastPathNameAt(root.MemberName, root.Ordinal);
    }

    /// <summary>
    /// The emitted name of a class method a constructed root's dispatcher
    /// forwards to (<see cref="IrConstructedRoot.Forwards"/>, #594): the fast
    /// path of a dispatched overload, else the lone method's own name;
    /// <c>null</c> when this compilation cannot see the declaring type.
    /// </summary>
    internal string? ImplementationNameOf(IrOverloadRef implementation)
    {
        if (RootFastPathOf(implementation) is { } fastPath)
            return fastPath;

        if (IrTypeKeys.Find(implementation.DeclaringType, _context.Compilation) is not { } type)
            return null;

        var declaration = (ShapeOf(type).Members ?? [])
            .OfType<IrMethodDeclaration>()
            .SelectMany(method => IrMethodGroup.Of(method).Members)
            .FirstOrDefault(method =>
                method.Name == implementation.MemberName
                && method.DeclarationOrdinal == implementation.Ordinal
            );

        return declaration is null ? null : TsClassMemberTable.MethodNameOf(declaration);
    }

    /// <summary>
    /// The companion plan of a branded struct, computed on first use from
    /// its shape; <c>null</c> for a type that emits no companion namespace.
    /// The type's emission and every call into it read this one plan.
    /// </summary>
    internal TsCompanionPlan? CompanionPlanOf(INamedTypeSymbol type)
    {
        if (!TsCompanionPlan.AppliesTo(type))
            return null;

        return _companionPlans
            .GetOrAdd(type.OriginalDefinition, declaration => new Lazy<TsCompanionPlan?>(() =>
                TsCompanionPlan.Of(ShapeOf(declaration))
            ))
            .Value;
    }

    /// <summary>The fast-path names of an interface, computed on first use.</summary>
    internal TsInterfaceFastPaths InterfaceFastPathsOf(INamedTypeSymbol type) =>
        _interfaceClaims
            .GetOrAdd(type.OriginalDefinition, declaration => new Lazy<TsInterfaceFastPaths>(() =>
                TsInterfaceFastPaths.Of(InterfaceShapeOf(declaration))
            ))
            .Value;

    /// <summary>
    /// The selector and factory names of the constructor overload a call site
    /// identifies (spec 013 DECIDED-18); <c>null</c> when this compilation
    /// cannot see the declaring type, which keeps the dispatcher call.
    /// </summary>
    internal TsConstructorOverloadNames? ConstructorNamesOf(IrOverloadRef overload) =>
        IrTypeKeys.Find(overload.DeclaringType, _context.Compilation) is { } type
            ? For(type).ConstructorNamesOf(overload.Ordinal)
            : null;

    /// <summary>The claims of <paramref name="type"/>, computed on first use.</summary>
    internal TsOverloadClaims For(INamedTypeSymbol type) =>
        _claims
            .GetOrAdd(type.OriginalDefinition, declaration => new Lazy<TsOverloadClaims>(() =>
                Compute(declaration)
            ))
            .Value;

    private TsOverloadClaims Compute(INamedTypeSymbol type)
    {
        var ir = ShapeOf(type);

        var interfaceRequirements = new TsInterfaceRequirementFinder(
            InterfaceShapeOf,
            InterfaceFastPathsOf,
            ShapeOf,
            For
        ).Of(type, ir, EmittedBaseOf(type, ir));

        return TsOverloadClaimPass.Run(
            new TsClaimPassInput(
                ir,
                _context.ResolveTsName(type),
                InheritedStaticsOf(type, ir),
                InheritedInstancesOf(type, ir),
                constructor =>
                    IrToTsConstructorFactoryBridge.SignatureOf(
                        ir,
                        constructor,
                        IsWidened(type, constructor),
                        _typeOverrides
                    ),
                RootFastPathOf
            )
            {
                InterfaceRequirements = interfaceRequirements,
            }
        );
    }

    /// <summary>Whether code outside the class body calls the overload's factory (FR-011).</summary>
    private bool IsWidened(INamedTypeSymbol type, IrConstructorDeclaration constructor) =>
        _constructorAccessFacts.OutsideCallOfFactory(type, constructor.DeclarationOrdinal)
            is not null;

    private IrClassDeclaration ShapeOf(INamedTypeSymbol type)
    {
        using var _ = ExtractionDiagnostics.Suppress();

        var extraction = _context.Extraction with
        {
            Compilation = null,
            OriginResolver = _shapeOriginResolver,
        };

        return IrEmissionNormalizer.Normalize(
            IrClassExtractor.Extract(type, extraction),
            _context.NestedTypes.ModuleLevelName(type)
        );
    }

    private IrInterfaceDeclaration InterfaceShapeOf(INamedTypeSymbol type)
    {
        using var _ = ExtractionDiagnostics.Suppress();

        return IrInterfaceExtractor.Extract(type, _context.Extraction with { Compilation = null });
    }

    /// <summary>
    /// The instance side the class inherits from its emitted base, of every
    /// visibility (claim step 7); nothing when the base is not an emitted
    /// class.
    /// </summary>
    private IReadOnlyDictionary<string, TsClaimedMember> InheritedInstancesOf(
        INamedTypeSymbol type,
        IrClassDeclaration ir
    ) =>
        IrToTsClassBridge.BuildExtends(ir) is TsNamedType && EmittedBaseOf(type, ir) is { } baseType
            ? For(baseType).Instances
            : NothingInherited;

    /// <summary>
    /// The static side the class inherits from its emitted base, rewritten
    /// into its own type parameters; nothing when the base is not an emitted
    /// class.
    /// </summary>
    private IReadOnlyDictionary<string, TsClaimedMember> InheritedStaticsOf(
        INamedTypeSymbol type,
        IrClassDeclaration ir
    )
    {
        if (IrToTsClassBridge.BuildExtends(ir) is not TsNamedType extendsType)
            return NothingInherited;

        if (EmittedBaseOf(type, ir) is not { } baseType)
            return NothingInherited;

        var baseTypeParameterNames = baseType
            .OriginalDefinition.TypeParameters.Select(parameter => parameter.Name)
            .ToList();

        return TsFactoryInheritance.Inherit(
            For(baseType).Statics,
            baseTypeParameterNames,
            extendsType,
            (ir.TypeParameters ?? []).Select(parameter => parameter.Name).ToList()
        );
    }

    /// <summary>
    /// The base class of a class that extends one, when the target emits it:
    /// not an erased or BCL base, and not an ambient (<c>[External]</c>) one.
    /// </summary>
    private static INamedTypeSymbol? EmittedBaseOf(INamedTypeSymbol type, IrClassDeclaration ir) =>
        ir.BaseType is IrNamedTypeRef { Semantics.IsTranspilable: true }
        && type.BaseType is { } baseType
        && !baseType.IsAmbient()
            ? baseType
            : null;

    /// <summary>
    /// The type mapping of the class emitter's factory parameters, without
    /// recording the packages it maps to: reading a type's shape for its
    /// claims imports nothing.
    /// </summary>
    private static IrToTsTypeOverrides? UnrecordedTypeOverridesOf(
        TypeScriptTransformContext context
    ) =>
        context.TypeMapping is { } typeMapping
            ? new BclExportTypeOverrides(
                typeMapping.BclExportMap,
                new CrossPackageDependencyLedger()
            )
            : null;

    private static IrTypeOriginResolver? UnrecordedOriginResolverOf(
        TypeScriptTransformContext context
    ) =>
        context.TypeMapping is { } typeMapping
            ? IrTypeOriginResolverFactory.CreateUnrecorded(typeMapping)
            : null;

    /// <summary>
    /// Whether the class lists an emitted interface, whose names it must
    /// declare (<see cref="TsInterfaceRequirement"/>).
    /// </summary>
    private static bool DeclaresTranspiledInterface(IrClassDeclaration ir) =>
        (ir.Interfaces ?? []).Any(contract =>
            contract is IrNamedTypeRef { Semantics.IsTranspilable: true }
        );

    private static bool HasConversion(IrClassDeclaration ir) =>
        (ir.Members ?? []).Any(member =>
            member is IrMethodDeclaration { Semantics.ConversionName: not null }
        );

    private static bool HasOverloadGroup(IrClassDeclaration ir) =>
        ir.Constructor is { Overloads.Count: > 0 }
        || (ir.Members ?? []).Any(member =>
            member is IrMethodDeclaration { OverloadName: not null }
        );

    /// <summary>
    /// Whether a call in this compilation can spell <paramref name="fastPath"/>,
    /// a module function of <paramref name="type"/> the barrel claimed, as a bare
    /// name imported from the producer. A function of this assembly always can.
    /// A referenced producer's fast path is spelled only when its name stands
    /// for nothing else here: it is not a name this compilation binds itself
    /// (an own module function, variable, extension helper, <c>[Import]</c>
    /// facade, type, type guard or a <c>using</c> alias), no annotation of this
    /// or a referenced assembly spells it at its call sites
    /// (<see cref="HandWrittenBareNames"/>), no body of the file being emitted
    /// binds it (<see cref="FileLocalBindings"/>), the producer is a
    /// package whose origin this transform resolves, and no other referenced
    /// package exports the same bare name — that package's plain function or
    /// fast path, in whichever order the references come. Otherwise the call
    /// keeps the producer's dispatcher, as it did before fast paths crossed
    /// packages, instead of binding to the wrong function or importing one name
    /// twice (TS2300). The dispatcher is no safer than it was: it is imported by
    /// its bare name, so where two packages export that name the first
    /// reference still wins.
    /// </summary>
    private bool CanSpellFastPath(INamedTypeSymbol type, string fastPath)
    {
        if (
            SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, _context.CurrentAssembly)
        )
            return true;

        if (_consumerBoundNames.Value.Contains(fastPath) || FileLocalBindings.Shadow(fastPath))
            return false;

        if (
            IrToTsTypeMapper.UsingAliases is { } scope
            && scope.AliasToCanonical.ContainsKey(fastPath)
        )
            return false;

        var ownerKey = OwnerKeyOf(type);

        if (_context.TypeMapping is not { } typeMapping)
            return false;

        if (!typeMapping.CrossAssemblyOrigins.ContainsKey(ownerKey))
            return false;

        return !_crossPackageExportOwners.Value.TryGetValue(fastPath, out var owner)
            || string.Equals(owner, ownerKey, StringComparison.Ordinal);
    }

    private static string OwnerKeyOf(INamedTypeSymbol type) =>
        type.OriginalDefinition.AsDeclared().GetCrossAssemblyOriginKey();

    /// <summary>
    /// Every top-level name the files of this assembly bind for something of
    /// their own, import under a fixed name or spell because an annotation does.
    /// </summary>
    private static FrozenSet<string> ConsumerBoundNamesOf(TypeScriptTransformContext context)
    {
        var names = new HashSet<string>(StringComparer.Ordinal) { "Temporal" };

        names.UnionWith(context.NoContainerFunctionExports.Keys);
        names.UnionWith(context.ExtensionHelperFunctions.Keys);
        names.UnionWith(context.ModuleFunctionClaims.CurrentTakenNames);
        names.UnionWith(context.ExternalImportMap.Keys);
        names.UnionWith(HandWrittenBareNames.VisibleTo(context.Compilation));

        foreach (var external in context.ExternalImportMap.Values)
        {
            names.Add(external.Name);

            if (external.EmittedName is { Length: > 0 } emitted)
                names.Add(emitted);
        }

        foreach (var export in context.BclExportMap.Values)
        {
            if (export.ExportedName is { Length: > 0 } exported)
                names.Add(exported);
        }

        foreach (var type in TypeGuardBuilder.EnumerateAssemblyTypes(context.CurrentAssembly))
        {
            if (
                SymbolHelper.IsContainerless(type)
                || SymbolHelper.HasIgnore(type, TargetLanguage.TypeScript)
            )
                continue;

            names.Add(context.ResolveTsName(type));

            if (context.GuardableTypeKeys.Contains(type.GetCrossAssemblyOriginKey()))
            {
                names.Add("is" + context.ResolveOwnTsName(type));
                names.Add("is" + context.ResolveTsName(type));
            }
        }

        names.RemoveWhere(string.IsNullOrEmpty);

        return names.ToFrozenSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// Maps each bare name a referenced <c>[EmitPackage]</c> package exports to
    /// the one type that owns it, or to <c>null</c> when two different types
    /// claim it. A project reference exports its claimed dispatchers and fast
    /// paths, a metadata-only one its plain function names; both export their
    /// module variables, extension accessors and types.
    /// </summary>
    private static FrozenDictionary<string, string?> CrossPackageExportOwnersOf(
        TypeScriptTransformContext context
    )
    {
        var owners = new Dictionary<string, string?>(StringComparer.Ordinal);
        var emitTarget = (int)TargetLanguage.TypeScript.ToEmitTarget();

        foreach (var reference in context.Compilation.References)
        {
            if (context.Compilation.GetAssemblyOrModuleSymbol(reference) is not IAssemblySymbol asm)
                continue;

            if (SymbolEqualityComparer.Default.Equals(asm, context.CurrentAssembly))
                continue;

            var transpiles = asm.GetAttributes()
                .Any(attribute =>
                    attribute.AttributeClass?.Name
                        is "TranspileAssemblyAttribute"
                            or "TranspileAssembly"
                );

            if (!transpiles || SymbolHelper.GetEmitPackageInfo(asm, emitTarget) is null)
                continue;

            RecordExportsOf(asm, owners, context);
        }

        return owners.ToFrozenDictionary(StringComparer.Ordinal);
    }

    private static void RecordExportsOf(
        IAssemblySymbol asm,
        Dictionary<string, string?> owners,
        TypeScriptTransformContext context
    )
    {
        var hasSource = ProjectReferenceSources.HasSource(asm);

        foreach (
            var staticType in TypeScriptTransformContext.EnumerateTopLevelStaticTypes(
                asm.GlobalNamespace
            )
        )
        {
            if (
                staticType.DeclaredAccessibility != Accessibility.Public
                || !TsModuleFunctionClaims.IsModuleFunctionType(staticType)
            )
                continue;

            var ownerKey = OwnerKeyOf(staticType);
            var claimed = hasSource
                ? context.ModuleFunctionClaims.ClaimedNamesOf(staticType)
                : null;

            foreach (var member in staticType.GetMembers().OfType<IMethodSymbol>())
            {
                if (!member.IsExportedModuleFunction(TargetLanguage.TypeScript))
                    continue;

                if (claimed is not null && claimed.TryGetValue(member.AsDeclared(), out var claim))
                {
                    Record(owners, claim.Dispatcher, ownerKey);
                    Record(owners, claim.FastPath, ownerKey);
                }
                else
                {
                    Record(owners, IrToTsNamingPolicy.ToFunctionName(member), ownerKey);
                }
            }

            foreach (var member in staticType.GetMembers())
            {
                if (
                    IrModuleVariableExtractor.IsModuleState(member, TargetLanguage.TypeScript)
                    && member.DeclaredAccessibility == Accessibility.Public
                )
                    Record(owners, ModuleVariableValidator.EmittedName(member), ownerKey);
            }

            foreach (
                var name in TypeScriptTransformContext.ExportedExtensionAccessorNames(staticType)
            )
                Record(owners, name, ownerKey);
        }

        foreach (var type in TypeGuardBuilder.EnumerateAssemblyTypes(asm))
        {
            if (
                type.DeclaredAccessibility != Accessibility.Public
                || SymbolHelper.IsContainerless(type)
                || SymbolHelper.HasIgnore(type, TargetLanguage.TypeScript)
                || type.IsAmbient()
            )
                continue;

            var emittedName = SymbolHelper.GetNameOverride(type, TargetLanguage.TypeScript)
                ?? TypeScriptTransformContext.EscapedOwnName(type);

            Record(owners, emittedName, OwnerKeyOf(type));
        }
    }

    private static void Record(Dictionary<string, string?> owners, string name, string ownerKey)
    {
        if (!owners.TryGetValue(name, out var existing))
            owners[name] = ownerKey;
        else if (!string.Equals(existing, ownerKey, StringComparison.Ordinal))
            owners[name] = null;
    }
}
