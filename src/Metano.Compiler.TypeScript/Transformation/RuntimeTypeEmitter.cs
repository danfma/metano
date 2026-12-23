using System.Globalization;
using Metano.Annotations;
using Metano.Compiler.Diagnostics;
using Metano.Compiler.Extraction;
using Metano.Compiler.IR;
using Metano.Compiler.TypeScript.Analysis;
using Metano.Compiler.TypeScript.AST;
using Metano.Compiler.TypeScript.Bridge;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.TypeScript.Transformation;

/// <summary>
/// The runtime type descriptor of a reached declaration (spec 011 FR-018,
/// FR-019, FR-049, as amended by D29 and D32), a TypeScript projection of its
/// declaration data — there is no descriptor in the IR. Every shape is a data
/// literal exported from the module of its type that imports nothing from
/// <c>metano-runtime</c> but an interface's <c>implementsInterface</c>, and every
/// cross-module reference in it is a thunk, so a module loads in any order and
/// an unused descriptor bundles to nothing:
/// <list type="bullet">
///   <item>a reached class, record or struct gets
///   <c>export const C$runtimeType: ClassType&lt;C&gt;</c> right before its
///   declaration (reading the class through a <c>ctor</c> getter and thunks;
///   when the class itself has a static field initializer that may run code
///   at class evaluation time, a <c>let C$class</c> assigned in a leading
///   <c>static { C$class = this; }</c> block prevents TDZ errors), a
///   module-level nested one unexported and exposed by its container's static
///   getter;</item>
///   <item>an interface gets <c>export const IFoo$runtimeType: InterfaceType&lt;IFoo&gt;</c>
///   after its declaration;</item>
///   <item>an enum gets <c>export const E$runtimeType: EnumType&lt;E&gt;</c> after
///   its <c>as const</c> object, whose <c>test</c> is the enum's value test
///   (<see cref="IrToTsEnumValueTest"/>), the one every other enum test
///   renders.</item>
/// </list>
/// An unlinked class never names its descriptor, so a bundle that keeps the
/// class keeps no descriptor it does not read. What a class states about itself
/// instead is plain data, with no import and no computed key:
/// <c>static readonly $interfaces</c>, the full names of the interfaces a test
/// finds it by (the runtime tags its prototype on the first test), and
/// <c>static readonly $typeName</c>, the CLR name an <c>InvalidCastException</c>
/// reports. Reached classes link to their descriptors with
/// <c>static get $runtimeType()</c> (or self-register once at the start of their constructors via
/// <c>registerRuntimeType</c> when concrete and unlinked) when the compilation asks
/// <c>GetType()</c> of a value, for any class explicitly reached by a runtime question or
/// <c>[EmitRuntimeType]</c>, and in a program for every reached non-exception class; referenced
/// library classes are registered on demand via <c>$registerRuntimeTypes</c>.
/// </summary>
internal sealed class RuntimeTypeEmitter(TypeScriptTransformContext context)
{
    private const string ValueParameter = "v";

    /// <summary>The static member that lists the interfaces a class implements.</summary>
    public const string InterfacesField = "$interfaces";

    /// <summary>The static member that holds a class's CLR full name.</summary>
    public const string TypeNameField = "$typeName";

    /// <summary>The name of the function a file registers its classes through.</summary>
    public const string RegistrationsFunctionName = "$registerRuntimeTypes";

    /// <summary>The parameter a descriptor's <c>default</c> and <c>create</c> take.</summary>
    private const string DescriptorTypeArgumentsName = "typeArguments";

    /// <summary>
    /// The TypeScript names of the types the file being transformed declares, set by the
    /// transform of a file group: a descriptor export named like another declaration of the
    /// file is a clash whatever order the declarations come in. <c>null</c> outside a group.
    /// </summary>
    private static readonly AsyncLocal<IReadOnlySet<string>?> s_fileDeclaredNames = new();

    private readonly TypeScriptTransformContext _context = context;

    private readonly Dictionary<INamedTypeSymbol, bool?> _linkOverrides = new(
        SymbolEqualityComparer.Default
    );

    internal static IReadOnlySet<string>? FileDeclaredNames
    {
        get => s_fileDeclaredNames.Value;
        set => s_fileDeclaredNames.Value = value;
    }

    private RuntimeTypeReachabilityResult RuntimeTypes => _context.RuntimeTypes;

    /// <summary>
    /// Whether this compilation needs a <c>$registerRuntimeTypes</c> function at <c>GetType()</c>
    /// sites: true when it asks <c>GetType()</c> of values and mentions at least one referenced
    /// library class.
    /// </summary>
    public bool HasRegistrations =>
        RuntimeTypes.AsksRuntimeTypeOfValues && RuntimeTypes.LibraryClasses.Count > 0;

    /// <summary>
    /// Whether the class <paramref name="type"/> will emit a descriptor export into
    /// <paramref name="sink"/> (reached and free of export name clashes).
    /// </summary>
    public bool WillDescribeClass(INamedTypeSymbol type, IReadOnlyList<TsTopLevel> sink) =>
        IsReached(type) && !HasExportClash(DescriptorExportName(type), sink);

    /// <summary>
    /// Decorates every emitted class in the file group (<paramref name="targets"/>) with
    /// its static metadata, its exported descriptor literal, guarded pre-<c>super()</c>
    /// constructor self-registration for concrete unlinked classes, and — per class, when the
    /// class exposes its descriptor via <c>ReadsClassDescriptors</c>, a descriptor link, or
    /// constructor self-registration and has a static field initializer that may run code during
    /// class evaluation — <c>let Class$class</c> + <c>static { Class$class = this; }</c> to
    /// prevent TDZ errors.
    /// </summary>
    public void DecorateGroup(
        List<TsTopLevel> statements,
        IReadOnlyList<PendingClassDecoration> targets
    )
    {
        var decoration = new GroupDecorationContext(statements, []);

        foreach (var target in targets)
        {
            DecorateTarget(decoration, statements, target, pathIndex: 0);
        }

        // Hoist every synthetic `let <Prefix>$class` / `let <Prefix>$registered` above all
        // classes in the file so static initializers never hit a `let` TDZ error on them.
        if (decoration.SyntheticDeclarations.Count > 0)
        {
            statements.InsertRange(0, decoration.SyntheticDeclarations);
        }
    }

    private void DecorateTarget(
        GroupDecorationContext decoration,
        List<TsTopLevel> container,
        PendingClassDecoration target,
        int pathIndex
    )
    {
        if (pathIndex == target.NamespacePath.Count)
        {
            DecorateResolvedClass(decoration, container, target);

            return;
        }

        var segment = target.NamespacePath[pathIndex];

        for (var i = 0; i < container.Count; i++)
        {
            if (
                container[i] is not TsNamespaceDeclaration ns
                || ns.Name != segment
                || ns.Members is null
            )
            {
                continue;
            }

            var nestedMembers = ns.Members.ToList();
            var beforeCount = nestedMembers.Count;

            DecorateTarget(decoration, nestedMembers, target, pathIndex + 1);

            if (nestedMembers.Count != beforeCount || !nestedMembers.SequenceEqual(ns.Members))
            {
                container[i] = ns with { Members = nestedMembers };

                return;
            }
        }
    }

    private void DecorateResolvedClass(
        GroupDecorationContext decoration,
        List<TsTopLevel> container,
        PendingClassDecoration target
    )
    {
        var index = container.FindIndex(statement =>
            statement is TsClass cls && cls.Name == target.ClassName
        );

        if (index < 0 || container[index] is not TsClass declaration)
        {
            return;
        }

        var exportName = DescriptorExportName(target.Type);
        var reached = IsReached(target.Type);
        var clashScope = ClashScopeOf(decoration, container, target);

        var clashes =
            reached
            && ReportsExportClash(
                target.Type,
                exportName,
                clashScope,
                checkFileDeclaredNames: target.NamespacePath.Count == 0
            );

        var describes = reached && !clashes;
        var links = Links(target.Type);
        var needsSelfRegistration = NeedsSelfRegistration(target.Type, describes, links);

        var exposesDescriptor =
            describes && (RuntimeTypes.ReadsClassDescriptors || links || needsSelfRegistration);

        var classRefName = exposesDescriptor
            ? ResolveClassRefName(target, declaration, decoration.FileStatements, clashScope)
            : null;

        var registeredFlagName = needsSelfRegistration
            ? ResolveRegisteredFlagName(target, declaration, decoration.FileStatements, clashScope)
            : null;

        RewriteClassAndInsertDescriptor(
            container,
            index,
            declaration,
            new ClassDecorationPlan(
                target.Type,
                exportName,
                describes,
                classRefName,
                needsSelfRegistration,
                registeredFlagName
            )
        );

        if (classRefName is not null)
        {
            decoration.SyntheticDeclarations.Add(
                ClassRefDeclaration(classRefName, declaration.Name, target.NamespacePath)
            );
        }

        if (registeredFlagName is not null)
        {
            decoration.SyntheticDeclarations.Add(RegisteredFlagDeclaration(registeredFlagName));
        }
    }

    private bool NeedsSelfRegistration(INamedTypeSymbol type, bool describes, bool links) =>
        describes && !type.IsAbstract && !links && LinksOrRegistersInCompilation(type);

    private void RewriteClassAndInsertDescriptor(
        List<TsTopLevel> container,
        int index,
        TsClass declaration,
        ClassDecorationPlan plan
    )
    {
        var statics = ClassStatics(plan.Type, declaration, plan.ExportName, plan.Describes);

        var updatedConstructor = UpdatedConstructor(
            declaration,
            plan.ExportName,
            plan.NeedsSelfRegistration,
            plan.RegisteredFlagName
        );

        var leading = LeadingMembers(plan.ClassRefName, statics);

        if (leading.Count > 0 || !ReferenceEquals(updatedConstructor, declaration.Constructor))
        {
            container[index] = declaration with
            {
                Members = [.. leading, .. declaration.Members],
                Constructor = updatedConstructor,
            };
        }

        if (plan.Describes)
        {
            var isModuleLocal = _context.NestedTypes.IsModuleLevel(plan.Type);

            container.Insert(
                index,
                ClassDescriptor(
                    plan.Type,
                    declaration,
                    plan.ExportName,
                    selfName: plan.ClassRefName ?? declaration.Name,
                    exported: !isModuleLocal
                )
            );
        }
    }

    private string? ResolveClassRefName(
        PendingClassDecoration target,
        TsClass declaration,
        List<TsTopLevel> fileStatements,
        List<TsTopLevel> clashScope
    )
    {
        if (
            SymbolHelper.IsJsonSerializerContext(target.Type)
            || !HasStaticCodeInitializer(declaration)
        )
        {
            return null;
        }

        var candidate = $"{PrefixOf(target, declaration)}$class";

        if (!HasHelperClash(candidate, fileStatements, clashScope))
        {
            return candidate;
        }

        ReportHelperClash(target.Type, candidate, "descriptor TDZ guard");

        return null;
    }

    private string? ResolveRegisteredFlagName(
        PendingClassDecoration target,
        TsClass declaration,
        List<TsTopLevel> fileStatements,
        List<TsTopLevel> clashScope
    )
    {
        var candidate = $"{PrefixOf(target, declaration)}$registered";

        if (!HasHelperClash(candidate, fileStatements, clashScope))
        {
            return candidate;
        }

        ReportHelperClash(target.Type, candidate, "registration guard");

        return null;
    }

    /// <summary>
    /// The static members the compiler adds to the class: <c>$typeName</c>,
    /// <c>$interfaces</c> and the descriptor link. A static member of the class that the output
    /// names the same is <c>MS0001</c>, and the compiler's member is left out.
    /// </summary>
    private List<TsClassMember> ClassStatics(
        INamedTypeSymbol type,
        TsClass declaration,
        string exportName,
        bool describes
    )
    {
        List<TsClassMember> members = [];

        TsClassMember[] candidates =
        [
            .. TypeNameMembers(type, declaration),
            .. InterfacesMembers(type),
            .. describes ? LinkMembers(type, declaration, exportName) : [],
        ];

        foreach (var candidate in candidates)
        {
            var candidateName = StaticMemberNameOf(candidate);

            if (candidateName is null)
            {
                continue;
            }

            if (declaration.Members.Any(member => StaticMemberNameOf(member) == candidateName))
            {
                ReportStaticClash(type, candidateName);
            }
            else
            {
                members.Add(candidate);
            }
        }

        return members;
    }

    private string DescriptorExportName(INamedTypeSymbol type) =>
        $"{_context.ResolveTsName(type)}{IrToTsRuntimeTypeReferences.ExportSuffix}";

    private TsTopLevel ClassDescriptor(
        INamedTypeSymbol type,
        TsClass declaration,
        string exportName,
        string selfName,
        bool exported = true
    ) =>
        ExportedDescriptor(
            exportName,
            "ClassType",
            SelfType(type, declaration.Name, ArgumentOf(type)),
            ClassLiteral(type, declaration, selfName),
            exported
        );

    /// <summary>
    /// <c>static readonly $typeName = "Zoo.Dog"</c> on a class whose CLR full name is not its
    /// TypeScript name, in a compilation that casts or is a library (and on any reached class):
    /// the name a failed cast reports without a descriptor.
    /// </summary>
    private IEnumerable<TsClassMember> TypeNameMembers(INamedTypeSymbol type, TsClass declaration)
    {
        if (!EmitsTypeName(type, declaration.Name))
            return [];

        return
        [
            new TsFieldMember(
                TypeNameField,
                new TsStringType(),
                new TsStringLiteral(FullNameOf(type)),
                Readonly: true,
                Static: true,
                Override: BaseEmitsTypeName(type)
            ),
        ];
    }

    private bool EmitsTypeName(INamedTypeSymbol type, string tsName) =>
        FullNameOf(type) != tsName && (RuntimeTypes.ListsTypeNames || IsReached(type));

    /// <summary>
    /// Whether any base class in the chain states <c>$typeName</c> too, so the class's own is an
    /// <c>override</c>: a class of this compilation, or of a referenced library (compiled by
    /// the same rule), whose CLR full name differs from its emitted TypeScript name (which a
    /// <c>[Name]</c> or a closed family changes).
    /// </summary>
    private bool BaseEmitsTypeName(INamedTypeSymbol type)
    {
        for (
            var current = NonObjectBaseDefinitionOf(type);
            current is not null;
            current = NonObjectBaseDefinitionOf(current)
        )
        {
            if (ClassEmitsTypeName(current))
                return true;
        }

        return false;
    }

    private bool ClassEmitsTypeName(INamedTypeSymbol definition)
    {
        if (IsOfThisCompilation(definition))
        {
            return RuntimeTypeReachability.IsDescribableClass(definition)
                && EmitsTypeName(definition, RuntimeClassNameOf(definition));
        }

        // A library lists every type name (see RuntimeTypeReachabilityResult.ListsTypeNames).
        return RuntimeTypeReachability.IsLibraryClassWithDescriptor(definition)
            && FullNameOf(definition) != RuntimeClassNameOf(definition);
    }

    /// <summary>
    /// <c>static readonly $interfaces = ["Zoo.IPet", "Zoo.INamed"]</c>: the full names of the
    /// interfaces a test of the class finds it by, the inherited ones included. Plain data: no
    /// import, no computed key, so a bundle that keeps the class keeps nothing it does not read.
    /// </summary>
    private IEnumerable<TsClassMember> InterfacesMembers(INamedTypeSymbol type)
    {
        var names = ListedInterfaceNamesOf(type);

        if (names.Count == 0)
            return [];

        return
        [
            new TsFieldMember(
                InterfacesField,
                new TsArrayType(new TsStringType(), IsReadonly: true),
                new TsArrayLiteral([
                    .. names.Select(name => (TsExpression)new TsStringLiteral(name)),
                ]),
                Readonly: true,
                Static: true,
                Override: BaseListsInterfaces(type)
            ),
        ];
    }

    /// <summary>
    /// The interfaces of <paramref name="type"/> a class lists: the reached ones of this
    /// compilation (every describable one when the compilation lists them all: a library's
    /// consumers test its classes against interfaces it never reaches), and every one of a
    /// referenced library or the runtime that has a descriptor.
    /// </summary>
    private IReadOnlyList<string> ListedInterfaceNamesOf(INamedTypeSymbol type) =>
        [
            .. type
                .AllInterfaces.Select(iface => iface.OriginalDefinition)
                .Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default)
                .Where(iface => IsListedBy(iface, type))
                .Select(FullNameOf),
        ];

    private bool IsListedBy(INamedTypeSymbol iface, INamedTypeSymbol type) =>
        IsOfThisCompilation(iface)
            ? IsReached(iface)
                || (
                    ListsEveryInterface(type)
                    && RuntimeTypeReachability.IsDescribableInterface(iface)
                )
            : IsListedExternalInterface(iface);

    private bool ListsEveryInterface(INamedTypeSymbol type) =>
        RuntimeTypes.ListsAllInterfaces || RuntimeTypeReachability.HasEmitRuntimeType(type);

    /// <summary>
    /// An interface of a referenced library, or declared by the runtime, that has a descriptor
    /// is listed on every class that implements it, tested here or not: a library that receives
    /// the instance tests it against interfaces this compilation never names.
    /// </summary>
    private bool IsListedExternalInterface(INamedTypeSymbol iface) => HasDescriptor(iface);

    /// <summary>
    /// Whether any base class in the chain declares <c>$interfaces</c> too, so the class's own is an
    /// <c>override</c>: a class of this compilation lists some, or a class of a referenced
    /// library implements an interface that library lists. A library lists every describable
    /// interface of its own, and every external one that has a descriptor, on each class.
    /// </summary>
    private bool BaseListsInterfaces(INamedTypeSymbol type)
    {
        for (
            var current = NonObjectBaseDefinitionOf(type);
            current is not null;
            current = NonObjectBaseDefinitionOf(current)
        )
        {
            if (ClassListsInterfaces(current))
                return true;
        }

        return false;
    }

    private bool ClassListsInterfaces(INamedTypeSymbol definition)
    {
        if (IsOfThisCompilation(definition))
        {
            return RuntimeTypeReachability.IsDescribableClass(definition)
                && ListedInterfaceNamesOf(definition).Count > 0;
        }

        return RuntimeTypeReachability.IsLibraryClassWithDescriptor(definition)
            && definition
                .AllInterfaces.Select(iface => iface.OriginalDefinition)
                .Any(iface => ListedByLibrary(iface, definition));
    }

    private bool ListedByLibrary(INamedTypeSymbol iface, INamedTypeSymbol libraryClass) =>
        SymbolEqualityComparer.Default.Equals(
            iface.ContainingAssembly,
            libraryClass.ContainingAssembly
        )
            ? RuntimeTypeReachability.IsDescribableInterface(iface)
            : IsListedExternalInterface(iface);

    /// <summary>
    /// <c>static get $runtimeType(): ClassType&lt;C&gt; { return C$runtimeType; }</c> on a
    /// reached class that <see cref="Links"/>: the runtime finds the descriptor through it (a
    /// derived class without one never answers its base's: the runtime reads the own property).
    /// </summary>
    private IEnumerable<TsClassMember> LinkMembers(
        INamedTypeSymbol type,
        TsClass declaration,
        string exportName
    )
    {
        if (!Links(type) || LinkOverrideOf(type) is not { } overrides)
            return [];

        return
        [
            new TsGetterMember(
                IrToTsRuntimeTypeReferences.GetterName,
                ClassTypeOf(type, declaration.Name, ArgumentOf(type)),
                [new TsReturnStatement(new TsIdentifier(exportName))],
                Static: true,
                Override: overrides
            ),
        ];
    }

    /// <summary>
    /// Whether a reached class is linked to its descriptor, which the compilation decides
    /// (see <see cref="LinkOverrideOf"/> for the class itself): true when the compilation asks
    /// <c>GetType()</c> of a value, when this class was explicitly reached by a runtime question
    /// or <c>[EmitRuntimeType]</c>, or in a program (not a library) for any reached non-exception
    /// class. An unasked <c>[EmitPackage]</c> library class or unasked program exception stays
    /// unlinked.
    /// </summary>
    public bool Links(INamedTypeSymbol type) =>
        LinkOverrideOf(type) is not null && LinksOrRegistersInCompilation(type);

    private bool LinksOrRegistersInCompilation(INamedTypeSymbol type) =>
        RuntimeTypes.AsksRuntimeTypeOfValues
        || RuntimeTypes.Questioned.Contains(RuntimeTypeReachability.KeyOf(type))
        || (!RuntimeTypes.IsLibrary && !RuntimeTypeReachability.IsException(type));

    /// <summary>
    /// Whether the descriptor link of <paramref name="type"/> overrides a base class's link, when
    /// it can carry one: <c>null</c> when it cannot (it is not reached, or a class of a
    /// referenced library is in its base chain, whose link the compilation cannot know),
    /// <c>true</c> when any describable ancestor of this compilation will link (or any base is a
    /// runtime exception or collection), <c>false</c> otherwise.
    /// </summary>
    private bool? LinkOverrideOf(INamedTypeSymbol type)
    {
        var key = type.OriginalDefinition;

        if (_linkOverrides.TryGetValue(key, out var cached))
            return cached;

        var computed = ComputeLinkOverride(key);
        _linkOverrides[key] = computed;

        return computed;
    }

    private bool? ComputeLinkOverride(INamedTypeSymbol type)
    {
        if (!IsReached(type))
            return null;

        var ancestorDeclaresLink = false;

        for (
            var current = NonObjectBaseDefinitionOf(type);
            current is not null;
            current = NonObjectBaseDefinitionOf(current)
        )
        {
            if (IsOfThisCompilation(current))
            {
                if (!RuntimeTypeReachability.IsDescribableClass(current))
                    continue;

                if (!IsReached(current))
                    return null;

                if (LinksOrRegistersInCompilation(current))
                    ancestorDeclaresLink = true;

                continue;
            }

            if (RuntimeTypeReachability.IsLibraryClassWithDescriptor(current))
                return null;

            if (RuntimeTypeReachability.IsRuntimeClassWithDescriptor(current))
                ancestorDeclaresLink = true;
        }

        return ancestorDeclaresLink;
    }

    /// <summary>
    /// <c>function $registerRuntimeTypes() { return [[LibCat, () =&gt; LibCat$runtimeType], …] as const; }</c>:
    /// the referenced library classes a call of <c>GetType()</c> may meet. Consumer classes
    /// derived from library classes register themselves in their own constructors, so this list
    /// never creates an import cycle across app files. A function declaration, so a static
    /// initializer that asks <c>GetType()</c> can call it before the rest of the module has run,
    /// and the one function per file is what the runtime guards.
    /// </summary>
    public TsFunction RegistrationsFunction()
    {
        var entries = RuntimeTypes
            .LibraryClasses.Select(RegistrationOf)
            .OfType<TsExpression>()
            .ToList();

        return new TsFunction(
            RegistrationsFunctionName,
            [],
            ReturnType: null,
            [
                new TsReturnStatement(
                    new TsCastExpression(new TsArrayLiteral(entries), new TsNamedType("const"))
                ),
            ],
            Exported: false
        );
    }

    private TsExpression? RegistrationOf(INamedTypeSymbol type)
    {
        if (ReferenceTo(type) is not IrNamedTypeRef named)
            return null;

        var rawCtor = IrToTsRuntimeTypeReferences.ClassReference(named);

        var ctorExpr = TsConstructorModifier.DeclaredModifierOf(type).IsNonPublic()
            ? new TsCastExpression(rawCtor, new TsNamedType("never"))
            : rawCtor;

        return new TsArrayLiteral([
            ctorExpr,
            Thunk(IrToTsRuntimeTypeReferences.ClassDescriptorOf(named)),
        ]);
    }

    private bool IsOfThisCompilation(INamedTypeSymbol type) =>
        SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, _context.CurrentAssembly);

    /// <summary>The TypeScript name of the runtime class of <paramref name="type"/>.</summary>
    private string RuntimeClassNameOf(INamedTypeSymbol type) =>
        _context.ResolveTsName(type)
        + (_context.ClosedFamilies.IsLowered(type) ? ClosedFamilyLowering.RuntimeClassSuffix : "");

    /// <summary>The interface's exported descriptor literal; <c>null</c> when it is not reached.</summary>
    public TsTopLevel? InterfaceDescriptor(INamedTypeSymbol type, string tsName)
    {
        if (!IsReached(type))
            return null;

        var exportName = $"{tsName}{IrToTsRuntimeTypeReferences.ExportSuffix}";

        var literal = new TsObjectLiteral([
            .. Identity("interface", type),
            new TsObjectProperty(
                "baseInterfaces",
                Thunks(type.AllInterfaces, "a base interface thunk")
            ),
            new TsObjectProperty("plainImplementers", PlainImplementerThunks(type)),
            new TsObjectProperty(
                "test",
                Predicate(
                    SelfType(type, tsName),
                    new TsCallExpression(
                        new TsRuntimeHelperReference("implementsInterface"),
                        [new TsIdentifier(ValueParameter), new TsIdentifier(exportName)]
                    )
                )
            ),
        ]);

        return ExportedDescriptor(exportName, "InterfaceType", SelfType(type, tsName), literal);
    }

    /// <summary>
    /// <summary>
    /// The <c>[PlainObject]</c> implementers' descriptors, as thunks, in the
    /// deterministic order of the reachability phase (OD-8).
    /// </summary>
    private TsArrayLiteral PlainImplementerThunks(INamedTypeSymbol iface) =>
        new([
            .. (
                RuntimeTypes.PlainImplementers.TryGetValue(
                    RuntimeTypeReachability.KeyOf(iface),
                    out var implementers
                )
                    ? implementers
                    : []
            ).Select(key => Thunk(IrToTsRuntimeTypeReferences.LocalExportReference(key))),
        ]);

    /// <summary>
    /// A reached <c>[PlainObject]</c>'s exported descriptor literal (FR-020):
    /// its structural guard is both its <c>guard</c> and its <c>test</c>;
    /// <c>null</c> when it is not reached.
    /// </summary>
    public TsTopLevel? PlainObjectDescriptor(INamedTypeSymbol type, string tsName)
    {
        if (!IsReached(type))
            return null;

        var guard = new TsIdentifier($"is{tsName}");

        var literal = new TsObjectLiteral([
            .. Identity("plainObject", type),
            new TsObjectProperty("guard", guard),
            new TsObjectProperty("test", guard),
        ]);

        return ExportedDescriptor(
            $"{tsName}{IrToTsRuntimeTypeReferences.ExportSuffix}",
            "PlainObjectType",
            SelfType(type, tsName),
            literal
        );
    }

    /// <summary>The enum's exported descriptor literal; <c>null</c> when it is not reached.</summary>
    public TsTopLevel? EnumDescriptor(
        INamedTypeSymbol type,
        IrEnumDeclaration ir,
        IReadOnlyList<TsConstObjectEntry> entries,
        string tsName
    )
    {
        if (!IsReached(type))
            return null;

        var values = entries.Select(entry => entry.Value).ToList();
        var enumType = new TsNamedType(tsName);

        var literal = new TsObjectLiteral([
            .. Identity(ir.Style is IrEnumStyle.String ? "stringEnum" : "enum", type),
            new TsObjectProperty("values", new TsArrayLiteral(values)),
            new TsObjectProperty(
                "names",
                new TsArrayLiteral([
                    .. ir.Members.Select(member => new TsStringLiteral(member.Name)),
                ])
            ),
            new TsObjectProperty("isFlags", BooleanLiteral(ir.IsFlags)),
            .. UnderlyingProperty(type),
            .. OrdinalsProperty(type, ir),
            new TsObjectProperty("default", Thunk(EnumDefaultValue(type, ir, entries, enumType))),
            new TsObjectProperty(
                "test",
                Predicate(
                    enumType,
                    IrToTsEnumValueTest.Of(new TsIdentifier(ValueParameter), EnumRef(type))
                )
            ),
        ]);

        return ExportedDescriptor(
            $"{tsName}{IrToTsRuntimeTypeReferences.ExportSuffix}",
            "EnumType",
            enumType,
            literal
        );
    }

    private bool IsReached(INamedTypeSymbol type) =>
        RuntimeTypes.Reaches(RuntimeTypeReachability.KeyOf(type));

    /// <summary>
    /// A declaration of the file named like the descriptor's export would collide with it,
    /// whatever order the file declares them in: <c>MS0001</c>, and the class keeps no
    /// descriptor (its other statics stay).
    /// </summary>
    private bool ReportsExportClash(
        INamedTypeSymbol type,
        string exportName,
        IReadOnlyList<TsTopLevel> sink,
        bool checkFileDeclaredNames = true
    )
    {
        if (!HasExportClash(exportName, sink, checkFileDeclaredNames))
            return false;

        Report(
            type,
            $"a module declaration is named '{exportName}', the name the descriptor uses "
                + "(spec 011 FR-018). Rename it with [Name(\"...\")]."
        );

        return true;
    }

    private void ReportHelperClash(INamedTypeSymbol type, string helperName, string guardKind) =>
        _context.ReportDiagnostic(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Error,
                DiagnosticCodes.UnsupportedFeature,
                $"The synthetic {guardKind} variable '{helperName}' of '{type.ToDisplayString()}' cannot be "
                    + "emitted: a module declaration is named the same (spec 011 FR-018). Rename it "
                    + "with [Name(\"...\")].",
                type.Locations.FirstOrDefault()
            )
        );

    private void ReportStaticClash(INamedTypeSymbol type, string name) =>
        Report(
            type,
            $"a static member of '{type.Name}' is emitted as '{name}', the name the compiler "
                + "gives a static of the class (spec 011 FR-018). Rename it with [Name(\"...\")]."
        );

    private void Report(INamedTypeSymbol type, string reason) =>
        _context.ReportDiagnostic(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Error,
                DiagnosticCodes.UnsupportedFeature,
                $"The runtime type descriptor of '{type.ToDisplayString()}' cannot be emitted: {reason}",
                type.Locations.FirstOrDefault()
            )
        );

    private TsObjectLiteral ClassLiteral(
        INamedTypeSymbol type,
        TsClass declaration,
        string selfName
    )
    {
        var self = new TsIdentifier(selfName);
        var selfType = SelfType(type, declaration.Name, ArgumentOf(type));
        var slot = _context.ReifiedTypeAnalysis.TypeArgumentSlotOf(type);

        return new TsObjectLiteral([
            .. Identity("class", type),
            new TsObjectProperty("ctor", ConstructorReference(self, declaration), Getter: true),
            .. BaseThunk(type),
            new TsObjectProperty("interfaces", Thunks(type.AllInterfaces, "an interface thunk")),
            new TsObjectProperty(
                "typeParameters",
                new TsArrayLiteral([
                    .. GenericContainers
                        .DeclaredTypeParametersOf(type)
                        .Select(parameter => new TsStringLiteral(parameter.Name)),
                ])
            ),
            .. ContainerArityProperty(type),
            .. (
                slot is not null
                    ? [new TsObjectProperty("slot", new TsStringLiteral(slot))]
                    : Array.Empty<TsObjectProperty>()
            ),
            new TsObjectProperty("isAbstract", BooleanLiteral(type.IsAbstract)),
            new TsObjectProperty("isValueType", BooleanLiteral(type.IsValueType)),
            .. Default(type, self),
            .. Create(type, self, slot),
            new TsObjectProperty(
                "test",
                Predicate(
                    selfType,
                    IrToTsRuntimeTestBridge.InstanceofTest(new TsIdentifier(ValueParameter), self)
                )
            ),
        ]);
    }

    /// <summary>
    /// <c>base: () =&gt; Base$runtimeType</c> when the base has a descriptor: the class extends
    /// a reached class of this compilation, a public class of a library or a runtime exception
    /// (whose descriptor is its own static getter).
    /// </summary>
    private IEnumerable<TsObjectProperty> BaseThunk(INamedTypeSymbol type)
    {
        if (BaseDescriptorOf(type) is not { } descriptor)
            return [];

        return [new TsObjectProperty("base", Thunk(descriptor))];
    }

    private TsExpression? BaseDescriptorOf(INamedTypeSymbol type)
    {
        if (
            type.BaseType is not { SpecialType: not SpecialType.System_Object } baseType
            || HasCollectionBase(type)
            || ReferenceTo(baseType) is not IrNamedTypeRef named
        )
            return null;

        if (BclExceptionClasses.IsBclException(named))
            return IrToTsRuntimeTypeReferences.Of(
                named,
                "a base class thunk",
                RuntimeTypes,
                TsTypeParameterScope.Empty
            );

        var hasDescriptor = IsOfThisCompilation(baseType)
            ? IsReached(baseType)
            : RuntimeTypeReachability.IsLibraryClassWithDescriptor(baseType.OriginalDefinition);

        return hasDescriptor ? IrToTsRuntimeTypeReferences.ClassDescriptorOf(named) : null;
    }

    private IEnumerable<TsObjectProperty> Default(INamedTypeSymbol type, TsExpression self) =>
        type.IsValueType ? [StructZeroValueProperty("default", type, self)] : [];

    /// <summary>
    /// The descriptor's <paramref name="name"/> property for a struct: its
    /// <c>$default</c> factory, which takes the descriptor's type arguments when the
    /// struct's zero value reads them or the struct is slot-reified (#851).
    /// </summary>
    private TsObjectProperty StructZeroValueProperty(
        string name,
        INamedTypeSymbol type,
        TsExpression self
    ) =>
        _context.ReifiedTypeAnalysis.ZeroValueTakesTypeArguments(type)
            ? new TsObjectProperty(name, StructZeroValueFactoryLambda(type, self))
            : new TsObjectProperty(
                name,
                Thunk(new TsCallExpression(new TsPropertyAccess(self, "$default"), []))
            );

    /// <summary>
    /// <c>create: () =&gt; new X()</c> (or <c>(typeArguments) =&gt; new X(typeArguments as ...)</c>
    /// when <paramref name="slot"/> is present) for a concrete class with a public
    /// parameterless constructor (declared or implicit), and the zero-value factory for
    /// a struct (<see cref="StructZeroValueProperty"/>).
    /// </summary>
    private IEnumerable<TsObjectProperty> Create(
        INamedTypeSymbol type,
        TsExpression self,
        string? slot
    )
    {
        var hasExplicitPublicParameterlessCtor = type.InstanceConstructors.Any(constructor =>
            constructor
                is {
                    IsImplicitlyDeclared: false,
                    Parameters.Length: 0,
                    DeclaredAccessibility: Accessibility.Public,
                }
        );

        if (type.IsValueType && !hasExplicitPublicParameterlessCtor)
            return [StructZeroValueProperty("create", type, self)];

        var creatable =
            type.TypeParameters.Length > 0
                ? _context.ReifiedTypeAnalysis.HasParameterlessCtor(type)
                : !type.IsAbstract
                    && type.InstanceConstructors.Any(constructor =>
                        constructor
                            is { Parameters.Length: 0, DeclaredAccessibility: Accessibility.Public }
                    );

        if (!creatable)
            return [];

        if (slot is null)
            return [new TsObjectProperty("create", Thunk(new TsNewExpression(self, [])))];

        var forwarded = ConstructorTypeArgsExpression(type);
        var args = new List<TsExpression>();

        if (DispatchedParameterlessSelector(type) is { } selector)
            args.Add(new TsPropertyAccess(self, selector));

        args.Add(forwarded);

        return
        [
            new TsObjectProperty(
                "create",
                new TsArrowFunction(
                    [new TsParameter(DescriptorTypeArgumentsName, null)],
                    [new TsReturnStatement(new TsNewExpression(self, args))]
                )
            ),
        ];
    }

    private TsArrowFunction StructZeroValueFactoryLambda(
        INamedTypeSymbol type,
        TsExpression self
    ) =>
        new(
            [new TsParameter(DescriptorTypeArgumentsName, null)],
            [
                new TsReturnStatement(
                    new TsCallExpression(
                        new TsPropertyAccess(self, "$default"),
                        [ZeroValueTypeArgsExpression(type)]
                    )
                ),
            ]
        );

    /// <summary>
    /// The descriptor's type arguments as the struct's <c>$default</c> takes them: a
    /// struct nested in generic types takes its containers' ahead of its own (#911),
    /// and so does its descriptor (#915).
    /// </summary>
    private TsCastExpression ZeroValueTypeArgsExpression(INamedTypeSymbol type) =>
        TypeArgsCastExpression(
            type,
            new TsIdentifier(DescriptorTypeArgumentsName),
            GenericContainers.DeclaredTypeParametersOf(type)
        );

    /// <summary>
    /// The descriptor's type arguments as the class's constructor takes them: its own,
    /// past those of the generic types it is nested in (#915), which its slot does not
    /// hold.
    /// </summary>
    private TsCastExpression ConstructorTypeArgsExpression(INamedTypeSymbol type) =>
        TypeArgsCastExpression(
            type,
            IrToTsRuntimeTypeReferences.OwnTypeArgumentsOf(
                new TsIdentifier(DescriptorTypeArgumentsName),
                GenericContainers.ContainerArityOf(type)
            ),
            type.TypeParameters
        );

    private TsCastExpression TypeArgsCastExpression(INamedTypeSymbol type) =>
        TypeArgsCastExpression(
            type,
            new TsIdentifier(DescriptorTypeArgumentsName),
            type.TypeParameters
        );

    private TsCastExpression TypeArgsCastExpression(
        INamedTypeSymbol type,
        TsExpression typeArguments,
        IReadOnlyList<ITypeParameterSymbol> typeParameters
    )
    {
        var runtimeTypeTuple = new TsTupleType(
            [
                .. typeParameters.Select(parameter =>
                    (TsType)
                        new TsNamedType(
                            "RuntimeType",
                            [OpenTypeArgument(parameter, ArgumentOf(type))],
                            RuntimeHelperBinding: "RuntimeType"
                        )
                ),
            ],
            IsReadonly: true
        );

        return new TsCastExpression(
            typeArguments,
            new TsUnionType([runtimeTypeTuple, new TsNamedType("undefined")])
        );
    }

    /// <summary>
    /// The descriptors of <paramref name="interfaces"/> that exist: the reached
    /// interfaces of this compilation, those of referenced libraries and those
    /// the runtime declares, as thunks, deduplicated, in declaration order.
    /// </summary>
    private TsArrayLiteral Thunks(IEnumerable<INamedTypeSymbol> interfaces, string site) =>
        new([
            .. interfaces
                .Distinct<INamedTypeSymbol>(SymbolEqualityComparer.Default)
                .Where(HasDescriptor)
                .Select(iface => InterfaceListEntryOf(iface, site))
                .OfType<TsExpression>()
                .Select(Thunk),
        ]);

    private bool HasDescriptor(INamedTypeSymbol iface) =>
        SymbolEqualityComparer.Default.Equals(iface.ContainingAssembly, _context.CurrentAssembly)
            ? IsReached(iface)
            : (
                iface.ContainingAssembly.HasTranspileAssembly()
                && RuntimeTypeReachability.IsPublic(iface)
            ) || IsRuntimeDeclared(iface);

    /// <summary>An interface the runtime declares with its descriptor (FR-111).</summary>
    private bool IsRuntimeDeclared(INamedTypeSymbol iface) =>
        ReferenceTo(iface) is IrNamedTypeRef { Semantics.IsRuntimeDeclared: true };

    private TsExpression? InterfaceListEntryOf(INamedTypeSymbol type, string site) =>
        IrToTsRuntimeTypeReferences.Of(
            ReferenceTo(type),
            site,
            RuntimeTypes,
            TsTypeParameterScope.Empty
        )
            is { } descriptor
            ? IrToTsRuntimeTypeReferences.WithoutClosedTypes(descriptor)
            : null;

    private IrTypeRef ReferenceTo(INamedTypeSymbol type) =>
        IrTypeRefMapper.Map(
            type.OriginalDefinition,
            _context.OriginResolver,
            TargetLanguage.TypeScript
        );

    /// <summary>The reference to an enum the value test of its literal reads.</summary>
    private IrNamedTypeRef EnumRef(INamedTypeSymbol type) =>
        ReferenceTo(type) as IrNamedTypeRef
        ?? throw new InvalidOperationException($"Enum '{type}' maps to no named type.");

    private TsType ClassTypeOf(
        INamedTypeSymbol type,
        string tsName,
        string typeArgument = "unknown"
    ) => RuntimeTypeNamed("ClassType", SelfType(type, tsName, typeArgument));

    /// <summary>
    /// The fallback for a class descriptor's open type arguments: unconstrained
    /// parameters use <c>unknown</c>; mapped constraints otherwise take precedence.
    /// The runtime class of a closed family always uses <c>any</c> when lowered
    /// to a union (spec 010 FR-C5). Its <c>with</c> names the union, and
    /// <c>Tree&lt;unknown&gt;</c> drops a fixed-instantiation case
    /// (<c>[unknown] extends [number] ? IntLeaf : never</c>), so the case's static
    /// side would no longer extend the root's (TS2417); <c>[any]</c> keeps it.
    /// </summary>
    private string ArgumentOf(INamedTypeSymbol type) =>
        _context.ClosedFamilies.IsLowered(type) ? "any" : "unknown";

    /// <summary>
    /// The described type, with each parameter's mapped TypeScript constraint,
    /// or <c>unknown</c> when unconstrained — generic containers' parameters
    /// included, which a nested type declares too (#436): a
    /// static getter cannot name the class's own type parameters (TS2302), and the
    /// descriptor describes the open definition. Closed-family parameters and
    /// parameters bounded over type parameters use <c>any</c> instead:
    /// <c>unknown</c> does not satisfy that
    /// bound (TS2344 on <c>Component&lt;unknown&gt;</c> for
    /// <c>Component&lt;TSelf extends Component&lt;TSelf&gt;&gt;</c>).
    /// </summary>
    private TsNamedType SelfType(
        INamedTypeSymbol type,
        string tsName,
        string typeArgument = "unknown"
    )
    {
        var typeParameters = GenericContainers
            .TypeParametersOf(type)
            .Concat(type.TypeParameters)
            .ToList();

        return typeParameters.Count == 0
            ? new TsNamedType(tsName)
            : new TsNamedType(
                tsName,
                [.. typeParameters.Select(parameter => OpenTypeArgument(parameter, typeArgument))]
            );
    }

    /// <summary>
    /// The descriptor's erased argument, using the declaration's context-aware
    /// constraint mapper for both its self type and forwarded descriptor tuple (#842).
    /// </summary>
    private TsType OpenTypeArgument(ITypeParameterSymbol parameter, string fallback)
    {
        if (fallback == "any" || HasTypeParameterBound(parameter))
            return new TsNamedType("any");

        var declaration = IrTypeParameterExtractor.Extract(
            parameter,
            _context.OriginResolver,
            TargetLanguage.TypeScript
        );

        var constraint = IrToTsTypeParameterMapper.ConstraintOf(declaration, _context.BclOverrides);

        return constraint ?? new TsNamedType(fallback);
    }

    /// <summary>Whether a constraint names a type parameter, so no fixed argument satisfies it.</summary>
    private static bool HasTypeParameterBound(ITypeParameterSymbol parameter) =>
        parameter.ConstraintTypes.Any(MentionsTypeParameter);

    private static bool MentionsTypeParameter(ITypeSymbol type) =>
        type switch
        {
            ITypeParameterSymbol => true,
            IArrayTypeSymbol array => MentionsTypeParameter(array.ElementType),
            INamedTypeSymbol named => named.TypeArguments.Any(MentionsTypeParameter),
            _ => false,
        };

    /// <summary><c>(v: unknown): v is X =&gt; test</c>.</summary>
    private static TsArrowFunction Predicate(TsType described, TsExpression test) =>
        new(
            [new TsParameter(ValueParameter, new TsNamedType("unknown"))],
            [new TsReturnStatement(test)]
        )
        {
            ReturnType = new TsTypePredicateType(ValueParameter, described),
        };

    private static TsArrowFunction Thunk(TsExpression value) =>
        new([], [new TsReturnStatement(value)]);

    private static TsLiteral BooleanLiteral(bool value) => new(value ? "true" : "false");

    private static List<TsTopLevel> ClashScopeOf(
        GroupDecorationContext decoration,
        List<TsTopLevel> container,
        PendingClassDecoration target
    ) => target.NamespacePath.Count == 0 ? decoration.FileStatements : container;

    private static string PrefixOf(PendingClassDecoration target, TsClass declaration) =>
        target.NamespacePath.Count == 0
            ? declaration.Name
            : string.Join(ModuleLocalNaming.Separator, [.. target.NamespacePath, declaration.Name]);

    private static List<TsClassMember> LeadingMembers(
        string? classRefName,
        List<TsClassMember> statics
    ) => classRefName is not null ? [StaticClassRefBlock(classRefName), .. statics] : statics;

    private static TsTopLevelStatement RegisteredFlagDeclaration(string registeredFlagName) =>
        new(new TsVariableDeclaration(registeredFlagName, new TsLiteral("false"), Const: false));

    private static TsTopLevelStatement ClassRefDeclaration(
        string classRefName,
        string declarationName,
        IReadOnlyList<string> namespacePath
    )
    {
        var typeQueryTarget =
            namespacePath.Count == 0
                ? declarationName
                : string.Join(".", [.. namespacePath, declarationName]);

        return new TsTopLevelStatement(
            new TsVariableDeclaration(
                classRefName,
                Initializer: null,
                Const: false,
                Type: new TsTypeQuery(typeQueryTarget),
                DefinitelyAssigned: true
            )
        );
    }

    private static bool HasStaticCodeInitializer(TsClass declaration) =>
        declaration.Members.Any(member =>
            member
                is TsFieldMember
                {
                    Static: true,
                    Initializer: { } init,
                    Type: not TsUniqueSymbolType,
                }
            && MayRunCodeDuringClassInit(init, declaration, allowSelfNew: true)
        );

    private static bool MayRunCodeDuringClassInit(
        TsExpression expression,
        TsClass declaration,
        bool allowSelfNew
    ) =>
        expression switch
        {
            TsLiteral
            or TsStringLiteral
            or TsIdentifier
            or TsRuntimeHelperReference
            or TsPackageFunctionReference
            or TsAliasedReference
            or TsArrayHole
            or TsArrowFunction
            or TsNamedFunctionExpression => false,
            TsUnaryExpression unary => MayRunCodeDuringClassInit(
                unary.Operand,
                declaration,
                allowSelfNew
            ),
            TsBinaryExpression binary when !IsAssignmentOperator(binary.Operator) =>
                MayRunCodeDuringClassInit(binary.Left, declaration, allowSelfNew)
                    || MayRunCodeDuringClassInit(binary.Right, declaration, allowSelfNew),
            TsParenthesized parenthesized => MayRunCodeDuringClassInit(
                parenthesized.Expression,
                declaration,
                allowSelfNew
            ),
            TsCastExpression cast => MayRunCodeDuringClassInit(
                cast.Expression,
                declaration,
                allowSelfNew
            ),
            TsArrayLiteral array => array.Elements.Any(element =>
                MayRunCodeDuringClassInit(element, declaration, allowSelfNew)
            ),
            TsObjectLiteral obj => obj.Properties.Any(prop =>
                MayRunCodeDuringClassInit(prop.Value, declaration, allowSelfNew)
            ),
            TsNewExpression selfNew
                when allowSelfNew && IsPureSelfConstruction(selfNew, declaration) => false,
            _ => true,
        };

    private static bool IsPureSelfConstruction(TsNewExpression expression, TsClass declaration) =>
        expression.Callee is TsIdentifier { Name: var callee }
        && callee == declaration.Name
        && !expression.Arguments.Any(arg =>
            MayRunCodeDuringClassInit(arg, declaration, allowSelfNew: true)
        )
        && IsPureFieldAssignmentConstructor(declaration);

    private static bool IsPureFieldAssignmentConstructor(TsClass declaration) =>
        declaration.Extends is null
        && declaration.Members.All(member =>
            member is not TsFieldMember { Static: false, Initializer: { } init }
            || !MayRunCodeDuringClassInit(init, declaration, allowSelfNew: false)
        )
        && (
            declaration.Constructor is not { } ctor
            || ctor.Body.All(statement => IsPureConstructorStatement(statement, declaration))
        );

    private static bool IsPureConstructorStatement(TsStatement statement, TsClass declaration) =>
        statement
            is TsExpressionStatement
            {
                Expression: TsBinaryExpression
                {
                    Left: TsPropertyAccess
                    {
                        Object: TsIdentifier { Name: "this" },
                        Property: var property,
                    },
                    Operator: "=",
                    Right: var rhs,
                }
            }
        && !HasInstanceSetter(declaration, property)
        && !MayRunCodeDuringClassInit(rhs, declaration, allowSelfNew: false);

    private static bool HasInstanceSetter(TsClass declaration, string property) =>
        declaration.Members.Any(member =>
            member is TsSetterMember { Static: false, Name: var name } && name == property
        );

    private static bool IsAssignmentOperator(string op) =>
        op.EndsWith("=", StringComparison.Ordinal)
        && op is not ("==" or "===" or "!=" or "!==" or "<=" or ">=");

    private static TsStaticBlockMember StaticClassRefBlock(string classRefName) =>
        new([
            new TsExpressionStatement(
                new TsBinaryExpression(
                    new TsIdentifier(classRefName),
                    "=",
                    new TsIdentifier("this")
                )
            ),
        ]);

    private static TsConstructor? UpdatedConstructor(
        TsClass declaration,
        string exportName,
        bool needsSelfRegistration,
        string? registeredFlagName
    )
    {
        if (!needsSelfRegistration)
        {
            return declaration.Constructor;
        }

        var registrationStatement = BuildRegistrationStatement(
            declaration,
            exportName,
            registeredFlagName
        );

        if (declaration.Constructor is { } existing)
        {
            return existing with { Body = [registrationStatement, .. existing.Body] };
        }

        if (declaration.Extends is not null)
        {
            return new TsConstructor(
                [],
                [
                    registrationStatement,
                    new TsExpressionStatement(new TsCallExpression(new TsIdentifier("super"), [])),
                ]
            );
        }

        return new TsConstructor([], [registrationStatement]);
    }

    private static TsStatement BuildRegistrationStatement(
        TsClass declaration,
        string exportName,
        string? registeredFlagName
    )
    {
        // Inside the constructor body, the class name resolves to its inner lexical binding,
        // so it is initialized even during the class's own static field initializers and is
        // valid before super().
        var ctorRef = ConstructorReference(new TsIdentifier(declaration.Name), declaration);

        var registerCall = new TsExpressionStatement(
            new TsCallExpression(
                new TsRuntimeHelperReference("registerRuntimeType"),
                [ctorRef, Thunk(new TsIdentifier(exportName))]
            )
        );

        return registeredFlagName is null
            ? registerCall
            : new TsIfStatement(
                new TsUnaryExpression("!", new TsIdentifier(registeredFlagName)),
                [
                    new TsExpressionStatement(
                        new TsBinaryExpression(
                            new TsIdentifier(registeredFlagName),
                            "=",
                            new TsLiteral("true")
                        )
                    ),
                    registerCall,
                ]
            );
    }

    private static INamedTypeSymbol? NonObjectBaseDefinitionOf(INamedTypeSymbol type) =>
        type.BaseType is { SpecialType: not SpecialType.System_Object } baseType
            ? baseType.OriginalDefinition
            : null;

    /// <summary>
    /// <c>underlying: "Byte"</c>: the C# underlying type <c>Enum.Parse</c> /
    /// <c>ToObject</c> work in (FR-024), omitted for <c>Int32</c>.
    /// </summary>
    private static IEnumerable<TsObjectProperty> UnderlyingProperty(INamedTypeSymbol type) =>
        type.EnumUnderlyingType?.SpecialType switch
        {
            null or SpecialType.System_Int32 => [],
            var special =>
            [
                new TsObjectProperty(
                    "underlying",
                    new TsStringLiteral(special.Value.ToString()["System_".Length..])
                ),
            ],
        };

    /// <summary>
    /// <c>ordinals: [0, 5]</c>: a <c>[StringEnum]</c>'s members' C# values, which
    /// <c>Enum.ToObject</c> and a numeric <c>Enum.Parse</c> map through; omitted
    /// when they are the members' positions.
    /// </summary>
    private static IEnumerable<TsObjectProperty> OrdinalsProperty(
        INamedTypeSymbol type,
        IrEnumDeclaration ir
    )
    {
        if (ir.Style is not IrEnumStyle.String)
            return [];

        var ordinals = ir
            .Members.Select(member =>
                type.GetMembers(member.Name).OfType<IFieldSymbol>().FirstOrDefault()?.ConstantValue
            )
            .Select(value => Convert.ToInt64(value, CultureInfo.InvariantCulture))
            .ToList();

        if (ordinals.Select((ordinal, index) => ordinal == index).All(isPosition => isPosition))
            return [];

        return
        [
            new TsObjectProperty(
                "ordinals",
                new TsArrayLiteral([
                    .. ordinals.Select(ordinal =>
                        (TsExpression)new TsLiteral(ordinal.ToString(CultureInfo.InvariantCulture))
                    ),
                ])
            ),
        ];
    }

    private static bool HasExportClash(
        string exportName,
        IReadOnlyList<TsTopLevel> sink,
        bool checkFileDeclaredNames = true
    ) =>
        (checkFileDeclaredNames && FileDeclaredNames?.Contains(exportName) is true)
        || sink.Any(statement => DeclaredNameOf(statement) == exportName);

    private static bool HasHelperClash(
        string helperName,
        IReadOnlyList<TsTopLevel> fileStatements,
        IReadOnlyList<TsTopLevel> clashScope
    ) =>
        FileDeclaredNames?.Contains(helperName) is true
        || fileStatements.Any(statement => DeclaredNameOf(statement) == helperName)
        || clashScope.Any(statement => DeclaredNameOf(statement) == helperName);

    /// <summary>The name of a static member (an instance member of the same name never clashes).</summary>
    private static string? StaticMemberNameOf(TsClassMember member) =>
        member switch
        {
            TsGetterMember { Static: true } getter => getter.Name,
            TsSetterMember { Static: true } setter => setter.Name,
            TsFieldMember { Static: true } field => field.Name,
            TsMethodMember { Static: true } method => method.Name,
            _ => null,
        };

    private static string? DeclaredNameOf(TsTopLevel statement) =>
        statement switch
        {
            TsClass declaration => declaration.Name,
            TsFunction function => function.Name,
            TsConstObject constObject => constObject.Name,
            TsTopLevelStatement { Inner: TsVariableDeclaration variable } => variable.Name,
            _ => null,
        };

    /// <summary>
    /// The class as the descriptor's <c>ctor</c>. The slot is typed as a public
    /// constructor, which a class whose only constructor is private or protected cannot
    /// satisfy (TS2322), so that class is asserted with a type-only <c>as never</c>
    /// (#827): no wrapper, no run-time cost, constructor visibility unchanged. A narrower
    /// assertion (<c>as ClassType&lt;X&gt;["ctor"]</c>) fails with TS2352, hence <c>never</c>.
    /// </summary>
    private static TsExpression ConstructorReference(TsIdentifier self, TsClass declaration) =>
        declaration.Constructor?.Accessibility.IsNonPublic() is true
            ? new TsCastExpression(self, new TsNamedType("never"))
            : self;

    /// <summary>
    /// <c>containerArity</c> for a class nested in generic types: the count of their
    /// type parameters, which its descriptor takes ahead of its own (#915).
    /// </summary>
    private static IEnumerable<TsObjectProperty> ContainerArityProperty(INamedTypeSymbol type)
    {
        var containerArity = GenericContainers.ContainerArityOf(type);

        if (containerArity > 0)
            yield return new TsObjectProperty(
                "containerArity",
                new TsLiteral(containerArity.ToString(CultureInfo.InvariantCulture))
            );
    }

    private static bool HasCollectionBase(INamedTypeSymbol type) =>
        type.BaseType is { } baseType
        && RuntimeCollections.KindOfClrName(
            $"{baseType.ContainingNamespace}.{baseType.MetadataName}"
        )
            is not null;

    private static TsExpression EnumDefaultValue(
        INamedTypeSymbol type,
        IrEnumDeclaration ir,
        IReadOnlyList<TsConstObjectEntry> entries,
        TsType enumType
    )
    {
        if (ir.Style is IrEnumStyle.String)
        {
            return entries.Count > 0
                ? entries[0].Value
                : new TsCastExpression(new TsLiteral("null"), enumType);
        }

        var isBigInt =
            type.EnumUnderlyingType?.SpecialType
            is SpecialType.System_Int64
                or SpecialType.System_UInt64;

        var zero = new TsLiteral(isBigInt ? "0n" : "0");

        var hasZeroMember =
            !ir.IsFlags
            && ir.Members.Any(member =>
                member.Value is not null
                && Convert.ToDecimal(member.Value, CultureInfo.InvariantCulture) == 0m
            );

        return hasZeroMember ? zero : new TsCastExpression(zero, enumType);
    }

    private static string? DispatchedParameterlessSelector(INamedTypeSymbol type)
    {
        if (!IrConstructorExtractor.IsDispatchedSet(type))
            return null;

        var claims = TsOverloadCallSites.Claims?.For(type);

        if (claims is null)
            return null;

        var ctors = IrConstructorExtractor.AllExplicitConstructors(type);

        for (var i = 0; i < ctors.Count; i++)
        {
            if (ctors[i].Parameters.IsEmpty)
                return claims.ConstructorNamesOf(i)?.Selector;
        }

        return null;
    }

    private static IEnumerable<TsObjectProperty> Identity(string kind, INamedTypeSymbol type) =>
        [
            new("kind", new TsStringLiteral(kind)),
            new("name", new TsStringLiteral(type.MetadataName)),
            new("fullName", new TsStringLiteral(FullNameOf(type))),
            new("namespace", new TsStringLiteral(NamespaceOf(type))),
        ];

    /// <summary>The .NET <c>Type.FullName</c> of a definition: <c>Ns.Outer+Inner`1</c>.</summary>
    private static string FullNameOf(INamedTypeSymbol type)
    {
        var name = type.ContainingType is { } container
            ? $"{FullNameOf(container)}+{type.MetadataName}"
            : type.MetadataName;

        var ns = NamespaceOf(type);

        return type.ContainingType is null && ns.Length > 0 ? $"{ns}.{name}" : name;
    }

    private static string NamespaceOf(INamedTypeSymbol type) =>
        type.ContainingNamespace is { IsGlobalNamespace: false } ns ? ns.ToDisplayString() : "";

    private static TsTopLevel ExportedDescriptor(
        string name,
        string descriptorType,
        TsType describedType,
        TsObjectLiteral literal,
        bool exported = true
    ) =>
        new TsTopLevelStatement(
            new TsVariableDeclaration(
                name,
                literal,
                Const: true,
                Exported: exported,
                Type: RuntimeTypeNamed(descriptorType, describedType)
            )
        );

    private static TsNamedType RuntimeTypeNamed(string name, TsType describedType) =>
        new(name, [describedType], RuntimeHelperBinding: name);

    private sealed record ClassDecorationPlan(
        INamedTypeSymbol Type,
        string ExportName,
        bool Describes,
        string? ClassRefName,
        bool NeedsSelfRegistration,
        string? RegisteredFlagName
    );
}

internal sealed record GroupDecorationContext(
    List<TsTopLevel> FileStatements,
    List<TsTopLevel> SyntheticDeclarations
);

/// <summary>
/// A class emitted during <c>TypeTransformer.TransformGroup</c> whose runtime type
/// metadata, descriptor export and TDZ guard are applied once every class in the group
/// has been built.
/// </summary>
internal sealed record PendingClassDecoration(
    INamedTypeSymbol Type,
    string ClassName,
    IReadOnlyList<string> NamespacePath
);
