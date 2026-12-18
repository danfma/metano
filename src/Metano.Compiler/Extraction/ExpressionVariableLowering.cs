using Metano.Compiler.Analysis;
using Metano.Compiler.IR;

namespace Metano.Compiler.Extraction;

/// <summary>
/// Places the results of the <see cref="IrOutArgumentCall"/>s a statement
/// makes, keeping C#'s evaluation order and scoping. Runs on each statement
/// right after extraction, so the statement lists nested in it (branches, loop
/// bodies, lambda bodies) are already lowered.
/// <list type="bullet">
///   <item><b>Bound ahead.</b> A call the statement evaluates unconditionally,
///   before anything whose value the call could change, is bound by an
///   <see cref="IrTupleDeconstruction"/> placed before the statement
///   (<c>[$found0, v] = call</c>), and the call is replaced by the result
///   name. <c>var ok = call;</c> binds the result to <c>ok</c> directly;
///   <c>call;</c> drops it.</item>
///   <item><b>Loop conditions.</b> A <c>while</c> / <c>for</c> condition (and
///   a <c>do</c> condition when the body has no <c>continue</c>) is evaluated
///   at the top (bottom) of a <c>while (true)</c> / <c>for (init; ; inc)</c>
///   body followed by <c>if (!condition) break;</c>, so each iteration binds
///   fresh locals, as C# scopes them.</item>
///   <item><b>In place.</b> Any other call (a short-circuit operand, a
///   conditional branch) stays an <see cref="IrOutArgumentCall"/>: each
///   <c>out var</c> local it declares becomes an uninitialized, typed
///   <see cref="IrVariableDeclaration"/> before the statement, which the call
///   assigns when it runs.</item>
///   <item><b>Pattern designators.</b> The locals an <c>is</c> pattern
///   declares (<c>o is Circle c</c>) are expression variables with the same
///   C# scope, so they are declared the same way as an <c>out var</c> local
///   left in place, and the pattern test assigns them. A loop condition that
///   declares one is restructured like one that makes a call, so each
///   iteration gets a fresh local — and in a <c>for</c> loop whose
///   increment reads the local and whose body has a <c>continue</c>, the
///   local joins the loop header's declarations, which a backend with
///   per-iteration header bindings (JS <c>let</c>) copies each iteration.</item>
/// </list>
/// A loop that gains declarations is wrapped in an
/// <see cref="IrBlockStatement"/>, since C# scopes its header variables to
/// the loop.
/// </summary>
internal sealed partial class ExpressionVariableLowering
{
    private int _nextTemporary;

    /// <summary>
    /// The statements that replace <paramref name="statement"/>: its bindings
    /// and declarations, followed by the rewritten statement.
    /// <paramref name="following"/> are the statements after it in the same
    /// scope, which tell whether an <c>out var</c> local is read after it.
    /// </summary>
    public IReadOnlyList<IrStatement> Lower(
        IrStatement statement,
        IReadOnlyList<IrStatement>? following = null
    )
    {
        if (!DeclaresExpressionVariables(statement))
            return [statement];

        return statement switch
        {
            IrIfStatement ifs when SplitAtGuardedCall(ifs, following ?? []) is { } split => split,
            IrWhileStatement loop => [LowerWhile(loop)],
            IrDoWhileStatement loop when !ContinuesLoop(loop.Body, loop.Label) =>
            [
                LowerDoWhile(loop),
            ],
            IrForStatement loop when CanRestructureFor(loop) => [LowerFor(loop)],
            IrForStatement loop when CanMoveIncrementIntoBody(loop) =>
            [
                LowerForWithIncrementInBody(loop),
            ],
            IrForStatement loop => [LowerForInPlace(loop)],
            IrWhileStatement or IrDoWhileStatement or IrForEachStatement =>
            [
                new IrBlockStatement(LowerInPlace(statement)),
            ],
            _ => LowerInPlace(statement),
        };
    }

    /// <summary>
    /// <c>if (a &amp;&amp; call(out var v) &amp;&amp; b) body</c> without an
    /// <c>else</c> → <c>if (a) { const [$found0, v] = call; if ($found0 &amp;&amp; b) body }</c>:
    /// the call runs only when <c>a</c> holds, as before, and its values are
    /// bound before <c>b</c> and the body read them, like every other bound
    /// call (a backend can then relate them to the result). Only when no
    /// statement after the <c>if</c> names a local the call declares, since
    /// the local now lives inside the outer branch.
    /// </summary>
    private IReadOnlyList<IrStatement>? SplitAtGuardedCall(
        IrIfStatement ifs,
        IReadOnlyList<IrStatement> following
    )
    {
        if (ifs.Else is not null)
            return null;

        var conjuncts = ConjunctsOf(ifs.Condition);
        var firstOutCallIndex = conjuncts.FindIndex(StartsWithOutArgumentCall);

        if (firstOutCallIndex <= 0)
            return null;

        var guardedConjuncts = conjuncts.Skip(firstOutCallIndex).ToList();

        if (IsNamedIn(DeclaredLocals(guardedConjuncts), following))
            return null;

        var guard = AndAll(conjuncts.Take(firstOutCallIndex).ToList());
        var inner = Lower(new IrIfStatement(AndAll(guardedConjuncts), ifs.Then), following);

        // The guard may still make calls of its own that need binding.
        return Lower(new IrIfStatement(guard, inner));
    }

    private static bool IsNamedIn(IEnumerable<string> locals, IReadOnlyList<IrStatement> statements)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);

        foreach (var statement in statements)
            CollectNames(statement, names);

        return locals.Any(names.Contains);
    }

    private static List<IrExpression> ConjunctsOf(IrExpression condition) =>
        condition is IrBinaryExpression { Operator: IrBinaryOp.LogicalAnd } and
            ? [.. ConjunctsOf(and.Left), and.Right]
            : [condition];

    private static IrExpression AndAll(IReadOnlyList<IrExpression> conjuncts) =>
        conjuncts
            .Skip(1)
            .Aggregate(conjuncts[0], (left, right) =>
                new IrBinaryExpression(left, IrBinaryOp.LogicalAnd, right)
            );

    private static bool StartsWithOutArgumentCall(IrExpression conjunct) =>
        conjunct
            is IrOutArgumentCall { ResultType: not null }
                or IrUnaryExpression
                {
                    Operator: IrUnaryOp.LogicalNot,
                    Operand: IrOutArgumentCall { ResultType: not null },
                };

    private static IEnumerable<string> DeclaredLocals(IEnumerable<IrExpression> expressions) =>
        ExpressionVariablesDeclaredIn(expressions).Select(local => local.Name);

    /// <summary>
    /// The locals <paramref name="expressions"/> declare as they run: the
    /// <c>out var</c> locals of their calls and the designators of their
    /// <c>is</c> patterns, outside nested lambdas.
    /// </summary>
    private static IEnumerable<ExpressionVariable> ExpressionVariablesDeclaredIn(
        IEnumerable<IrExpression> expressions
    )
    {
        var materialized = expressions.ToList();

        var outLocals = OutLocalsDeclaredIn(materialized)
            .Select(local => new ExpressionVariable(local.Name, local.Type));

        var designators = materialized
            .SelectMany(IrPatternDesignators.DeclaredIn)
            .Select(designator => new ExpressionVariable(designator.Name, designator.Type));

        var rejectedLocals = materialized
            .SelectMany(RejectedOutLocalsIn)
            .Select(local => new ExpressionVariable(local.Name, local.Type));

        return outLocals.Concat(designators).Concat(rejectedLocals);
    }

    private static IEnumerable<IrOutLocalDeclaration> RejectedOutLocalsIn(
        IrExpression expression
    ) =>
        (expression is IrUnsupportedExpression rejected ? rejected.DeclaredOutLocals : []).Concat(
            IrNodeChildren.ExpressionsOf(expression).SelectMany(RejectedOutLocalsIn)
        );

    /// <summary>
    /// The <c>out var</c> locals the calls in <paramref name="expressions"/>
    /// declare.
    /// </summary>
    private static IEnumerable<IrOutLocalDeclaration> OutLocalsDeclaredIn(
        IEnumerable<IrExpression> expressions
    ) =>
        expressions
            .SelectMany(OutCallsIn)
            .SelectMany(call => call.OutArguments)
            .Select(o => o.Target)
            .OfType<IrOutLocalDeclaration>();

    /// <summary>
    /// Adds every identifier and declared name in <paramref name="statement"/>,
    /// nested statements and lambdas included — a conservative "is this name
    /// used" test (a same-named local of a sibling scope counts too).
    /// </summary>
    private static void CollectNames(IrStatement statement, HashSet<string> names)
    {
        if (statement is IrVariableDeclaration declaration)
            names.Add(declaration.Name);

        foreach (var expression in IrNodeChildren.ExpressionsOf(statement))
            CollectNames(expression, names);

        foreach (var nested in IrNodeChildren.StatementsOf(statement))
            CollectNames(nested, names);
    }

    private static void CollectNames(IrExpression expression, HashSet<string> names)
    {
        if (expression is IrIdentifier identifier)
            names.Add(identifier.Name);

        foreach (var local in DeclaredLocals([expression]))
            names.Add(local);

        foreach (var child in IrNodeChildren.ExpressionsOf(expression))
            CollectNames(child, names);

        foreach (var nested in IrNodeChildren.StatementsOf(expression))
            CollectNames(nested, names);
    }

    private List<IrStatement> LowerInPlace(IrStatement statement)
    {
        var prelude = new List<IrStatement>();
        var rewritten = BindStatementHead(statement, prelude);
        var emitted = rewritten is null ? prelude : [.. prelude, rewritten];

        return [.. DeclarationsForExpressionVariablesLeftInPlace(emitted), .. emitted];
    }

    /// <summary>
    /// Binds the calls in <paramref name="statement"/>'s own expressions that
    /// run first, and returns the statement left to emit (<c>null</c> when the
    /// binding replaces it entirely).
    /// </summary>
    private IrStatement? BindStatementHead(IrStatement statement, List<IrStatement> prelude)
    {
        var head = new HeadEvaluation(this, prelude);

        switch (statement)
        {
            case IrExpressionStatement { Expression: IrOutArgumentCall call }:
                Bind(WithBoundParts(call, head), ResultSlot.Dropped, prelude);
                return null;

            case IrVariableDeclaration
            {
                Initializer: IrOutArgumentCall { ResultType: not null } call
            } declaration:
                Bind(WithBoundParts(call, head), ResultSlot.Named(declaration.Name), prelude);
                return null;

            case IrReturnStatement { Value: IrOutArgumentCall { ResultType: null } call }:
                Bind(WithBoundParts(call, head), ResultSlot.Dropped, prelude);
                return new IrReturnStatement();
        }

        return statement switch
        {
            IrExpressionStatement es => es with { Expression = head.Bind(es.Expression) },
            IrVariableDeclaration { Initializer: { } initializer } vd => vd with
            {
                Initializer = head.Bind(initializer),
            },
            IrReturnStatement { Value: { } value } ret => ret with { Value = head.Bind(value) },
            IrThrowStatement th => th with { Expression = head.Bind(th.Expression) },
            IrLockGateCheckStatement gateCheck => gateCheck with
            {
                Gate = head.Bind(gateCheck.Gate),
            },
            IrIfStatement ifs => ifs with { Condition = head.Bind(ifs.Condition) },
            IrSwitchStatement sw => sw with { Expression = head.Bind(sw.Expression) },
            IrForEachStatement fe => fe with { Collection = head.Bind(fe.Collection) },
            _ => statement,
        };
    }

    private static IrOutArgumentCall WithBoundParts(IrOutArgumentCall call, HeadEvaluation head) =>
        call with
        {
            Call = head.BindCallParts(call.Call),
        };

    /// <summary>
    /// <c>while (c) body</c> → <c>while (true) { bindings; if (!c) break; body }</c>,
    /// keeping the loop's label (#772).
    /// </summary>
    private IrWhileStatement LowerWhile(IrWhileStatement loop) =>
        loop with
        {
            Condition = new IrLiteral(true, IrLiteralKind.Boolean),
            Body = [.. ExitUnless(loop.Condition), .. loop.Body],
        };

    /// <summary>
    /// <c>do body while (c)</c> → <c>while (true) { body; bindings; if (!c) break; }</c>,
    /// keeping the loop's label (#772): a labeled <c>break</c> from the body
    /// still targets it. Only for a body without <c>continue</c>, which would
    /// skip the condition.
    /// </summary>
    private IrWhileStatement LowerDoWhile(IrDoWhileStatement loop) =>
        new(
            new IrLiteral(true, IrLiteralKind.Boolean),
            [.. loop.Body, .. ExitUnless(loop.Condition)]
        )
        {
            Label = loop.Label,
        };

    /// <summary>
    /// <c>for (init; c; inc) body</c> → <c>for (init; ; inc) { bindings; if (!c) break; body }</c>,
    /// wrapped in a block with whatever the initializer's own calls need.
    /// </summary>
    private IrStatement LowerFor(IrForStatement loop)
    {
        var (header, ahead) = SplitLoweredInitializers(loop);

        var body = loop.Condition is null
            ? loop.Body
            : [.. ExitUnless(loop.Condition), .. loop.Body];

        var restructured = loop with { Initializers = header, Condition = null, Body = body };

        return ahead is [] ? restructured : new IrBlockStatement([.. ahead, restructured]);
    }

    /// <summary>
    /// <c>for (init; c; inc) body</c> whose increment reads a local the
    /// condition declares, and whose body has no <c>continue</c> (which would
    /// skip a moved increment) →
    /// <c>for (init; ; ) { bindings; if (!c) break; body; inc; }</c>: the
    /// increment reads the iteration's own local, as in C#, where each
    /// iteration gets a fresh one.
    /// </summary>
    private IrStatement LowerForWithIncrementInBody(IrForStatement loop)
    {
        var (header, ahead) = SplitLoweredInitializers(loop);
        var exitUnlessCondition = loop.Condition is null ? [] : ExitUnless(loop.Condition);

        var incrementStatements = loop.Incrementors.SelectMany(incrementor =>
            Lower(new IrExpressionStatement(incrementor))
        );

        var restructured = loop with
        {
            Initializers = header,
            Condition = null,
            Incrementors = [],
            Body = [.. exitUnlessCondition, .. loop.Body, .. incrementStatements],
        };

        return ahead is [] ? restructured : new IrBlockStatement([.. ahead, restructured]);
    }

    /// <summary>
    /// A <c>for</c> loop whose condition cannot move into the body, and whose
    /// increment cannot either (the body has a <c>continue</c>): the condition
    /// and increment calls stay in place. When the initializer fits the loop
    /// header, the locals they declare join it
    /// (<c>for (let cursor = head, n: Node; …)</c>), so each iteration keeps
    /// its own copy, as in C#; otherwise the initializer is bound ahead as in
    /// <see cref="LowerFor"/> and everything shares one block.
    /// </summary>
    private IrStatement LowerForInPlace(IrForStatement loop)
    {
        var (header, ahead) = SplitLoweredInitializers(loop);
        var lowered = LowerInPlace(loop with { Initializers = header });

        if (ahead is not [])
            return new IrBlockStatement([.. ahead, .. lowered]);

        return lowered is [.. var declarations, IrForStatement inPlace]
            ? inPlace with
            {
                Initializers = [.. header, .. declarations],
            }
            : new IrBlockStatement(lowered);
    }

    /// <summary>
    /// Lowers the loop's initializers and splits them between the loop
    /// header and the statements bound ahead of the loop: they stay in the
    /// header only when each declarator lowered to a single plain
    /// declaration. Anything else (a binding an initializer's call needs, an
    /// initializer expression) moves ahead as a whole, keeping source order.
    /// </summary>
    private (List<IrStatement> Header, List<IrStatement> Ahead) SplitLoweredInitializers(
        IrForStatement loop
    )
    {
        var lowered = loop.Initializers.Select(initializer => Lower(initializer)).ToList();
        var flattened = lowered.SelectMany(statements => statements).ToList();

        return lowered.All(FitsInLoopHeader) ? (flattened, []) : ([], flattened);
    }

    private static bool FitsInLoopHeader(IReadOnlyList<IrStatement> lowered) =>
        lowered is [IrVariableDeclaration];

    /// <summary>
    /// The statements that evaluate <paramref name="condition"/> inside a loop
    /// body and leave the loop when it is false.
    /// </summary>
    private List<IrStatement> ExitUnless(IrExpression condition)
    {
        var exit = new IrIfStatement(
            new IrUnaryExpression(IrUnaryOp.LogicalNot, condition),
            [new IrBreakStatement()]
        );

        return LowerInPlace(exit);
    }

    /// <summary>
    /// A <c>for</c> loop can move its condition into the body unless the
    /// increment reads a local the condition declares (it would fall out of
    /// scope there).
    /// </summary>
    private static bool CanRestructureFor(IrForStatement loop)
    {
        if (loop.Incrementors.Any(DeclaresExpressionVariables))
            return false;

        return !IncrementReadsConditionLocals(loop);
    }

    /// <summary>
    /// A <c>for</c> loop whose increment reads a local the condition declares
    /// moves the increment to the end of the body, unless a <c>continue</c>
    /// would skip it there.
    /// </summary>
    private static bool CanMoveIncrementIntoBody(IrForStatement loop) =>
        IncrementReadsConditionLocals(loop) && !ContinuesLoop(loop.Body, loop.Label);

    /// <summary>Whether an incrementor reads a local the condition declares.</summary>
    private static bool IncrementReadsConditionLocals(IrForStatement loop)
    {
        if (loop.Condition is not { } condition)
            return false;

        var declared = DeclaredLocals([condition]).ToHashSet(StringComparer.Ordinal);

        return loop.Incrementors.SelectMany(IdentifiersIn).Any(declared.Contains);
    }

    /// <summary>
    /// Declares, ahead of the statement, every <c>out var</c> local of a call
    /// that stays in place and every <c>is</c>-pattern designator.
    /// </summary>
    private static IEnumerable<IrStatement> DeclarationsForExpressionVariablesLeftInPlace(
        IReadOnlyList<IrStatement> statements
    )
    {
        var assignedInGuards = GuardDesignatorNames(statements);

        return ExpressionVariablesDeclaredIn(statements.SelectMany(IrNodeChildren.ExpressionsOf))
            .Where(local => !statements.Any(s => BindsName(s, local.Name)))
            .DistinctBy(local => local.Name)
            .Select(local => new IrVariableDeclaration(
                local.Name,
                local.Type,
                Initializer: null,
                AssignedInWhenGuard: assignedInGuards.Contains(local.Name)
            ));
    }

    /// <summary>
    /// The designators declared in the <c>when</c> guards of the switch
    /// statements among <paramref name="statements"/>, which the section body
    /// may read.
    /// </summary>
    private static HashSet<string> GuardDesignatorNames(IEnumerable<IrStatement> statements) =>
        statements
            .OfType<IrSwitchStatement>()
            .SelectMany(sw => sw.Cases)
            .SelectMany(section => section.Labels)
            .OfType<IrPatternCaseLabel>()
            .Select(label => label.WhenClause)
            .OfType<IrExpression>()
            .SelectMany(IrPatternDesignators.DeclaredIn)
            .Select(designator => designator.Name)
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// <c>const [result, out1, …] = call;</c> plus one assignment per existing
    /// <c>out</c> target, which binds through a temporary.
    /// </summary>
    private IrIdentifier? Bind(IrOutArgumentCall call, ResultSlot result, List<IrStatement> prelude)
    {
        var resultName = call.ResultType is null ? null : result.NameFor(call, this);
        var assignments = new List<IrStatement>();

        var elements = call
            .OutArguments.Select(o => new IrDeconstructionElement(
                ElementName(o.Target, assignments)
            ))
            .ToList();

        if (call.ResultType is not null)
            elements.Insert(0, new IrDeconstructionElement(resultName));

        TrimTrailingDiscards(elements);

        prelude.Add(
            elements.Count == 0
                ? new IrExpressionStatement(call)
                : new IrTupleDeconstruction(elements, call, IsConst: false)
        );

        prelude.AddRange(assignments);

        return resultName is null ? null : new IrIdentifier(resultName);
    }

    private static bool BindsName(IrStatement statement, string name) =>
        statement is IrTupleDeconstruction td && td.BoundNames.Contains(name);

    /// <summary>A trailing discard needs no hole: <c>[a, ]</c> is <c>[a]</c>.</summary>
    private static void TrimTrailingDiscards(List<IrDeconstructionElement> elements)
    {
        while (elements is [.., { Name: null }])
            elements.RemoveAt(elements.Count - 1);
    }

    private string? ElementName(IrOutTarget target, List<IrStatement> assignments)
    {
        switch (target)
        {
            case IrOutLocalDeclaration local:
                return local.Name;

            case IrOutAssignment assignment:
                var temporary = NextTemporary("$out");

                assignments.Add(
                    new IrExpressionStatement(
                        new IrBinaryExpression(
                            assignment.Destination,
                            IrBinaryOp.Assign,
                            new IrIdentifier(temporary)
                        )
                    )
                );

                return temporary;

            default:
                return null;
        }
    }

    private string NextTemporary(string prefix) => $"{prefix}{_nextTemporary++}";

    private static bool DeclaresExpressionVariables(IrStatement statement) =>
        IrNodeChildren.ExpressionsOf(statement).Any(DeclaresExpressionVariables)
        || statement is IrForStatement loop && loop.Initializers.Any(DeclaresExpressionVariables);

    /// <summary>
    /// Whether <paramref name="expression"/> makes an out-argument call or
    /// declares an <c>is</c>-pattern designator, outside nested lambdas.
    /// </summary>
    internal static bool DeclaresExpressionVariables(IrExpression expression) =>
        ContainsOutArgumentCall(expression)
        || IrPatternDesignators.DeclaredIn(expression).Any()
        || RejectedOutLocalsIn(expression).Any();

    /// <summary>
    /// Whether <paramref name="expression"/> declares a variable the C# source
    /// names: it makes an out-argument call or an <c>is</c> pattern in it
    /// declares a designator, outside nested lambdas. A subject capture the
    /// extraction synthesized (<see cref="IrPatternDesignator.IsSynthesized"/>)
    /// does not count.
    /// </summary>
    internal static bool DeclaresSourceVariables(IrExpression expression) =>
        ContainsOutArgumentCall(expression)
        || RejectedOutLocalsIn(expression).Any()
        || IrPatternDesignators.DeclaredIn(expression).Any(designator => !designator.IsSynthesized);

    private static bool ContainsOutArgumentCall(IrExpression expression) =>
        OutCallsIn(expression).Any();

    /// <summary>
    /// The out-argument calls in <paramref name="expression"/>, outside nested
    /// lambdas (whose bodies are lowered on their own):
    /// <see cref="IrNodeChildren.ExpressionsOf(IrExpression)"/> never yields a
    /// lambda's body.
    /// </summary>
    private static IEnumerable<IrOutArgumentCall> OutCallsIn(IrExpression expression)
    {
        if (expression is IrOutArgumentCall call)
            yield return call;

        foreach (var child in IrNodeChildren.ExpressionsOf(expression))
        {
            foreach (var nested in OutCallsIn(child))
                yield return nested;
        }
    }

    private static IEnumerable<string> IdentifiersIn(IrExpression expression) =>
        expression is IrIdentifier identifier
            ? [identifier.Name]
            : IrNodeChildren.ExpressionsOf(expression).SelectMany(IdentifiersIn);

    /// <summary>
    /// Whether <paramref name="body"/> holds a <c>continue</c> for the loop it
    /// belongs to: an unlabeled one outside nested loops, or one naming the
    /// loop's <paramref name="label"/> anywhere (<c>continue outer;</c> from a
    /// nested loop).
    /// </summary>
    private static bool ContinuesLoop(IEnumerable<IrStatement> body, string? label) =>
        ContinuesLoop(body, label, nested: false);

    private static bool ContinuesLoop(IEnumerable<IrStatement> body, string? label, bool nested) =>
        body.Any(statement =>
            statement switch
            {
                IrLocalFunctionStatement => false,
                IrContinueStatement { Label: null } => !nested,
                IrContinueStatement jump => jump.Label == label,
                IrWhileStatement or IrDoWhileStatement or IrForStatement or IrForEachStatement =>
                    label is not null
                        && ContinuesLoop(
                            IrNodeChildren.StatementsOf(statement),
                            label,
                            nested: true
                        ),
                _ => ContinuesLoop(IrNodeChildren.StatementsOf(statement), label, nested),
            }
        );

    /// <summary>
    /// A local an expression declares as it runs — an <c>out var</c> local or
    /// an <c>is</c>-pattern designator — with its C# type.
    /// </summary>
    private sealed record ExpressionVariable(string Name, IrTypeRef Type);

    /// <summary>What the binding does with the callee's return value.</summary>
    private abstract record ResultSlot
    {
        public static readonly ResultSlot Dropped = new DroppedSlot();

        public static readonly ResultSlot Temporary = new TemporarySlot();

        public static ResultSlot Named(string name) => new NamedSlot(name);

        public abstract string? NameFor(
            IrOutArgumentCall call,
            ExpressionVariableLowering lowering
        );

        private sealed record DroppedSlot : ResultSlot
        {
            public override string? NameFor(
                IrOutArgumentCall call,
                ExpressionVariableLowering lowering
            ) => null;
        }

        private sealed record TemporarySlot : ResultSlot
        {
            public override string NameFor(
                IrOutArgumentCall call,
                ExpressionVariableLowering lowering
            ) =>
                // `$` keeps the name clear of every C# identifier; the
                // TypeScript result-type labels (OutResultTypeRef.For) use
                // the same found/result words without it.
                lowering.NextTemporary(
                    call.ResultType is IrPrimitiveTypeRef { Primitive: IrPrimitive.Boolean }
                        ? "$found"
                        : "$result"
                );
        }

        private sealed record NamedSlot(string Name) : ResultSlot
        {
            public override string NameFor(
                IrOutArgumentCall call,
                ExpressionVariableLowering lowering
            ) => Name;
        }
    }
}
