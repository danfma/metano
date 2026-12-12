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
/// FR-019, FR-049), a TypeScript projection of its declaration data — there is
/// no descriptor in the IR. Every shape is a data literal that imports nothing
/// from <c>metano-runtime</c> but an interface's <c>implementsInterface</c>,
/// and every cross-module reference in it is a thunk, so a module loads in any
/// order and an unused descriptor bundles to nothing:
/// <list type="bullet">
///   <item>a class, record or struct gets a lazily memoized static getter,
///   <c>static get $runtimeType(): ClassType&lt;X&gt; { return (X$rt ??= { … }); }</c>,
///   with its memo a module-level <c>let</c> (hoisted out of a nested type's
///   namespace) and <c>static override get</c> when its base has a getter;</item>
///   <item>an interface gets <c>export const IFoo$runtimeType: InterfaceType&lt;IFoo&gt;</c>
///   after its declaration;</item>
///   <item>an enum gets <c>export const E$runtimeType: EnumType&lt;E&gt;</c> after
///   its <c>as const</c> object, whose <c>test</c> is the enum's value test
///   (<see cref="IrToTsEnumValueTest"/>), the one every other enum test
///   renders.</item>
/// </list>
/// </summary>
internal sealed class RuntimeTypeEmitter(TypeScriptTransformContext context)
{
    private const string ValueParameter = "v";

    /// <summary>The parameter a descriptor's <c>default</c> and <c>create</c> take.</summary>
    private const string DescriptorTypeArgumentsName = "typeArguments";

    private readonly TypeScriptTransformContext _context = context;

    private RuntimeTypeReachabilityResult RuntimeTypes => _context.RuntimeTypes;

    /// <summary>
    /// Adds the getter and its memo to the class <paramref name="type"/> emitted
    /// into <paramref name="sink"/> from <paramref name="start"/>, when the class
    /// is reached. A nested class hoists its memo into
    /// <paramref name="moduleLocal"/>, so it stays at module scope.
    /// </summary>
    public void DecorateClass(
        INamedTypeSymbol type,
        List<TsTopLevel> sink,
        int start,
        ModuleLocalDeclarations? moduleLocal
    )
    {
        if (!IsReached(type))
            return;

        var index = sink.FindIndex(start, statement => statement is TsClass);

        if (index < 0 || sink[index] is not TsClass declaration)
            return;

        if (ReportsNameClash(type, declaration, sink))
            return;

        var memoName = MemoNameOf(type);
        var memo = MemoDeclaration(memoName, ClassTypeOf(type, declaration.Name, ArgumentOf(type)));

        sink[index] = declaration with
        {
            Members = [Getter(type, declaration, memoName), .. declaration.Members],
        };

        if (moduleLocal is null)
            sink.Insert(index, memo);
        else
            moduleLocal.Hoist(memo);
    }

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
    /// A user static the output names <c>$runtimeType</c> (through <c>[Name]</c>),
    /// or a module declaration named like the memo, would collide with the
    /// descriptor: <c>MS0001</c>, and the class keeps no getter.
    /// </summary>
    private bool ReportsNameClash(
        INamedTypeSymbol type,
        TsClass declaration,
        IReadOnlyList<TsTopLevel> sink
    )
    {
        var memoName = MemoNameOf(type);

        var clash =
            declaration.Members.Any(member =>
                MemberNameOf(member) == IrToTsRuntimeTypeReferences.GetterName
            )
                ? $"a static member of '{type.Name}' is emitted as "
                    + $"'{IrToTsRuntimeTypeReferences.GetterName}'"
            : sink.Any(statement => DeclaredNameOf(statement) == memoName)
                ? $"a module declaration is named '{memoName}'"
            : null;

        if (clash is null)
            return false;

        _context.ReportDiagnostic(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Error,
                DiagnosticCodes.UnsupportedFeature,
                $"The runtime type descriptor of '{type.ToDisplayString()}' cannot be emitted: "
                    + $"{clash}, the name the descriptor uses (spec 011 FR-018). Rename it with "
                    + "[Name(\"...\")].",
                type.Locations.FirstOrDefault()
            )
        );

        return true;
    }

    private static string? MemberNameOf(TsClassMember member) =>
        member switch
        {
            TsGetterMember getter => getter.Name,
            TsFieldMember field => field.Name,
            TsMethodMember method => method.Name,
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

    private TsGetterMember Getter(INamedTypeSymbol type, TsClass declaration, string memoName)
    {
        var classType = ClassTypeOf(type, declaration.Name, ArgumentOf(type));
        var literal = ClassLiteral(type, declaration);

        return new TsGetterMember(
            IrToTsRuntimeTypeReferences.GetterName,
            classType,
            [
                new TsReturnStatement(
                    new TsParenthesized(
                        new TsBinaryExpression(new TsIdentifier(memoName), "??=", literal)
                    )
                ),
            ],
            Static: true,
            Override: RuntimeTypes.OverridingGetters.Contains(RuntimeTypeReachability.KeyOf(type))
        );
    }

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

    private TsObjectLiteral ClassLiteral(INamedTypeSymbol type, TsClass declaration)
    {
        var self = new TsIdentifier(declaration.Name);
        var selfType = SelfType(type, declaration.Name, ArgumentOf(type));
        var slot = _context.ReifiedTypeAnalysis.TypeArgumentSlotOf(type);

        return new TsObjectLiteral([
            .. Identity("class", type),
            new TsObjectProperty("ctor", ConstructorReference(self, declaration)),
            .. BaseThunk(type, declaration),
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
    /// <c>containerArity</c> for a class nested in generic types: the count of their
    /// type parameters, which its descriptor takes ahead of its own (#915).
    /// </summary>
    private static IEnumerable<TsObjectProperty> ContainerArityProperty(INamedTypeSymbol type)
    {
        var containerTypeParameterCount = GenericContainers.TypeParametersOf(type).Count;

        if (containerTypeParameterCount > 0)
            yield return new TsObjectProperty(
                "containerArity",
                new TsLiteral(containerTypeParameterCount.ToString(CultureInfo.InvariantCulture))
            );
    }

    /// <summary>
    /// <c>base: () =&gt; Base.$runtimeType</c> when the base declares a getter:
    /// the class extends a reached class, a library class or a runtime exception.
    /// </summary>
    private IEnumerable<TsObjectProperty> BaseThunk(INamedTypeSymbol type, TsClass declaration)
    {
        if (
            !RuntimeTypes.OverridingGetters.Contains(RuntimeTypeReachability.KeyOf(type))
            || declaration.Extends is not TsNamedType baseType
            || HasCollectionBase(type)
        )
            return [];

        var baseValue = IrToTsExpressionBridge.TypeValueReference(baseType.Name, baseType.Origin);

        return
        [
            new TsObjectProperty(
                "base",
                Thunk(new TsPropertyAccess(baseValue, IrToTsRuntimeTypeReferences.GetterName))
            ),
        ];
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
    private TsCastExpression ConstructorTypeArgsExpression(INamedTypeSymbol type)
    {
        var containerTypeParameterCount = GenericContainers.TypeParametersOf(type).Count;

        if (containerTypeParameterCount == 0)
            return TypeArgsCastExpression(type);

        var ownTypeArguments = new TsCallExpression(
            new TsPropertyAccess(
                new TsIdentifier(DescriptorTypeArgumentsName),
                "slice",
                Optional: true
            ),
            [new TsLiteral(containerTypeParameterCount.ToString(CultureInfo.InvariantCulture))]
        );

        return TypeArgsCastExpression(type, ownTypeArguments, type.TypeParameters);
    }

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
                .Select(iface => DescriptorOf(iface, site))
                .OfType<TsExpression>()
                .Select(Thunk),
        ]);

    private bool HasDescriptor(INamedTypeSymbol iface) =>
        SymbolEqualityComparer.Default.Equals(iface.ContainingAssembly, _context.CurrentAssembly)
            ? IsReached(iface)
            : (
                iface.ContainingAssembly.HasTranspileAssembly()
                && iface.DeclaredAccessibility is Accessibility.Public
            ) || IsRuntimeDeclared(iface);

    /// <summary>An interface the runtime declares with its descriptor (FR-111).</summary>
    private bool IsRuntimeDeclared(INamedTypeSymbol iface) =>
        ReferenceTo(iface) is IrNamedTypeRef { Semantics.IsRuntimeDeclared: true };

    private TsExpression? DescriptorOf(INamedTypeSymbol type, string site) =>
        IrToTsRuntimeTypeReferences.Of(ReferenceTo(type), site, RuntimeTypes);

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

    /// <summary>
    /// The module-level memo of a class getter, named after the class's
    /// containment path of own names, so a nested class's memo never clashes with
    /// another's and follows its module-local identifier (<c>Outer$Inner$rt</c>).
    /// </summary>
    private string MemoNameOf(INamedTypeSymbol type)
    {
        var path = new List<string>();

        for (
            INamedTypeSymbol? current = type;
            current is not null;
            current = current.ContainingType
        )
            path.Insert(0, _context.ResolveOwnTsName(current));

        return $"{string.Join("$", path)}{IrToTsRuntimeTypeReferences.MemoSuffix}";
    }

    private static TsTopLevel MemoDeclaration(string name, TsType classType) =>
        new TsTopLevelStatement(
            new TsVariableDeclaration(
                name,
                Initializer: null,
                Const: false,
                Type: new TsUnionType([classType, new TsNamedType("undefined")])
            )
        );

    private static TsTopLevel ExportedDescriptor(
        string name,
        string descriptorType,
        TsType describedType,
        TsObjectLiteral literal
    ) =>
        new TsTopLevelStatement(
            new TsVariableDeclaration(
                name,
                literal,
                Const: true,
                Exported: true,
                Type: RuntimeTypeNamed(descriptorType, describedType)
            )
        );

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

    private static TsNamedType RuntimeTypeNamed(string name, TsType describedType) =>
        new(name, [describedType], RuntimeHelperBinding: name);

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
}
