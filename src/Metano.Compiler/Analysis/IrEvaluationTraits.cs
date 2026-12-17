using Metano.Compiler.IR;

namespace Metano.Compiler.Analysis;

/// <summary>
/// Evaluation-order facts about an IR expression that lowerings consult before
/// duplicating or deferring it.
/// </summary>
public static class IrEvaluationTraits
{
    /// <summary>
    /// True for IR shapes that can be referenced twice in the generated code
    /// without observable side effects: identifiers, <c>this</c>, and
    /// member-access chains rooted at one of those (fields and properties
    /// alike — the IR does not distinguish them, so a property getter is
    /// assumed side-effect free). Method calls, element accesses and every
    /// other shape are excluded — re-evaluating them would diverge from the
    /// C# semantics where the receiver is evaluated exactly once.
    /// </summary>
    /// <remarks>Property getters are assumed side-effect free.</remarks>
    public static bool IsReusableReceiver(IrExpression expression) =>
        expression switch
        {
            IrIdentifier => true,
            IrThisExpression => true,
            IrConditionalReceiver => true,
            IrBaseExpression => true,
            IrTypeReference => true,
            IrMemberAccess access => IsReusableReceiver(access.Target),
            IrUnaryExpression { Operator: IrUnaryOp.NonNullAssertion } assertion =>
                IsReusableReceiver(assertion.Operand),
            _ => false,
        };

    /// <summary>
    /// Shape-based: literals, <see cref="IsReusableReceiver">reusable
    /// receivers</see> and non-assigning operators over those. Property
    /// getters are assumed side-effect free, as in
    /// <see cref="IsReusableReceiver"/>.
    /// </summary>
    public static bool IsSideEffectFree(IrExpression expression) =>
        expression switch
        {
            IrLiteral => true,
            IrUnaryExpression
            {
                Operator: not (IrUnaryOp.Increment or IrUnaryOp.Decrement)
            } unary => IsSideEffectFree(unary.Operand),
            IrBinaryExpression binary when !binary.Operator.IsAssignment() => IsSideEffectFree(
                binary.Left
            ) && IsSideEffectFree(binary.Right),
            IrNumericConversion conversion => IsSideEffectFree(conversion.Operand),
            IrIntegerOverflow overflow => IsSideEffectFree(overflow.Value),
            _ => IsReusableReceiver(expression),
        };

    /// <summary>
    /// Whether a lowering may read this expression more than once and get the
    /// same value each time, without running user code: a literal, a local or
    /// parameter, <c>this</c>, a type, a
    /// <see cref="IrMemberAccess.IsStorageRead">storage read</see> (a field or
    /// a plain auto-property) of a repeatable receiver, an element access of
    /// an array or a <c>string</c> whose receiver and index are themselves
    /// repeatable, and non-assigning operators over those. Any other member
    /// access may run a getter (<c>c.Text[i]</c> would call <c>Text</c> once
    /// per read), and a user-defined indexer or a collection class's
    /// <c>get</c> may run code or throw, so neither is repeatable.
    /// </summary>
    public static bool IsRepeatableRead(IrExpression expression) =>
        expression switch
        {
            IrLiteral or IrIdentifier or IrThisExpression or IrTypeReference => true,
            IrMemberAccess { IsStorageRead: true } access => IsRepeatableRead(access.Target),
            IrElementAccess
            {
                TargetType: IrArrayTypeRef or IrPrimitiveTypeRef { Primitive: IrPrimitive.String }
            } element => IsRepeatableRead(element.Target) && IsRepeatableRead(element.Index),
            IrUnaryExpression
            {
                Operator: not (IrUnaryOp.Increment or IrUnaryOp.Decrement)
            } unary => IsRepeatableRead(unary.Operand),
            IrBinaryExpression binary when !binary.Operator.IsAssignment() => IsRepeatableRead(
                binary.Left
            ) && IsRepeatableRead(binary.Right),
            IrNumericConversion conversion => IsRepeatableRead(conversion.Operand),
            _ => false,
        };

    /// <summary>
    /// Whether the test a pattern performs reads its subject at most once: a
    /// constant or relational comparison, <c>_</c>, a type test other than
    /// the two-read <see cref="IrRuntimeTypeTest.FixedTuple"/> shape, or the
    /// negation of one of these. Any other pattern reads the subject (or its
    /// members) repeatedly, so a subject that is not
    /// <see cref="IsRepeatableRead">repeatable</see> must be captured first.
    /// </summary>
    public static bool ReadsSubjectOnce(IrPattern pattern) =>
        pattern switch
        {
            IrConstantPattern or IrRelationalPattern or IrDiscardPattern => true,
            IrLogicalPattern { Operator: IrLogicalOp.Not } notPattern => ReadsSubjectOnce(
                notPattern.Left
            ),
            IrTypePattern { Designator: null } typePattern => IrRuntimeTypeTest.Of(typePattern.Type)
                is not IrRuntimeTypeTest.FixedTuple,
            _ => false,
        };

    /// <summary>
    /// Whether a null-conditional guard may repeat this receiver textually
    /// instead of binding it: a <see cref="IsReusableReceiver">reusable
    /// receiver</see> that reads no <see cref="IrConditionalReceiver"/>.
    /// A receiver that reads an enclosing access's placeholder
    /// (<c>$receiver.next</c> inside another guard) or is itself a
    /// null-conditional access is always bound, so the bound value is
    /// computed as the guard's argument, in the enclosing scope, and never
    /// re-read under a guard that rebinds the same parameter name. A variable
    /// C# copies before the steps assign it
    /// (<see cref="IrReceiverRead.BeforeRebinding"/>) is bound too: a repeat
    /// would read the assigned value.
    /// </summary>
    public static bool IsReusableNullConditionalReceiver(IrExpression expression) =>
        expression is not IrIdentifier { ReceiverRead: IrReceiverRead.BeforeRebinding }
        && IsReusableReceiver(expression)
        && CountConditionalReceiverReads(expression) == 0;

    /// <summary>
    /// Whether the expression awaits outside any nested lambda — a lambda's
    /// own <c>await</c> belongs to that lambda, not to the enclosing
    /// expression.
    /// </summary>
    public static bool ContainsAwait(IrExpression expression) =>
        expression is IrAwaitExpression
        || IrNodeChildren.ExpressionsOf(expression).Any(ContainsAwait);

    /// <summary>
    /// How many times <paramref name="whenNotNull"/> reads its own
    /// <see cref="IrConditionalReceiver"/>: placeholders inside a nested
    /// access's <see cref="IrNullConditionalAccess.WhenNotNull"/> belong to
    /// that access and are not counted. The receiver of a stage 011c element
    /// update, index-from-end read or from-end range counts twice: a target may
    /// repeat a reusable receiver to read the element (or the length) and to
    /// write it back.
    /// </summary>
    public static int CountConditionalReceiverReads(IrExpression whenNotNull) =>
        whenNotNull switch
        {
            IrConditionalReceiver => 1,
            IrNullConditionalAccess nested => CountConditionalReceiverReads(nested.Receiver),
            IrIndexerUpdateExpression update => 2
                * CountConditionalReceiverReads(update.Element.Receiver)
                + CountConditionalReceiverReads(update.Element.Index)
                + CountConditionalReceiverReads(update.NewValue),
            IrFromEndElementAccess fromEnd => ReceiverReadsOf(fromEnd)
                * CountConditionalReceiverReads(fromEnd.Receiver)
                + CountConditionalReceiverReads(fromEnd.Offset),
            IrSliceExpression { StartFromEnd: true } or IrSliceExpression { EndFromEnd: true } =>
                CountFromEndSliceReads((IrSliceExpression)whenNotNull),
            _ => IrNodeChildren.ExpressionsOf(whenNotNull).Sum(CountConditionalReceiverReads)
                + IrNodeChildren.StatementsOf(whenNotNull).Sum(CountConditionalReceiverReads),
        };

    /// <summary>
    /// How a null-conditional access must treat the receiver of an
    /// index-from-end read: as one member-chain read on a collection class
    /// (<c>r.fromEnd(n)</c>), and as two otherwise, so it is bound: a list
    /// interface reads <c>get(count - n)</c>, and an array is an argument of
    /// the <c>fromEnd(array, n)</c> helper, not the head of a member chain.
    /// </summary>
    private static int ReceiverReadsOf(IrFromEndElementAccess fromEnd) =>
        fromEnd.ReceiverType is IrCollectionTypeRef { Kind: IrCollectionKind.List } ? 1 : 2;

    private static int CountFromEndSliceReads(IrSliceExpression slice) =>
        2 * CountConditionalReceiverReads(slice.Target)
        + (slice.Start is null ? 0 : CountConditionalReceiverReads(slice.Start))
        + (slice.End is null ? 0 : CountConditionalReceiverReads(slice.End));

    private static int CountConditionalReceiverReads(IrStatement statement) =>
        IrNodeChildren.ExpressionsOf(statement).Sum(CountConditionalReceiverReads)
        + IrNodeChildren.StatementsOf(statement).Sum(CountConditionalReceiverReads);
}
