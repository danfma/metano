using Metano.Compiler.IR;
using Metano.Compiler.TypeScript.AST;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// Lowers an <see cref="IrTupleDeconstruction"/> to a destructuring
/// declaration: parts read by position become an array pattern
/// (<c>const [a, , [b, c]] = value</c>), parts read by member an object
/// pattern (<c>const { x: a, y: b } = point</c>). One that stores into locals
/// declared elsewhere takes the same shape as an assignment target.
/// </summary>
internal static class IrToTsDeconstructionBridge
{
    public static TsDestructuringDeclaration Map(
        IrTupleDeconstruction deconstruction,
        IrToTsBridgeContext context
    ) =>
        new(
            PatternOf(deconstruction.Elements, deconstruction.Members),
            deconstruction.Initializer is IrOutArgumentCall outCall
                ? IrToTsExpressionBridge.MapOutArgumentCallValue(outCall, context)
                : IrToTsExpressionBridge.Map(deconstruction.Initializer, context),
            Const: deconstruction.IsConst
        );

    /// <summary>
    /// The assignment target of the parts: <c>[a, , [b, c]]</c> or
    /// <c>{ x: a, y }</c> on the left of <c>=</c>.
    /// </summary>
    public static TsExpression AssignmentTargetOf(
        IReadOnlyList<IrDeconstructionElement> elements,
        IReadOnlyList<IrPositionalElementMember>? members
    ) =>
        members is null
            ? new TsArrayLiteral([.. elements.Select(AssignedPartOf)])
            : new TsObjectLiteral(
                elements
                    .Zip(members, (element, member) => (element, member))
                    .Where(pair => !IsDiscard(pair.element))
                    .Select(pair => AssignedMemberOf(pair.element, pair.member))
                    .ToList()
            );

    private static TsBindingTarget PatternOf(
        IReadOnlyList<IrDeconstructionElement> elements,
        IReadOnlyList<IrPositionalElementMember>? members
    ) =>
        members is null
            ? new TsArrayBindingPattern(WithoutTrailingHoles(elements.Select(TargetOf).ToList()))
            : new TsObjectBindingPattern(
                elements
                    .Zip(members, (element, member) => (Target: TargetOf(element), member))
                    .Where(pair => pair.Target is not null)
                    .Select(pair => new TsObjectBindingProperty(
                        MemberNameOf(pair.member),
                        pair.Target!
                    ))
                    .ToList()
            );

    private static bool IsDiscard(IrDeconstructionElement element) =>
        element is { Name: null, Nested: null };

    private static TsExpression AssignedPartOf(IrDeconstructionElement element) =>
        element switch
        {
            { Nested: { } nested } => AssignmentTargetOf(nested.Elements, nested.Members),
            { Name: { } name } => new TsIdentifier(IrToTsNamingPolicy.ToLocalName(name)),
            _ => new TsArrayHole(),
        };

    private static TsObjectProperty AssignedMemberOf(
        IrDeconstructionElement element,
        IrPositionalElementMember member
    )
    {
        var key = MemberNameOf(member);
        var target = AssignedPartOf(element);
        var isShorthand = target is TsIdentifier identifier && identifier.Name == key;

        return new TsObjectProperty(key, target, isShorthand);
    }

    private static string MemberNameOf(IrPositionalElementMember member) =>
        IrToTsExpressionBridge.ReadDataMemberName(
            member.Name,
            member.EmittedName,
            member.IsTranspiledDataMember
        );

    /// <summary>A trailing hole skips nothing: <c>[a, ]</c> is <c>[a]</c>.</summary>
    private static List<TsBindingTarget?> WithoutTrailingHoles(List<TsBindingTarget?> targets)
    {
        while (targets is [.., null])
            targets.RemoveAt(targets.Count - 1);

        return targets;
    }

    /// <summary>The target one element binds; <c>null</c> for a discard.</summary>
    private static TsBindingTarget? TargetOf(IrDeconstructionElement element) =>
        element switch
        {
            { Nested: { } nested } => PatternOf(nested.Elements, nested.Members),
            { Name: { } name } => new TsBindingName(IrToTsNamingPolicy.ToLocalName(name)),
            _ => null,
        };
}
