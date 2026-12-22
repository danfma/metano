using Metano.Compiler.Analysis;
using Metano.Compiler.Extraction;
using Metano.Compiler.IR;
using Metano.Compiler.TypeScript.AST;
using Metano.Compiler.TypeScript.Parenthesization.Templates;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// The runtime-type reads of a body (spec 011 FR-018, FR-025, FR-026):
/// <c>as</c> through a descriptor, <c>GetType()</c> and <c>typeof</c>.
/// </summary>
public static partial class IrToTsExpressionBridge
{
    private static TsExpression WithCollectionResultSlots(
        TsExpression expression,
        IrMemberOrigin? origin,
        IrToTsBridgeContext context
    ) =>
        origin?.ResultType is IrCollectionTypeRef collection
            ? CollectionTypeArgumentSlots.AppendToMappedResult(
                expression,
                collection,
                context.RuntimeTypes,
                context.TypeParameters
            )
            : expression;

    /// <summary>
    /// <c>x as T</c>: <c>asType(x, descriptor)</c> for an interface, an enum or
    /// a primitive with a descriptor; every other target (a class, which keeps
    /// <c>x instanceof C ? x : null</c> and reads no descriptor, D29) lowers
    /// through the conditional that defines it.
    /// </summary>
    private static TsExpression MapAsCast(
        IrConditionalExpression asCast,
        IrToTsBridgeContext context
    ) =>
        AsTypeDescriptorOf(asCast, context) is { } descriptor
            ? AsTypeCall(Map(AsOperandOf(asCast)!, context), descriptor)
            : new TsConditionalExpression(
                Map(asCast.Condition, context),
                Map(asCast.WhenTrue, context),
                Map(asCast.WhenFalse, context)
            );

    /// <summary>
    /// An <c>as</c> whose operand extraction bound once
    /// (<c>let $v = x in $v is T ? $v : null</c>): <c>asType</c> evaluates its
    /// argument once itself, so the binding is dropped,
    /// <c>asType(x, descriptor)</c>, with no immediately invoked function (D4).
    /// <c>null</c> for any other binding.
    /// </summary>
    private static TsExpression? TryMapBoundAsCast(
        IrLetExpression let,
        IrToTsBridgeContext context
    ) =>
        BoundAsCastDescriptorOf(let, context) is { } descriptor
            ? AsTypeCall(Map(let.Value, context), descriptor)
            : null;

    /// <summary>
    /// The runtime descriptor <see cref="TryMapBoundAsCast"/> passes to
    /// <c>asType</c>, or <c>null</c> when the binding is not such an <c>as</c>.
    /// </summary>
    private static TsExpression? BoundAsCastDescriptorOf(
        IrLetExpression let,
        IrToTsBridgeContext context
    ) =>
        let.Body is IrConditionalExpression { AsTarget: not null } asCast
        && AsOperandOf(asCast) is IrIdentifier { Name: var bound }
        && bound == let.Name
            ? AsTypeDescriptorOf(asCast, context)
            : null;

    private static IrExpression? AsOperandOf(IrConditionalExpression asCast) =>
        asCast.Condition is IrIsPatternExpression { Pattern: IrTypePattern } test
            ? test.Expression
            : null;

    private static TsExpression? AsTypeDescriptorOf(
        IrConditionalExpression asCast,
        IrToTsBridgeContext context
    ) =>
        asCast.Condition is IrIsPatternExpression { Pattern: IrTypePattern pattern }
        && IrRuntimeTypeTest.Of(pattern.Type, pattern.InputType) switch
        {
            IrRuntimeTypeTest.NominalInterface or IrRuntimeTypeTest.Primitive =>
                IrToTsRuntimeTypeReferences.Of(
                    pattern.Type,
                    "as",
                    context.RuntimeTypes,
                    context.TypeParameters
                ),
            IrRuntimeTypeTest.Reified
            {
                TypeParameter: { Scope: not IrTypeParameterScope.None } tp,
            } => TypeParameterTsResolver.Resolve(tp, context.TypeParameters),
            _ => null,
        }
            is { } descriptor
            ? descriptor
            : null;

    private static TsCallExpression AsTypeCall(TsExpression value, TsExpression descriptor) =>
        new(new TsRuntimeHelperReference("asType"), [value, descriptor]);

    /// <summary>
    /// <c>x.GetType()</c>: the folded descriptor of a primitive, enum or struct
    /// receiver, otherwise <c>getRuntimeType(x)</c>.
    /// </summary>
    private static TsExpression MapGetType(IrGetTypeExpression getType, IrToTsBridgeContext context)
    {
        if (
            getType.ConstantType is { } constant
            && IrToTsRuntimeTypeReferences.Of(
                constant,
                "GetType()",
                context.RuntimeTypes,
                context.TypeParameters
            )
                is { } folded
        )
            return IrToTsRuntimeTypeReferences.WithoutClosedTypes(folded);

        if (FoldedPlainObjectOf(getType, context) is { } plain)
            return FoldedPlainObjectRead(getType.Receiver, plain, context);

        return DynamicGetType(Map(getType.Receiver, context), context);
    }

    /// <summary>
    /// <c>getRuntimeType(x)</c>, or <c>getRuntimeTypeRegistering(x, $registerRuntimeTypes)</c>
    /// when the program has classes it registers where it asks (those of referenced libraries,
    /// and the ones derived from them).
    /// </summary>
    private static TsCallExpression DynamicGetType(
        TsExpression receiver,
        IrToTsBridgeContext context
    ) =>
        context.RuntimeTypeRegistrations is { } site
            ? new TsCallExpression(
                new TsRuntimeHelperReference("getRuntimeTypeRegistering"),
                [receiver, site.Reference()]
            )
            : new TsCallExpression(new TsRuntimeHelperReference("getRuntimeType"), [receiver]);

    /// <summary>
    /// A mapped template that reads its type arguments' descriptors
    /// (<c>$R0</c>: <c>Enum.Parse&lt;E&gt;</c> → <c>enumFromRaw(E$runtimeType, …)</c>)
    /// gets them here; a type argument with no descriptor reads the
    /// <c>UnknownType</c> wildcard, as a specialization's does (FR-023).
    /// </summary>
    private static TsExpression WithTypeArgumentDescriptors(
        TsExpression mapped,
        IrCallExpression call,
        IrToTsBridgeContext context
    ) =>
        mapped is TsTemplate template
        && TsTemplatePlaceholder.ReferencesTypeArgumentDescriptor(template.Template)
            ? template with
            {
                TypeArgumentDescriptors =
                [
                    .. (call.TypeArguments ?? []).Select(argument =>
                        IrToTsRuntimeTypeReferences.ArgumentOf(
                            argument,
                            "mapped type argument",
                            context.RuntimeTypes,
                            context.TypeParameters
                        )
                    ),
                ],
            }
            : mapped;

    /// <summary>
    /// A <c>[PlainObject]</c> receiver with no derived plain object answers its
    /// own descriptor (FR-020): a plain object has no runtime identity to ask.
    /// </summary>
    private static IrNamedTypeRef? FoldedPlainObjectOf(
        IrGetTypeExpression getType,
        IrToTsBridgeContext context
    ) =>
        getType.ReceiverType is IrNamedTypeRef { Semantics.IsPlainObject: true } plain
        && context.RuntimeTypes.FoldedPlainObjects.Contains(plain.SupertypeKey)
            ? plain
            : null;

    /// <summary>
    /// <c>Dto$runtimeType</c> for a receiver that is neither <c>null</c> nor
    /// has an effect to keep (<c>this</c>, a <c>new</c> of side-effect-free
    /// arguments). Any other receiver still runs, and still throws
    /// <c>NullReferenceException</c> on <c>null</c> as .NET does:
    /// <c>(getRuntimeType(dto), Dto$runtimeType)</c>.
    /// </summary>
    private static TsExpression FoldedPlainObjectRead(
        IrExpression receiver,
        IrNamedTypeRef plain,
        IrToTsBridgeContext context
    )
    {
        var descriptor = IrToTsRuntimeTypeReferences.Of(
            plain,
            "GetType()",
            context.RuntimeTypes,
            context.TypeParameters
        )!;

        if (IsPureNonNull(receiver))
            return descriptor;

        var nullChecked = new TsCallExpression(
            new TsRuntimeHelperReference("getRuntimeType"),
            [Map(receiver, context)]
        );

        return new TsParenthesized(new TsBinaryExpression(nullChecked, ",", descriptor));
    }

    private static bool IsPureNonNull(IrExpression receiver) =>
        receiver switch
        {
            IrThisExpression => true,
            IrNewExpression construction => construction.Arguments.All(argument =>
                IrEvaluationTraits.IsSideEffectFree(argument.Value)
            )
                && (construction.Initializers ?? []).All(init =>
                    IrEvaluationTraits.IsSideEffectFree(init.Value)
                ),
            _ => false,
        };

    /// <summary>
    /// <c>typeof(T)</c>: the type's descriptor, or the throwing placeholder for
    /// a type the reachability phase reported as having none.
    /// </summary>
    private static TsExpression MapTypeOf(IrTypeOfExpression typeOf, IrToTsBridgeContext context)
    {
        var descriptor = IrToTsRuntimeTypeReferences.Of(
            typeOf.Type,
            "typeof",
            context.RuntimeTypes,
            context.TypeParameters
        );

        return descriptor is null
            ? MapUnsupported(new IrUnsupportedExpression("TypeOfExpression"))
            : IrToTsRuntimeTypeReferences.WithoutClosedTypes(descriptor);
    }

    private static TsExpression MapReifiedDefault(
        IrReifiedDefaultExpression def,
        IrToTsBridgeContext context
    )
    {
        if (TypeParameterTsResolver.Resolve(def.Type, context.TypeParameters) is not { } descriptor)
            return new TsLiteral("null");

        var defaultCall = new TsCallExpression(
            new TsPropertyAccess(descriptor, "default"),
            [],
            Optional: true
        );
        return new TsCastExpression(
            new TsParenthesized(new TsBinaryExpression(defaultCall, "??", new TsLiteral("null"))),
            IrToTsTypeMapper.Map(def.Type)
        );
    }

    private static IReadOnlyList<TsExpression> WithReifiedCallArguments(
        IReadOnlyList<TsExpression> loweredArgs,
        IrCallExpression call,
        IrToTsBridgeContext context
    )
    {
        if (call.ReifiedTypeArguments is not { Count: > 0 } reifiedArgs)
            return loweredArgs;

        var insertAt = call.ReifiedArgumentPosition;
        var result = new List<TsExpression>(
            Math.Max(loweredArgs.Count, insertAt) + reifiedArgs.Count
        );

        for (var i = 0; i < insertAt; i++)
        {
            result.Add(i < loweredArgs.Count ? loweredArgs[i] : new TsIdentifier("undefined"));
        }

        foreach (var arg in reifiedArgs)
        {
            result.Add(
                TypeParameterTsResolver.ResolveArgument(
                    arg,
                    "reified type argument",
                    context.RuntimeTypes,
                    context.TypeParameters
                )
            );
        }

        for (var i = insertAt; i < loweredArgs.Count; i++)
            result.Add(loweredArgs[i]);

        return result;
    }

    private static IReadOnlyList<TsExpression> WithReifiedNewArguments(
        IReadOnlyList<TsExpression> loweredArgs,
        IrNewExpression ne,
        IrToTsBridgeContext context
    )
    {
        if (ne.ReifiedTypeArguments is not { Count: > 0 } reifiedArgs)
            return loweredArgs;

        var typeArgsTuple = BuildTypeArgsTuple(reifiedArgs, context);
        var insertAt = ne.ReifiedArgumentPosition;
        var result = new List<TsExpression>(Math.Max(loweredArgs.Count, insertAt) + 1);

        for (var i = 0; i < insertAt; i++)
            result.Add(i < loweredArgs.Count ? loweredArgs[i] : new TsIdentifier("undefined"));

        result.Add(typeArgsTuple);

        for (var i = insertAt; i < loweredArgs.Count; i++)
            result.Add(loweredArgs[i]);

        return result;
    }

    private static TsArrayLiteral BuildTypeArgsTuple(
        IReadOnlyList<IrTypeRef> reifiedArgs,
        IrToTsBridgeContext context
    ) => new([.. reifiedArgs.Select(arg => ReifiedTypeArgumentOf(arg, context))]);

    /// <summary>
    /// The type-argument tuple a struct's <c>$default</c> takes (#851): a position
    /// its zero value reads no descriptor from, or whose argument no descriptor
    /// reaches, reads <c>UnknownType</c>.
    /// </summary>
    private static TsArrayLiteral BuildZeroValueTypeArgsTuple(
        IReadOnlyList<IrTypeRef> typeArguments,
        IrToTsBridgeContext context
    ) =>
        new([
            .. typeArguments.Select(arg =>
                arg is IrUnknownTypeRef
                    ? IrToTsRuntimeTypeReferences.Wildcard()
                    : ReifiedTypeArgumentOf(arg, context)
            ),
        ]);

    private static TsExpression ReifiedTypeArgumentOf(IrTypeRef arg, IrToTsBridgeContext context) =>
        TypeParameterTsResolver.ResolveArgument(
            arg,
            "reified type argument",
            context.RuntimeTypes,
            context.TypeParameters
        );
}
