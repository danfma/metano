using Metano.Compiler.Extraction;
using Metano.Compiler.IR;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// Walks an IR body and returns <c>true</c> when every node it contains is within
/// the currently-supported subset (no <see cref="IrUnsupportedStatement"/> and no
/// unknown node). An <see cref="IrUnsupportedExpression"/> counts as covered: the
/// extractor already reported it as MS0001 at its source location, and the bridge
/// renders it as a parseable placeholder that throws when reached, so one
/// unsupported expression never drops a whole overload group or module. Used by the
/// TypeScript pipeline to decide
/// whether a method/constructor body can be lowered through the IR bridges or
/// whether it must stay on the legacy <c>ExpressionTransformer</c> path to
/// preserve BCL mapping, <c>[Emit]</c> inlining, operator dispatch, etc.
/// </summary>
public static class IrBodyCoverageProbe
{
    public static bool IsFullyCovered(IReadOnlyList<IrStatement> body)
    {
        foreach (var s in body)
            if (!IsCoveredStatement(s))
                return false;
        return true;
    }

    private static bool IsCoveredStatement(IrStatement s) =>
        s switch
        {
            IrUnsupportedStatement => false,
            IrExpressionStatement es => IsCoveredExpression(es.Expression),
            IrReturnStatement ret => ret.Value is null || IsCoveredExpression(ret.Value),
            IrVariableDeclaration vd => vd.Initializer is null
                || IsCoveredExpression(vd.Initializer),
            // A deconstructing declaration lowers to a TS array-destructuring
            // binding; coverage hinges only on the initializer (the binding
            // names/discards are always emittable).
            IrTupleDeconstruction td => IsCoveredExpression(td.Initializer),
            IrIfStatement ifs => IsCoveredExpression(ifs.Condition)
                && IsFullyCovered(ifs.Then)
                && (ifs.Else is null || IsFullyCovered(ifs.Else)),
            IrBlockStatement block => IsFullyCovered(block.Statements),
            IrLocalFunctionStatement local => IsFullyCovered(local.Function.Body ?? []),
            IrThrowStatement th => IsCoveredExpression(th.Expression),
            IrLockGateCheckStatement gateCheck => IsCoveredExpression(gateCheck.Gate),
            IrForEachStatement fe => IsCoveredExpression(fe.Collection) && IsFullyCovered(fe.Body),
            IrForStatement fs => fs.Initializers.All(IsCoveredStatement)
                && (fs.Condition is null || IsCoveredExpression(fs.Condition))
                && fs.Incrementors.All(IsCoveredExpression)
                && IsFullyCovered(fs.Body),
            IrWhileStatement ws => IsCoveredExpression(ws.Condition) && IsFullyCovered(ws.Body),
            IrDoWhileStatement dw => IsCoveredExpression(dw.Condition) && IsFullyCovered(dw.Body),
            IrTryStatement ts => IsFullyCovered(ts.Body)
                && (ts.Catches is null || ts.Catches.All(IsCoveredCatch))
                && (ts.Finally is null || IsFullyCovered(ts.Finally)),
            IrSwitchStatement sw => IsCoveredExpression(sw.Expression)
                && sw.Cases.All(c => c.Labels.All(IsCoveredCaseLabel) && IsFullyCovered(c.Body)),
            IrBreakStatement
            or IrContinueStatement
            or IrRethrowStatement
            or IrYieldBreakStatement => true,
            IrCommentStatement => true,
            IrInlineCodeStatement inlineCode => IrInlineCodeParts
                .HolesOf(inlineCode.Parts)
                .All(IsCoveredExpression),
            _ => false,
        };

    private static bool IsCoveredCatch(IrCatchClause clause) =>
        (clause.Filter is null || IsCoveredExpression(clause.Filter))
        && IsFullyCovered(clause.Body);

    private static bool IsCoveredExpression(IrExpression e) =>
        e switch
        {
            IrUnsupportedExpression => true,
            IrLiteral => true,
            IrIdentifier => true,
            IrTypeReference => true,
            IrThisExpression => true,
            IrBaseExpression => true,
            IrMemberAccess ma => IsCoveredExpression(ma.Target),
            IrElementAccess ea => IsCoveredExpression(ea.Target) && IsCoveredExpression(ea.Index),
            IrDynamicMemberAccess access => IsCoveredExpression(access.Receiver),
            IrDynamicInvocation invocation => IsCoveredExpression(invocation.Target)
                && invocation.Arguments.All(IsCoveredExpression),
            IrDynamicIndexerAccess indexer => IsCoveredExpression(indexer.Receiver)
                && IsCoveredExpression(indexer.Index),
            IrDynamicNumericConversion conversion => IsCoveredExpression(conversion.Operand),
            IrIndexerUpdateExpression update => IsCoveredExpression(update.Element.Receiver)
                && IsCoveredExpression(update.Element.Index)
                && IsCoveredExpression(update.NewValue),
            IrFromEndElementAccess fromEnd => IsCoveredExpression(fromEnd.Receiver)
                && IsCoveredExpression(fromEnd.Offset),
            IrArrayToCollectionConversion conversion => IsCoveredExpression(conversion.Value),
            IrListInterfaceCast cast => IsCoveredExpression(cast.Value),
            IrCollectionInitialization initialization => IsCoveredExpression(
                initialization.Creation
            ) && initialization.Elements.All(element => element.All(IsCoveredExpression)),
            IrSliceExpression slice => IsCoveredExpression(slice.Target)
                && (slice.Start is null || IsCoveredExpression(slice.Start))
                && (slice.End is null || IsCoveredExpression(slice.End)),
            IrLetExpression let => IsCoveredExpression(let.Value) && IsCoveredExpression(let.Body),
            IrSequenceExpression sequence => sequence.Effects.All(IsCoveredExpression)
                && IsCoveredExpression(sequence.Result),
            IrRuntimeHelperCall helper => helper.Arguments.All(IsCoveredExpression),
            IrEventSubscription subscription => IsCoveredExpression(subscription.Receiver)
                && IsCoveredExpression(subscription.Handler),
            IrCallExpression call => IsCoveredExpression(call.Target)
                && call.Arguments.All(a => IsCoveredExpression(a.Value)),
            IrBaseObjectMemberCall baseCall => baseCall.Arguments.All(a =>
                IsCoveredExpression(a.Value)
            ),
            IrNewExpression ne => ne.Arguments.All(a => IsCoveredExpression(a.Value)),
            IrBinaryExpression bin => IsCoveredExpression(bin.Left)
                && IsCoveredExpression(bin.Right),
            IrUnaryExpression un => IsCoveredExpression(un.Operand),
            IrConditionalExpression cond => IsCoveredExpression(cond.Condition)
                && IsCoveredExpression(cond.WhenTrue)
                && IsCoveredExpression(cond.WhenFalse),
            IrAwaitExpression aw => IsCoveredExpression(aw.Expression),
            IrThrowExpression th => IsCoveredExpression(th.Expression),
            IrOutArgumentCall outCall => IsCoveredExpression(outCall.Call),
            IrCastExpression cast => IsCoveredExpression(cast.Expression),
            IrNumericConversion conversion => IsCoveredExpression(conversion.Operand),
            IrUserOperatorApplication application => application.Operands.All(IsCoveredExpression),
            IrUserOperatorStore store => IsCoveredExpression(store.ReadModifyWrite),
            IrUserConversion userConversion => IsCoveredExpression(userConversion.Operand),
            IrIntegerOverflow overflow => IsCoveredExpression(overflow.Value),
            IrLambdaExpression lambda => IsFullyCovered(lambda.Body),
            IrStringInterpolation interp => interp.Parts.All(p =>
                p is not IrInterpolationExpression expr || IsCoveredExpression(expr.Expression)
            ),
            IrIsPatternExpression isPattern => IsCoveredExpression(isPattern.Expression)
                && IsCoveredPattern(isPattern.Pattern),
            IrSwitchExpression sw => IsCoveredExpression(sw.Scrutinee)
                && sw.Arms.All(a =>
                    IsCoveredPattern(a.Pattern)
                    && (a.WhenClause is null || IsCoveredExpression(a.WhenClause))
                    && IsCoveredExpression(a.Result)
                ),
            IrWithExpression w => IsCoveredExpression(w.Source)
                && w.Assignments.All(a => IsCoveredExpression(a.Value)),
            IrTemplateExpression tpl => (tpl.Receiver is null || IsCoveredExpression(tpl.Receiver))
                && tpl.Arguments.All(IsCoveredExpression),
            IrArrayLiteral arr => arr.Elements.All(IsCoveredExpression),
            IrObjectLiteral objectLiteral => objectLiteral.Properties.All(property =>
                IsCoveredExpression(property.Value)
            ),
            IrArrayCreation creation => IsCoveredExpression(creation.Length)
                && IsCoveredExpression(creation.ElementDefault),
            IrTupleLiteral tuple => tuple.Elements.All(IsCoveredExpression),
            IrTupleEqualityExpression tupleEquality => IsCoveredExpression(tupleEquality.Left)
                && IsCoveredExpression(tupleEquality.Right),
            IrSpreadExpression spread => IsCoveredExpression(spread.Expression)
                && (
                    spread.ElementConversion is not { } conversion
                    || IsCoveredExpression(conversion.Converted)
                ),
            IrYieldExpression ye => ye.Value is null || IsCoveredExpression(ye.Value),
            IrConditionalReceiver => true,
            IrNullConditionalAccess access => IsCoveredExpression(access.Receiver)
                && IsCoveredExpression(access.WhenNotNull),
            IrLinqChain linq => IsCoveredExpression(linq.Source)
                && linq.Stages.All(s => s.Arguments.All(IsCoveredExpression)),
            IrInlineCodeExpression inlineCode => IrInlineCodeParts
                .HolesOf(inlineCode.Parts)
                .All(IsCoveredExpression),
            IrUnsafeCastExpression unsafeCast => IsCoveredExpression(unsafeCast.Value),
            IrAsDynamicExpression asDynamic => IsCoveredExpression(asDynamic.Value),
            IrBoxExpression box => IsCoveredExpression(box.Value),
            IrUnboxExpression unbox => IsCoveredExpression(unbox.Value),
            IrTextValue text => IsCoveredExpression(text.Value),
            IrGetTypeExpression getType => IsCoveredExpression(getType.Receiver),
            IrTypeOfExpression => true,
            IrReifiedDefaultExpression => true,
            _ => false,
        };

    private static bool IsCoveredCaseLabel(IrCaseLabel label) =>
        label switch
        {
            IrConstantCaseLabel constant => IsCoveredExpression(constant.Value),
            IrPatternCaseLabel pattern => IsCoveredPattern(pattern.Pattern)
                && (pattern.WhenClause is null || IsCoveredExpression(pattern.WhenClause)),
            IrDefaultCaseLabel => true,
            _ => false,
        };

    private static bool IsCoveredPattern(IrPattern pattern) =>
        pattern switch
        {
            IrConstantPattern constant => IsCoveredExpression(constant.Value),
            // Type/var/discard patterns are covered with or without a designator:
            // extraction declares designators ahead of the statement and the
            // bridge assigns them in the test.
            IrTypePattern or IrVarPattern or IrDiscardPattern => true,
            IrPropertyPattern pp => pp.Subpatterns.All(s => IsCoveredPattern(s.Pattern)),
            // Relational / logical patterns are covered at the pattern level —
            // the bridge lowers them to `value < const` / `&&` / `||` / `!`.
            // Probe-gate them to true only for value checks; expression-scope
            // patterns via `is` work, but wider integration with the probe is
            // kept conservative the same way IrSwitchExpression is.
            IrRelationalPattern r => IsCoveredExpression(r.Value),
            IrLogicalPattern l => IsCoveredPattern(l.Left)
                && (l.Right is null || IsCoveredPattern(l.Right)),
            IrListPattern list => list.Elements.All(IsCoveredPattern)
                && (list.SlicePattern is null || IsCoveredPattern(list.SlicePattern)),
            IrPositionalPattern pos => pos.Elements.All(IsCoveredPattern),
            _ => false,
        };
}
