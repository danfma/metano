namespace Metano.Compiler.IR;

/// <summary>
/// Strongly-typed catalog of LINQ operators the pipe-form lowering
/// supports. Each value maps 1:1 to a function exported from
/// <c>metano-runtime/system/linq</c> and to a Roslyn method name on
/// <c>System.Linq.Enumerable</c> / <c>System.Linq.Queryable</c>.
/// <para>
/// The two-way translation lives in helpers attached to this enum so the
/// extractor (Roslyn name → enum) and the bridge (enum → emitted name)
/// share a single source of truth — no string typos can creep in.
/// </para>
/// </summary>
public enum IrLinqOperator
{
    // ── Composition (lazy) ──
    Where,
    Select,
    SelectMany,
    OrderBy,
    OrderByDescending,
    ThenBy,
    ThenByDescending,
    GroupBy,
    Join,
    Take,
    Skip,
    TakeWhile,
    SkipWhile,
    Distinct,
    DistinctBy,
    Concat,
    Union,
    Intersect,
    Except,
    Append,
    Prepend,
    Reverse,
    Zip,
    DefaultIfEmpty,

    // ── Terminals (eager) ──
    ToArray,
    ToList,
    ToMap,
    ToSet,
    ToLookup,
    SequenceEqual,
    First,
    FirstOrDefault,
    Last,
    LastOrDefault,
    Single,
    SingleOrDefault,
    Any,
    All,
    Count,
    Sum,
    Min,
    Max,
    MinBy,
    MaxBy,
    Average,
    Contains,
    Aggregate,
    ElementAt,
    ElementAtOrDefault,
}

/// <summary>
/// Lowering of a full C# LINQ chain into the pipe form
/// <c>linq(source, op1(...), op2(...), opN(...))</c>. Built by the
/// extractor when it sees the outermost call of a chain whose every
/// stage is a known <see cref="IrLinqOperator"/>; consumed by the
/// TypeScript bridge as a single <c>linq()</c> invocation.
/// </summary>
/// <param name="Source">The chain root — first non-LINQ receiver.</param>
/// <param name="Stages">Ordered list of LINQ stages from outermost
/// receiver-to-terminal direction. The bridge emits one TS call per
/// entry inside the surrounding <c>linq(...)</c> wrapper.</param>
public sealed record IrLinqChain(IrExpression Source, IReadOnlyList<IrLinqStage> Stages)
    : IrExpression
{
    /// <summary>
    /// The type the chain evaluates to, when extraction knew it: a target
    /// that carries collection type arguments reads the constructed collection
    /// of a <c>ToList()</c> / <c>ToDictionary()</c> / <c>ToHashSet()</c> terminal.
    /// </summary>
    public IrTypeRef? ResultType { get; init; }
}

/// <summary>
/// Single stage of an <see cref="IrLinqChain"/>. Each stage carries the
/// operator identity, the lowered argument IR (lambdas, literals, etc),
/// an optional <see cref="IrQueryableMeta"/> populated by the
/// expression-tree walker (Phase B / #31; Phase A leaves
/// <see cref="Queryable"/> null on every stage) and, for a numeric stage
/// over 64-bit values, their <see cref="IrLinqSixtyFourBitValues"/>, and for
/// the other <c>Sum</c> / <c>Average</c> / <c>Min</c> / <c>Max</c> /
/// <c>MinBy</c> / <c>MaxBy</c> stages their <see cref="IrLinqAggregateValues"/>.
/// <see cref="Arguments"/> are bound to the stage method's parameters: one
/// per parameter the call passes, in parameter order, whatever order named
/// arguments were written in (#632).
/// </summary>
public sealed record IrLinqStage(
    IrLinqOperator Operator,
    IReadOnlyList<IrExpression> Arguments,
    IrQueryableMeta? Queryable = null,
    IrLinqSixtyFourBitValues? SixtyFourBitValues = null,
    IrLinqAggregateValues? AggregateValues = null
)
{
    /// <summary>
    /// The positions of <see cref="Arguments"/> in the order C# evaluates
    /// them, when named arguments set that order apart from parameter order
    /// and it can be observed (spec 013 FR-017, the rule of
    /// <see cref="IrCallExpression.EvaluationOrder"/>); <c>null</c> when the
    /// stage evaluates its arguments as it passes them.
    /// </summary>
    public IReadOnlyList<int>? EvaluationOrder { get; init; }
}

/// <summary>
/// The 64-bit values a numeric stage works on (spec 012 FR-036, FR-041):
/// the values a <c>Sum</c>, <c>Average</c>, <c>Min</c> or <c>Max</c>
/// aggregates (<c>long</c>, <c>long?</c>, <c>ulong</c>, …), or the
/// <c>long</c> count of a <c>LongCount</c>, so a target that represents
/// them apart from other numbers can pick its terminal.
/// </summary>
public sealed record IrLinqSixtyFourBitValues(IrNumericKind Kind, bool IsNullable);

/// <summary>
/// What a <c>Sum</c>, <c>Average</c>, <c>Min</c>, <c>Max</c>, <c>MinBy</c> or
/// <c>MaxBy</c> stage over values that are not 64-bit integers needs to
/// match .NET (#618, #657): a target that represents <c>decimal</c> apart
/// from other numbers picks its own sum and average, and one whose
/// <c>null</c> is not an empty sequence's error picks its nullable variant.
/// </summary>
/// <param name="IsDecimal">The stage aggregates <c>decimal</c> values.</param>
/// <param name="EmptyIsNull">
/// An empty sequence, or one with no value, gives <c>null</c> instead of
/// throwing: the result is a <c>Nullable&lt;T&gt;</c> or a reference type (the
/// element type, for <c>MinBy</c> / <c>MaxBy</c>).
/// </param>
public sealed record IrLinqAggregateValues(bool IsDecimal, bool EmptyIsNull);

/// <summary>
/// Compiler-side bundle threaded into a stage's
/// <see cref="IrLinqStage.Queryable"/> field when an opt-in queryable
/// surface is detected. <see cref="Tree"/> is the IR expression tree
/// for the lambda body; <see cref="Captures"/> names every closure
/// capture the body references so the bridge can emit a runtime lookup
/// table on the consumer side. Both halves land in the runtime
/// <c>QueryableMeta</c> shape (<see cref="ExprTree"/> + <c>captures</c>
/// record) on the TypeScript output.
/// </summary>
public sealed record IrQueryableMeta(
    IrExprTreeNode Tree,
    IReadOnlyList<IrQueryableCapture>? Captures = null
);

/// <summary>
/// One captured value referenced from inside a lambda body. With <see cref="MemberName"/>
/// set, the capture is an object holding <see cref="Value"/> under that member alone: a
/// member of a module-shaped class, which has no runtime object of its own. With
/// <see cref="ReadsLive"/> set, <see cref="Value"/> is a module variable, read again each
/// time the capture is read, as the closure reads it.
/// </summary>
public sealed record IrQueryableCapture(
    string Name,
    IrExpression Value,
    IrTypeRef? Type,
    string? MemberName = null,
    bool ReadsLive = false
);
