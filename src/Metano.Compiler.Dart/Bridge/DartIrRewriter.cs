using Metano.Compiler.Dart.AST;
using Metano.Compiler.IR;
using Metano.Compiler.Mappings;

namespace Metano.Compiler.Dart.Bridge;

/// <summary>
/// Walks an IR statement/expression tree and rewrites every call site or
/// member access whose origin matches a declarative Dart mapping. The walker
/// is shape-preserving — it copies records via <c>with</c> only when something
/// downstream changed, so unmapped subtrees flow through with reference equality
/// intact.
/// <para>
/// Lives between IR extraction and the bridge-to-DartAST conversion: the bridge
/// stores the rewritten body in <see cref="AST.DartMethodSignature"/>,
/// <see cref="AST.DartGetter"/>, etc., and the printer renders the rewritten IR
/// without needing any mapper context of its own.
/// </para>
/// <para>
/// It also spells the direct overload call sites of spec 013 (FR-017, FR-018,
/// FR-022) with the names the declaring type's Dart claim pass gave them: a
/// construction that selected a constructor overload calls its named
/// constructor (<c>Dimension.fromSize(3)</c>), and a call or method group
/// that selected a method overload names its fast path (<c>d.addX(1)</c>).
/// An overload whose declaring type the transform cannot see keeps its
/// source spelling.
/// </para>
/// </summary>
public sealed class DartIrRewriter
{
    private readonly DeclarativeMappingRegistry _registry;
    private readonly IReadOnlySet<string> _flattenedStaticClassNames;
    private readonly IDartOverloadNames _overloads;

    private readonly IReadOnlyDictionary<
        (string DeclaringType, string MemberName),
        string
    > _privateMemberRenames;

    /// <param name="registry">Declarative BCL mappings.</param>
    /// <param name="flattenedStaticClassNames">Stable full names of the static classes this target
    /// flattens into top-level functions. IR origins mark every extension helper as
    /// containerless, but Dart keeps a plain static class as a class, so the call site only
    /// loses its qualifier for the types listed here.</param>
    /// <param name="overloads">The claim results overload call sites resolve through;
    /// omitted, every call site keeps its source spelling
    /// (<see cref="NoDartOverloadNames"/>).</param>
    /// <param name="privateMemberRenames">Dart <c>_</c>-prefixed names for private module
    /// variables whose C# names did not start with an underscore.</param>
    public DartIrRewriter(
        DeclarativeMappingRegistry registry,
        IReadOnlySet<string>? flattenedStaticClassNames = null,
        IDartOverloadNames? overloads = null,
        IReadOnlyDictionary<
            (string DeclaringType, string MemberName),
            string
        >? privateMemberRenames = null
    )
    {
        _registry = registry;
        _flattenedStaticClassNames = flattenedStaticClassNames ?? new HashSet<string>();
        _overloads = overloads ?? NoDartOverloadNames.Instance;

        _privateMemberRenames = privateMemberRenames
            ?? new Dictionary<(string DeclaringType, string MemberName), string>();
    }

    public IrExpression? Rewrite(IrExpression? expression) =>
        expression is null ? null : RewriteExpression(expression);

    internal string? ConstructorNameOf(IrOverloadRef overload) =>
        _overloads.ConstructorNameOf(overload);

    public IReadOnlyList<IrStatement>? Rewrite(IReadOnlyList<IrStatement>? body)
    {
        if (body is null)
            return null;
        return body.Select(RewriteStatement).ToList();
    }

    private IrStatement RewriteStatement(IrStatement stmt) =>
        stmt switch
        {
            IrReturnStatement r => r.Value is null
                ? r
                : r with
                {
                    Value = RewriteExpression(r.Value),
                },
            IrExpressionStatement e => e with { Expression = RewriteExpression(e.Expression) },
            IrVariableDeclaration v => v.Initializer is null
                ? v
                : v with
                {
                    Initializer = RewriteExpression(v.Initializer),
                },
            IrIfStatement i => i with
            {
                Condition = RewriteExpression(i.Condition),
                Then = i.Then.Select(RewriteStatement).ToList(),
                Else = i.Else?.Select(RewriteStatement).ToList(),
            },
            IrThrowStatement t => t with { Expression = RewriteExpression(t.Expression) },
            IrLockGateCheckStatement e => e with { Gate = RewriteExpression(e.Gate) },
            IrBlockStatement b => b with
            {
                Statements = b.Statements.Select(RewriteStatement).ToList(),
            },
            IrForEachStatement f => RewriteForEach(DartUserOperatorForms.LoopOverSourceVariable(f)),
            IrForStatement f => f with
            {
                Initializers = f.Initializers.Select(RewriteStatement).ToList(),
                Condition = f.Condition is null ? null : RewriteExpression(f.Condition),
                Incrementors = f.Incrementors.Select(RewriteExpression).ToList(),
                Body = f.Body.Select(RewriteStatement).ToList(),
            },
            IrWhileStatement w => w with
            {
                Condition = RewriteExpression(w.Condition),
                Body = w.Body.Select(RewriteStatement).ToList(),
            },
            IrDoWhileStatement d => d with
            {
                Body = d.Body.Select(RewriteStatement).ToList(),
                Condition = RewriteExpression(d.Condition),
            },
            IrTryStatement t => t with
            {
                Body = t.Body.Select(RewriteStatement).ToList(),
                Catches = t.Catches?.Select(RewriteCatch).ToList(),
                Finally = t.Finally?.Select(RewriteStatement).ToList(),
            },
            IrSwitchStatement s => s with
            {
                Expression = RewriteExpression(s.Expression),
                Cases = s.Cases.Select(RewriteSwitchCase).ToList(),
            },
            IrInlineCodeStatement inlineCode => new IrExpressionStatement(
                DartInlineCodePlaceholder.Of(inlineCode.Span)
            ),
            _ => stmt,
        };

    private IrForEachStatement RewriteForEach(IrForEachStatement loop) =>
        loop with
        {
            Collection = RewriteExpression(loop.Collection),
            Body = loop.Body.Select(RewriteStatement).ToList(),
        };

    private IrCatchClause RewriteCatch(IrCatchClause c) =>
        c with
        {
            // Dart's `on T catch` has no filter and the printer keeps the native
            // clauses (extraction reports MS0001 for the filter), so it is
            // dropped here and names nothing the file would import.
            Filter = null,
            Body = c.Body.Select(RewriteStatement).ToList(),
        };

    private IrSwitchCase RewriteSwitchCase(IrSwitchCase c) =>
        c with
        {
            Labels = c.Labels.Select(label => label.MapExpressions(RewriteExpression)).ToList(),
            Body = c.Body.Select(RewriteStatement).ToList(),
        };

    private IrExpression RewriteExpression(IrExpression expr) =>
        expr switch
        {
            IrUserOperatorApplication or IrUserOperatorStore or IrUserConversion =>
                RewriteExpression(DartUserOperatorForms.SourceFormOf(expr)),
            IrCallExpression call => RewriteCall(call),
            IrBaseObjectMemberCall baseCall => baseCall with
            {
                Arguments = baseCall.Arguments.Select(RewriteArgument).ToList(),
            },
            IrMemberAccess access => RewriteMemberAccess(access),
            IrBinaryExpression b => b with
            {
                Left = RewriteExpression(b.Left),
                Right = RewriteExpression(b.Right),
            },
            IrUnaryExpression u => u with { Operand = RewriteExpression(u.Operand) },
            IrConditionalExpression c => c with
            {
                Condition = RewriteExpression(c.Condition),
                WhenTrue = RewriteExpression(c.WhenTrue),
                WhenFalse = RewriteExpression(c.WhenFalse),
            },
            IrCastExpression c => c with { Expression = RewriteExpression(c.Expression) },
            IrNumericConversion n => n with { Operand = RewriteExpression(n.Operand) },
            IrIntegerOverflow o => o with { Value = RewriteExpression(o.Value) },
            IrTypeCheck t => t with { Expression = RewriteExpression(t.Expression) },
            IrAwaitExpression a => a with { Expression = RewriteExpression(a.Expression) },
            IrYieldExpression y => y.Value is null
                ? y
                : y with
                {
                    Value = RewriteExpression(y.Value),
                },
            IrNewExpression n => RewriteNew(n),
            IrElementAccess e => e with
            {
                Target = RewriteExpression(e.Target),
                Index = RewriteExpression(e.Index),
            },
            IrSliceExpression s => s with
            {
                Target = RewriteExpression(s.Target),
                Start = s.Start is null ? null : RewriteExpression(s.Start),
                End = s.End is null ? null : RewriteExpression(s.End),
            },
            IrLetExpression l => l with
            {
                Value = RewriteExpression(l.Value),
                Body = RewriteExpression(l.Body),
            },
            IrSequenceExpression s => s with
            {
                Effects = s.Effects.Select(RewriteExpression).ToList(),
                Result = RewriteExpression(s.Result),
            },
            IrNullConditionalAccess n => n with
            {
                Receiver = RewriteExpression(n.Receiver),
                WhenNotNull = RewriteExpression(n.WhenNotNull),
            },
            IrLambdaExpression l => l with { Body = l.Body.Select(RewriteStatement).ToList() },
            IrArrayLiteral a => a with { Elements = a.Elements.Select(RewriteExpression).ToList() },
            IrArrayCreation c => c with
            {
                Length = RewriteExpression(c.Length),
                ElementDefault = RewriteExpression(c.ElementDefault),
            },
            IrTupleLiteral t => t with { Elements = t.Elements.Select(RewriteExpression).ToList() },
            IrTupleEqualityExpression te => te with
            {
                Left = RewriteExpression(te.Left),
                Right = RewriteExpression(te.Right),
            },
            IrObjectLiteral o => o with
            {
                Properties = o
                    .Properties.Select(p => (p.Name, Value: RewriteExpression(p.Value)))
                    .ToList(),
            },
            IrSpreadExpression s => s with { Expression = RewriteExpression(s.Expression) },
            IrStringInterpolation si => si with
            {
                Parts = si.Parts.Select(RewriteInterpolationPart).ToList(),
            },
            IrIsPatternExpression ip => ip with { Expression = RewriteExpression(ip.Expression) },
            IrSwitchExpression sw => sw with
            {
                Scrutinee = RewriteExpression(sw.Scrutinee),
                Arms = sw.Arms.Select(RewriteSwitchArm).ToList(),
            },
            IrWithExpression w => w with
            {
                Source = RewriteExpression(w.Source),
                Assignments = w
                    .Assignments.Select(a => a with { Value = RewriteExpression(a.Value) })
                    .ToList(),
            },
            IrThrowExpression t => t with { Expression = RewriteExpression(t.Expression) },
            IrOutArgumentCall outCall => outCall.MapExpressions(RewriteExpression),
            IrEventSubscription subscription => subscription with
            {
                Receiver = RewriteExpression(subscription.Receiver),
                Handler = RewriteExpression(subscription.Handler),
            },
            IrRuntimeHelperCall rh => rh with
            {
                Arguments = rh.Arguments.Select(RewriteExpression).ToList(),
            },
            IrTemplateExpression te => te with
            {
                Receiver = te.Receiver is null ? null : RewriteExpression(te.Receiver),
                Arguments = te.Arguments.Select(RewriteExpression).ToList(),
            },
            // The escape hatches are casts in Dart (spec 011 FR-035, FR-036), so the
            // printer's cast grouping applies to them unchanged.
            IrUnsafeCastExpression unsafeCast => new IrCastExpression(
                RewriteExpression(unsafeCast.Value),
                unsafeCast.Target
            ),
            IrAsDynamicExpression asDynamic => new IrCastExpression(
                RewriteExpression(asDynamic.Value),
                new IrUnknownTypeRef()
            ),
            // Dart has no boxes (spec 011 FR-050): the raw value.
            IrBoxExpression box => RewriteExpression(box.Value),
            IrUnboxExpression unbox => RewriteExpression(unbox.Value),
            IrTextValue text => RewriteExpression(text.Value),
            IrInlineCodeExpression inlineCode => DartInlineCodePlaceholder.Of(inlineCode.Span),
            _ => expr,
        };

    private IrInterpolationPart RewriteInterpolationPart(IrInterpolationPart part) =>
        part switch
        {
            IrInterpolationExpression ie => ie with
            {
                Expression = RewriteExpression(ie.Expression),
            },
            _ => part,
        };

    private IrSwitchArm RewriteSwitchArm(IrSwitchArm arm) =>
        arm with
        {
            WhenClause = arm.WhenClause is null ? null : RewriteExpression(arm.WhenClause),
            Result = RewriteExpression(arm.Result),
        };

    private IrExpression RewriteCall(IrCallExpression call)
    {
        var rewrittenTarget = WithFastPath(RewriteExpression(call.Target), call.Overload);
        var rewrittenArgs = call.Arguments.Select(RewriteArgument).ToList();
        var rewrittenCall = call with { Target = rewrittenTarget, Arguments = rewrittenArgs };

        if (IrToDartBclMapper.TryMapCall(rewrittenCall, _registry) is { } mapped)
            return mapped is IrCallExpression mappedCall
                ? DartEvaluationOrder.BindCall(mappedCall)
                : mapped;

        if (DartSpanMembers.IsSpanMember(call.Origin))
            return DartSpanMembers.Unlowered(call.Origin!);

        return DartEvaluationOrder.BindCall(rewrittenCall);
    }

    private IrExpression RewriteMemberAccess(IrMemberAccess access)
    {
        var rewrittenTarget = RewriteExpression(access.Target);

        var origin = ClearNoContainerUnlessFlattened(access.Origin);

        if (
            origin is { EmittedName: null }
            && _privateMemberRenames.TryGetValue(
                (origin.DeclaringTypeFullName, access.MemberName),
                out var privateName
            )
        )
        {
            origin = origin with { EmittedName = privateName };
        }

        var rewritten = access with { Target = rewrittenTarget, Origin = origin };

        var mapped = IrToDartBclMapper.TryMapMemberAccess(rewritten, _registry);
        return mapped ?? WithFastPath(rewritten, access.Overload);
    }

    /// <summary>
    /// The callee of a call or a method group that selected a dispatched
    /// method overload, renamed to the overload's claimed fast path. The
    /// fast path is the member's whole name, so a <c>[Name]</c> the origin
    /// carries no longer applies.
    /// </summary>
    private IrExpression WithFastPath(IrExpression callee, IrSelectedOverload? overload)
    {
        if (overload is null || _overloads.FastPathOf(overload.Target) is not { } fastPath)
            return callee;

        return callee switch
        {
            IrMemberAccess access => access with
            {
                MemberName = fastPath,
                Origin = access.Origin is { } origin ? origin with { EmittedName = null } : null,
            },
            IrIdentifier identifier => identifier with { Name = fastPath },
            _ => callee,
        };
    }

    /// <summary>
    /// A construction that selected a constructor overload calls its named
    /// constructor, <c>Box&lt;Object&gt;.fromValue(args)</c>, with the bound
    /// arguments in parameter order and the constructed type's arguments
    /// kept. Reordered named arguments are passed in parameter order too: the
    /// core reports the calls where that changes what C# evaluates first
    /// (<see cref="Extraction.IrExtractionContext.KeepsArgumentEvaluationOrder"/>).
    /// </summary>
    private IrExpression RewriteNew(IrNewExpression construction)
    {
        var arguments = construction.Arguments.Select(RewriteArgument).ToList();

        if (
            construction.Overload is { } overload
            && _overloads.ConstructorNameOf(overload.Target) is { } constructorName
        )
            return DartEvaluationOrder.BindNamedConstruction(
                new DartNamedConstruction(construction.Type, constructorName, arguments),
                overload.EvaluationOrder,
                construction.ExpandedParamsIndex
            );

        return DartEvaluationOrder.BindNew(construction with { Arguments = arguments });
    }

    private IrMemberOrigin? ClearNoContainerUnlessFlattened(IrMemberOrigin? origin) =>
        origin is { IsDeclaringTypeNoContainer: true }
        && !_flattenedStaticClassNames.Contains(origin.DeclaringTypeFullName)
            ? origin with
            {
                IsDeclaringTypeNoContainer = false,
            }
            : origin;

    private IrArgument RewriteArgument(IrArgument arg) =>
        arg with
        {
            Value = RewriteExpression(arg.Value),
        };
}
