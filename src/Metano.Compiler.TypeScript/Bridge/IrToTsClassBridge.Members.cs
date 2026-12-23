using Metano.Compiler.IR;
using Metano.Compiler.Mappings;
using Metano.Compiler.TypeScript.AST;
using Metano.Compiler.TypeScript.Transformation;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// Per-member lowering for class shapes: properties (auto vs getter /
/// setter body), methods, fields with C#-style default zero
/// initialisation, and events lowered to a private backing field plus
/// <c>name$add</c> / <c>name$remove</c> runtime-helper forwarders.
/// </summary>
internal static partial class IrToTsClassBridge
{
    private static readonly IrMethodSemantics IteratorGetterBody = new(IsGenerator: true);

    /// <summary>
    /// Lowers an <see cref="IrPropertyDeclaration"/> into the matching TS
    /// member shape:
    /// <list type="bullet">
    ///   <item>Auto-property (no getter / setter body) → <see cref="TsFieldMember"/>
    ///     with the initializer or a computed default. <c>get;</c> /
    ///     <c>get; init;</c> map to <c>readonly</c>; <c>get; set;</c> to mutable.</item>
    ///   <item>A static property keeps <c>static</c> on every emitted member
    ///     (field, getter and setter), so <c>Type.Prop</c> reads the class.</item>
    ///   <item>Abstract property → abstract declaration with no storage
    ///     (<see cref="BuildAbstractProperty"/>).</item>
    ///   <item>Property with storage of its own — field-backed
    ///     (<see cref="IrPropertySemantics.IsFieldBacked"/>) or an auto-property of an
    ///     override chain (<see cref="IrPropertySemantics.OwnsPerClassStorage"/>) → a
    ///     private backing field per class plus a getter (and a setter when C# declares
    ///     <c>set</c> / <c>init</c>) (<see cref="BuildPerClassStorageProperty"/>).</item>
    ///   <item>Computed getter → <see cref="TsGetterMember"/>.</item>
    ///   <item>Custom setter body → <see cref="TsSetterMember"/> (in addition
    ///     to the getter when both are present).</item>
    /// </list>
    /// </summary>
    /// <remarks>
    /// <paramref name="context"/> lowers the accessor bodies.
    /// <paramref name="initializerContext"/> lowers a backing field's initializer, which
    /// the constructor stores, so it reads in the constructor scope.
    /// </remarks>
    public static IReadOnlyList<TsClassMember> BuildProperty(
        IrPropertyDeclaration prop,
        TsType tsType,
        IrToTsBridgeContext context,
        IrToTsBridgeContext initializerContext
    )
    {
        var name = IrToTsNamingPolicy.ToDeclaredDataMemberName(prop.Name, prop.Attributes);
        var (accessibility, jsdoc) = IrToTsVisibilityMapper.Map(prop.Visibility);

        if (prop.Semantics is { Republishes: not IrRepublishedProperty.None } republished)
            return BuildRepublishedProperty(prop, republished.Republishes, name, tsType);

        if (prop.Semantics?.IsAbstract == true)
            return [BuildAbstractProperty(prop, name, tsType)];

        if (context.ClassFields.FieldOf(prop) is not null)
            return WithInheritedAccessor(
                BuildPerClassStorageProperty(prop, name, tsType, context, initializerContext),
                prop,
                name,
                tsType
            );

        var hasGetterBody = prop.Semantics?.HasGetterBody == true;
        var hasSetterBody = prop.Semantics?.HasSetterBody == true;

        // Auto-property — no custom bodies, render as field.
        if (!hasGetterBody && !hasSetterBody)
        {
            var (initializer, store) = prop.Initializer is { } init
                ? MapInitializer(init, prop.IsStatic, context)
                : (StorageDefault(prop.Type, prop.IsStatic, prop.ZeroValue, context), null);

            return
            [
                new TsFieldMember(
                    name,
                    tsType,
                    initializer,
                    IsReadOnly(prop),
                    Static: prop.IsStatic,
                    Accessibility: accessibility,
                    DefinitelyAssigned: prop.Semantics?.IsRequired == true,
                    JSDoc: jsdoc,
                    StoreInitializer: store
                ),
            ];
        }

        var members = new List<TsClassMember>();

        if (hasGetterBody)
            members.AddRange(BuildBodiedGetter(prop, name, tsType, jsdoc, context));

        if (hasSetterBody)
        {
            var body = prop.SetterBody is null
                ? new List<TsStatement>()
                : IrToTsStatementBridge.MapBody(prop.SetterBody, context).ToList();

            members.Add(
                new TsSetterMember(
                    name,
                    new TsParameter("value", tsType),
                    body,
                    Static: prop.IsStatic,
                    JSDoc: jsdoc
                )
            );
        }

        return WithInheritedAccessor(members, prop, name, tsType);
    }

    /// <summary>
    /// The getter of a computed property with a get body.
    /// </summary>
    private static IReadOnlyList<TsClassMember> BuildBodiedGetter(
        IrPropertyDeclaration prop,
        string name,
        TsType tsType,
        TsJSDoc? jsdoc,
        IrToTsBridgeContext context
    )
    {
        var body = prop.GetterBody is null
            ? new List<TsStatement>()
            : IrToTsStatementBridge.MapBody(prop.GetterBody, context).ToList();

        var getter = new TsGetterMember(name, tsType, body, Static: prop.IsStatic, JSDoc: jsdoc);

        return GetterMembers(prop, getter, context);
    }

    /// <summary>
    /// JavaScript has no generator getter, so an iterator body moves into a private
    /// generator member that <paramref name="getter"/> returns
    /// (<see cref="TsHoistedBodyMember"/>).
    /// </summary>
    private static IReadOnlyList<TsClassMember> GetterMembers(
        IrPropertyDeclaration prop,
        TsGetterMember getter,
        IrToTsBridgeContext context
    )
    {
        if (prop.Semantics is not { IsIteratorGetter: true })
            return [getter];

        var iteratorName = TsHoistedBodyMember.IteratorNameOf(
            getter.Name,
            context.InheritanceDepth,
            ordinal: 0
        );

        var iteratorMemberCall = new TsCallExpression(
            new TsPropertyAccess(new TsIdentifier("this"), iteratorName),
            []
        );

        var iteratorMember = TsHoistedBodyMember.Build(
            iteratorName,
            [],
            getter.ReturnType,
            getter.Body,
            prop.IsStatic,
            IteratorGetterBody
        );

        return [iteratorMember, getter with { Body = [new TsReturnStatement(iteratorMemberCall)] }];
    }

    /// <summary>
    /// An override that declares one accessor of a property whose other accessor stays
    /// the base's (<see cref="IrInheritedAccessor"/>) forwards the missing one to
    /// <c>super</c>: a JavaScript accessor declaration replaces the base's pair, so the
    /// inherited half would otherwise be gone (a write would throw, a read yield
    /// <c>undefined</c>).
    /// </summary>
    private static List<TsClassMember> WithInheritedAccessor(
        List<TsClassMember> members,
        IrPropertyDeclaration prop,
        string name,
        TsType tsType
    )
    {
        var superMember = new TsPropertyAccess(new TsIdentifier("super"), name);
        var (accessibility, jsdoc) = IrToTsVisibilityMapper.Map(prop.Visibility);

        switch (prop.Semantics?.InheritedAccessor)
        {
            case IrInheritedAccessor.Setter:
                members.Add(
                    new TsSetterMember(
                        name,
                        new TsParameter("value", tsType),
                        [
                            new TsExpressionStatement(
                                new TsBinaryExpression(superMember, "=", new TsIdentifier("value"))
                            ),
                        ],
                        Accessibility: accessibility,
                        JSDoc: jsdoc
                    )
                );
                break;

            case IrInheritedAccessor.Getter:
                members.Add(
                    new TsGetterMember(
                        name,
                        tsType,
                        [new TsReturnStatement(superMember)],
                        Accessibility: accessibility,
                        JSDoc: jsdoc
                    )
                );
                break;
        }

        return members;
    }

    /// <summary>
    /// A property with storage of its own becomes
    /// <c>private p$Shape_k3x9: T = init; get p(): T { return this.p$Shape_k3x9; }</c>,
    /// with a setter writing the same field when C# declares <c>set</c> or <c>init</c>
    /// (so <c>with</c> and object initializers still assign it). A field-backed property
    /// keeps the accessor bodies it declares; the initializer is the field's and runs no
    /// setter. The accessors live on the prototype, so a derived accessor overrides them,
    /// and <c>super.p</c> reads the base's own field (<see cref="PerClassBackingFields"/>).
    /// </summary>
    private static List<TsClassMember> BuildPerClassStorageProperty(
        IrPropertyDeclaration prop,
        string name,
        TsType tsType,
        IrToTsBridgeContext context,
        IrToTsBridgeContext initializerContext
    )
    {
        var members = new List<TsClassMember>
        {
            BuildBackingField(prop, tsType, initializerContext),
        };

        members.AddRange(BuildStorageGetter(prop, name, tsType, context));

        if (BuildStorageSetter(prop, name, tsType, context) is { } setter)
            members.Add(setter);

        return members;
    }

    private static TsFieldMember BuildBackingField(
        IrPropertyDeclaration prop,
        TsType tsType,
        IrToTsBridgeContext initializerContext
    )
    {
        var (initializer, store) = prop.Initializer is { } init
            ? ConstructorScopeAliases.InScope(initializerContext.ShadowedImports, () =>
                MapInitializer(init, prop.IsStatic, initializerContext)
            )
            : (StorageDefault(prop.Type, prop.IsStatic, prop.ZeroValue, initializerContext), null);

        // An accessor body may write `field`, even without a setter (`??=`).
        var writtenByAccessors =
            prop.Accessors is not IrPropertyAccessors.GetOnly
            || prop.Semantics?.IsFieldBacked == true;

        // DeclaresBackingField (checked by the caller) guarantees the field exists.
        return new TsFieldMember(
            initializerContext.ClassFields.FieldOf(prop)!,
            tsType,
            initializer,
            Readonly: !writtenByAccessors,
            Static: prop.IsStatic,
            Accessibility: TsAccessibility.Private,
            DefinitelyAssigned: prop.Semantics?.IsRequired == true,
            StoreInitializer: store
        );
    }

    private static IReadOnlyList<TsClassMember> BuildStorageGetter(
        IrPropertyDeclaration prop,
        string name,
        TsType tsType,
        IrToTsBridgeContext context
    )
    {
        var (accessibility, jsdoc) = IrToTsVisibilityMapper.Map(prop.Visibility);

        var body = AccessorBodyOr(
            prop.GetterBody,
            new TsReturnStatement(context.ClassFields.StorageOf(prop)),
            context
        );

        var getter = new TsGetterMember(
            name,
            tsType,
            body,
            Static: prop.IsStatic,
            Accessibility: accessibility,
            JSDoc: jsdoc
        );

        return GetterMembers(prop, getter, context);
    }

    /// <summary>
    /// The setter of a property C# declares <c>set</c> or <c>init</c> on; <c>null</c>
    /// for a get-only one, except where the static constructor writes a static
    /// field-backed property, which the lowering does from outside the field's
    /// declaration: a private setter.
    /// </summary>
    private static TsSetterMember? BuildStorageSetter(
        IrPropertyDeclaration prop,
        string name,
        TsType tsType,
        IrToTsBridgeContext context
    )
    {
        var writable = prop.Accessors is not IrPropertyAccessors.GetOnly;

        if (!writable && !NeedsStaticConstructorSetter(prop))
            return null;

        var (accessibility, jsdoc) = IrToTsVisibilityMapper.Map(prop.Visibility);

        var autoWrite = new TsExpressionStatement(
            new TsBinaryExpression(
                context.ClassFields.StorageOf(prop),
                "=",
                new TsIdentifier("value")
            )
        );

        return new TsSetterMember(
            name,
            new TsParameter("value", tsType),
            AccessorBodyOr(prop.SetterBody, autoWrite, context),
            Static: prop.IsStatic,
            Accessibility: writable ? accessibility : TsAccessibility.Private,
            JSDoc: jsdoc
        );
    }

    private static bool NeedsStaticConstructorSetter(IrPropertyDeclaration prop) =>
        prop.Semantics is { IsFieldBacked: true, IsAssignedByStaticConstructor: true };

    /// <summary>
    /// The declared accessor body; an auto accessor runs <paramref name="autoStatement"/>.
    /// </summary>
    private static IReadOnlyList<TsStatement> AccessorBodyOr(
        IReadOnlyList<IrStatement>? body,
        TsStatement autoStatement,
        IrToTsBridgeContext context
    ) => body is null ? [autoStatement] : IrToTsStatementBridge.MapBody(body, context).ToList();

    /// <summary>
    /// An abstract property becomes an abstract property declaration
    /// (<c>abstract readonly kind: string;</c>) with no initializer: like the
    /// C# one, it reserves no storage, so it never shadows the field,
    /// parameter property or accessor a derived class implements it with.
    /// </summary>
    private static TsFieldMember BuildAbstractProperty(
        IrPropertyDeclaration prop,
        string name,
        TsType tsType
    )
    {
        var (accessibility, jsdoc) = IrToTsVisibilityMapper.Map(prop.Visibility);

        return new TsFieldMember(
            name,
            tsType,
            Readonly: IsReadOnly(prop),
            Accessibility: accessibility,
            Abstract: true,
            JSDoc: jsdoc
        );
    }

    /// <summary>
    /// <c>get;</c> and <c>get; init;</c> map to a <c>readonly</c> member. A static one
    /// the static constructor writes keeps <c>readonly</c> here: the lazy type
    /// initializer gives its accessor pair a private setter
    /// (<see cref="LazyTypeInitializerLowering"/>).
    /// </summary>
    private static bool IsReadOnly(IrPropertyDeclaration prop) =>
        prop.Accessors is IrPropertyAccessors.GetOnly or IrPropertyAccessors.GetInit;

    /// <summary>
    /// Lowers an <see cref="IrMethodDeclaration"/> into a <see cref="TsMethodMember"/>.
    /// Parameter and return types come pre-resolved by the caller because the
    /// legacy <see cref="TypeMapper"/> still owns the <c>[ExportFromBcl]</c>
    /// overrides that the IR primitive mapper alone can't reach. Visibility +
    /// accessibility filters live here; <c>[Emit]</c> / <c>[Ignore]</c>
    /// filtering happens in the caller because they decide whether to extract
    /// IR for the method at all.
    /// </summary>
    public static TsMethodMember BuildMethod(
        IrMethodDeclaration method,
        IReadOnlyList<TsParameter> parameters,
        TsType returnType,
        IReadOnlyList<TsTypeParameter>? typeParameters,
        IrToTsBridgeContext context
    )
    {
        var name = IrToTsNamingPolicy.ToMethodName(method);
        // Abstract methods carry no body in C#; the printer emits the
        // signature followed by `;` and skips the not-implemented stub
        // that would otherwise replace a missing body.
        IReadOnlyList<TsStatement> body = method.Semantics.IsAbstract
            ? []
            : IrToTsBodyHelpers.LowerOrNotImplemented(method.Body, method.Name, context);

        var (accessibility, jsdoc) = IrToTsVisibilityMapper.Map(method.Visibility);

        var allParameters = InsertReifiedParameters(parameters, method.ReifiedTypeParameters);

        return new TsMethodMember(
            name,
            allParameters,
            returnType,
            body,
            Static: method.IsStatic,
            Accessibility: accessibility,
            TypeParameters: typeParameters,
            Abstract: method.Semantics.IsAbstract,
            JSDoc: jsdoc
        ).MarkedBy(method.Semantics);
    }

    internal static List<TsParameter> InsertReifiedParameters(
        IReadOnlyList<TsParameter> parameters,
        IReadOnlyList<IrReifiedTypeParameter> reified,
        bool asOptionalSignature = false
    )
    {
        if (reified.Count == 0)
            return parameters as List<TsParameter> ?? [.. parameters];

        var result = new List<TsParameter>(parameters.Count + reified.Count);
        var hasRest = parameters.Count > 0 && parameters[^1].Rest;
        var insertAt = hasRest ? parameters.Count - 1 : parameters.Count;

        for (var i = 0; i < insertAt; i++)
            result.Add(parameters[i]);

        foreach (var rp in reified)
        {
            var rtType = new TsNamedType(
                "RuntimeType",
                [new TsNamedType(rp.Name)],
                RuntimeHelperBinding: "RuntimeType"
            );

            result.Add(
                asOptionalSignature
                    ? new TsParameter(rp.HiddenParameterName, rtType, Optional: rp.HasDefault)
                    : new TsParameter(
                        rp.HiddenParameterName,
                        rtType,
                        DefaultValue: rp.HasDefault
                            ? new TsRuntimeHelperReference("UnknownType")
                            : null
                    )
            );
        }

        for (var i = insertAt; i < parameters.Count; i++)
            result.Add(parameters[i]);

        return result;
    }

    /// <summary>
    /// Lowers a C# <c>event</c> declaration into the canonical TypeScript
    /// shape: a private nullable backing field plus public <c>name$add</c> /
    /// <c>name$remove</c> methods that funnel through the runtime helpers
    /// <c>delegateAdd</c> and <c>delegateRemove</c>. The handler delegate
    /// type comes pre-resolved from the caller because the legacy
    /// <see cref="TypeMapper"/> still owns <c>[ExportFromBcl]</c> overrides.
    /// </summary>
    public static IReadOnlyList<TsClassMember> BuildEvent(
        IrEventDeclaration evt,
        TsType delegateType
    )
    {
        var name = TypeScriptNaming.ToCamelCaseMember(evt.Name);
        var nullableDelegateType = new TsUnionType([delegateType, new TsNamedType("null")]);
        var eventVisibility = IrToTsVisibilityMapper.Map(evt.Visibility);
        var handlerParam = new TsParameter("handler", delegateType);

        if (evt.RepublishesInherited)
            return BuildRepublishedEvent(name, handlerParam, eventVisibility);

        return
        [
            // Backing field is always private — C# events restrict direct
            // invocation/assignment to the declaring class. Only the
            // $add/$remove methods carry the event's declared accessibility.
            new TsFieldMember(
                name,
                nullableDelegateType,
                Initializer: new TsLiteral("null"),
                Accessibility: TsAccessibility.Private
            ),
            BuildDelegateAccessor(name, handlerParam, IrEventSubscriptionKind.Add, eventVisibility),
            BuildDelegateAccessor(
                name,
                handlerParam,
                IrEventSubscriptionKind.Remove,
                eventVisibility
            ),
        ];
    }

    private static TsMethodMember BuildDelegateAccessor(
        string eventName,
        TsParameter handlerParam,
        IrEventSubscriptionKind kind,
        TsMemberVisibility visibility
    )
    {
        var runtimeHelper =
            kind == IrEventSubscriptionKind.Add
                ? RuntimeHelperExports.DelegateAdd
                : RuntimeHelperExports.DelegateRemove;

        return new TsMethodMember(
            EventAccessorNames.Of(eventName, kind),
            [handlerParam],
            new TsVoidType(),
            Body:
            [
                new TsExpressionStatement(
                    new TsBinaryExpression(
                        new TsPropertyAccess(new TsIdentifier("this"), eventName),
                        "=",
                        new TsCallExpression(
                            new TsIdentifier(runtimeHelper),
                            [
                                new TsPropertyAccess(new TsIdentifier("this"), eventName),
                                new TsIdentifier("handler"),
                            ]
                        )
                    )
                ),
            ],
            Accessibility: visibility.Accessibility,
            JSDoc: visibility.JSDoc
        );
    }

    /// <summary>
    /// Lowers an <see cref="IrFieldDeclaration"/>. Mirrors C#'s
    /// zero-initialization story for instance + static fields: a field
    /// without an explicit initializer reads as the type's default at
    /// runtime (<c>0</c>, <c>false</c>, <c>null</c>, …), so the bridge
    /// fills in the matching default to preserve semantics. Fields whose
    /// value comes from a captured ctor parameter skip the default —
    /// the assignment lives in the ctor body to avoid a TDZ-like read. A
    /// <c>required</c> field left without an initializer carries the
    /// definite-assignment assertion (<c>name!: T</c>). A <c>readonly</c>
    /// field written by a transpiled <c>init</c> accessor drops <c>readonly</c>,
    /// since the setter that accessor lowers to cannot write a read-only field.
    /// </summary>
    public static TsFieldMember BuildField(
        IrFieldDeclaration field,
        TsType tsType,
        IrToTsBridgeContext context
    )
    {
        var name = IrToTsNamingPolicy.ToDeclaredDataMemberName(field.Name, field.Attributes);

        // When the field captures a constructor parameter (DI shape) the
        // assignment moves to the ctor body — emit the field with no
        // initializer here so the value is set exactly once.
        var (initializer, store) =
            field.Initializer is not null && !field.IsCapturedByCtor
                ? MapInitializer(field.Initializer, field.IsStatic, context)
                : (null, null);

        if (!field.IsCapturedByCtor)
            initializer ??= StorageDefault(field.Type, field.IsStatic, field.ZeroValue, context);

        var (accessibility, jsdoc) = IrToTsVisibilityMapper.Map(field.Visibility);

        return new TsFieldMember(
            name,
            tsType,
            initializer,
            field.IsReadonly && !field.IsAssignedByInitAccessor,
            Static: field.IsStatic,
            Accessibility: accessibility,
            DefinitelyAssigned: field.IsRequired,
            JSDoc: jsdoc,
            StoreInitializer: store
        );
    }

    private static TsExpression? StorageDefault(
        IrTypeRef type,
        bool isStatic,
        IrExpression? zeroValue,
        IrToTsBridgeContext context
    )
    {
        if (zeroValue is not null)
            return IrToTsExpressionBridge.Map(zeroValue, context);

        return isStatic ? ComputeDefaultInitializer(type) : InstanceStorageDefault(type);
    }

    /// <summary>
    /// A member's C# initializer as its class field holds it, and as the constructor
    /// stores it (W10-12). An instance initializer runs as a constructor statement
    /// (<see cref="InstanceFieldStoreLowering"/>), so it is lowered as a statement's
    /// value is (<see cref="IrToTsStatementBridge.MapStatementValue"/>): its bindings
    /// hoisted before the store and its temporaries declared there, with no immediately
    /// invoked function (W13-1). The class field is kept only where no constructor
    /// stores the member (the stub of an unsupported constructor), and there an arrow
    /// invoked once runs the prelude. A static initializer keeps the class-field form.
    /// </summary>
    private static (TsExpression Initializer, TsStoreInitializer? Store) MapInitializer(
        IrExpression initializer,
        bool isStatic,
        IrToTsBridgeContext context
    )
    {
        if (isStatic)
            return (IrToTsExpressionBridge.Map(initializer, context), null);

        var (value, prelude) = IrToTsStatementBridge.MapStatementValue(initializer, context);

        if (prelude.Count == 0)
            return (value, null);

        var classField = TsImmediateInvocation.Of(
            [],
            [.. prelude, new TsReturnStatement(value)],
            isAsync: false
        );

        return (classField, new TsStoreInitializer(value, prelude));
    }
}
