namespace Metano.Compiler.IR;

/// <summary>
/// A semantic statement in the IR.
/// </summary>
public abstract record IrStatement
{
    /// <summary>
    /// Where the statement came from in the C# source, for a target that
    /// reports a diagnostic while it renders the statement; <c>null</c> for a
    /// statement the core synthesized. Not part of the statement's equality.
    /// </summary>
    public IrSourceSpan? Span { get; init; }

    public virtual bool Equals(IrStatement? other) =>
        other is not null && EqualityContract == other.EqualityContract;

    public override int GetHashCode() => EqualityContract.GetHashCode();
}

/// <summary>
/// An expression used as a statement.
/// </summary>
public sealed record IrExpressionStatement(IrExpression Expression) : IrStatement;

/// <summary>
/// A <c>return</c> statement.
/// </summary>
public sealed record IrReturnStatement(IrExpression? Value = null) : IrStatement;

/// <summary>
/// A local variable declaration.
/// </summary>
/// <param name="InferredType">The compiler-inferred type of a <c>var</c> local,
/// whose <see cref="Type"/> stays <c>null</c>; used when a backend must
/// declare the local ahead of its initializer.</param>
/// <param name="AssignedInWhenGuard">The declaration has no initializer and the
/// local is assigned by an <c>is</c> pattern in a <c>when</c> guard of a
/// <c>switch</c> section that reads it. A backend that runs guards outside the
/// section's control flow (as a closure) must assert the local is definitely
/// assigned before the body reads it.</param>
public sealed record IrVariableDeclaration(
    string Name,
    IrTypeRef? Type,
    IrExpression? Initializer,
    bool IsConst = false,
    bool AssignedInWhenGuard = false,
    IrTypeRef? InferredType = null,
    bool AssignedMaybeNull = false
) : IrStatement
{
    /// <summary>
    /// The local is the resource of a C# <c>using</c> declaration or statement, kept as a
    /// declaration (FR-111): it is disposed through <c>IDisposable</c> when its scope
    /// exits, in reverse declaration order, and skipped when <c>null</c>. Set only for a
    /// target that declares such locals natively (<c>IrExtractionContext.EmitsUsingDeclarations</c>);
    /// otherwise the <c>using</c> is lowered to <c>try</c>/<c>finally</c>.
    /// </summary>
    public bool IsUsing { get; init; }
}

/// <summary>
/// A deconstructing variable declaration — <c>var (a, b) = expr;</c>. Each
/// element is a bound name, a discard (<see cref="IrDeconstructionElement.Name"/>
/// null) or a nested deconstruction of its part
/// (<see cref="IrDeconstructionElement.Nested"/>). The parts are read by
/// position (a tuple, an array, a <c>[JsTuple]</c> record, the multi-value
/// result of an <see cref="IrOutArgumentCall"/>) unless <see cref="Members"/>
/// names the member each one reads (a record's synthesized
/// <c>Deconstruct</c>). A JS target lowers it to a destructuring binding
/// (<c>const [a, b] = expr</c>, <c>const { x: a, y: b } = expr</c>).
/// </summary>
/// <param name="Elements">The binding slots, in declaration order.</param>
/// <param name="Initializer">The right-hand side that produces the deconstructed value.</param>
/// <param name="IsConst">True when no bound local is reassigned (mirrors
/// <see cref="IrVariableDeclaration.IsConst"/>); false promotes the binding to <c>let</c>.</param>
/// <param name="IsAssignment">True when the named locals are declared earlier
/// (a switch-section local hoisted ahead of its switch, #755), so the
/// statement stores into them (<c>[a, b] = expr</c>) instead of declaring
/// them.</param>
public sealed record IrTupleDeconstruction(
    IReadOnlyList<IrDeconstructionElement> Elements,
    IrExpression Initializer,
    bool IsConst = true,
    bool IsAssignment = false
) : IrStatement
{
    /// <summary>
    /// The member each element reads, in element order, or <c>null</c> to
    /// read the elements by position.
    /// </summary>
    public IReadOnlyList<IrPositionalElementMember>? Members { get; init; }

    /// <summary>
    /// The type of the deconstructed value when the extractor resolved it,
    /// so a target whose tuples are not arrays (a Dart record) can tell how
    /// to take it apart; <c>null</c> when unknown.
    /// </summary>
    public IrTypeRef? ValueType { get; init; }

    /// <summary>The locals the declaration binds, nested ones included.</summary>
    public IEnumerable<string> BoundNames => IrDeconstructionElement.BoundNamesOf(Elements);
}

/// <summary>
/// One slot of an <see cref="IrTupleDeconstruction"/>. A null
/// <paramref name="Name"/> denotes a discard (<c>_</c>) — an empty hole in the
/// emitted pattern that binds nothing — or, with <see cref="Nested"/> set, a
/// part taken apart in turn.
/// </summary>
/// <param name="Name">The bound local name, or null for a discard or a nested part.</param>
/// <param name="Type">The optional declared element type (usually null for <c>var</c>).</param>
public sealed record IrDeconstructionElement(string? Name, IrTypeRef? Type = null)
{
    /// <summary>
    /// The deconstruction of this slot's part (<c>var (a, (b, c)) = …</c>),
    /// or <c>null</c> for a bound name or a discard.
    /// </summary>
    public IrNestedDeconstruction? Nested { get; init; }

    /// <summary>The locals <paramref name="elements"/> bind, nested ones included.</summary>
    public static IEnumerable<string> BoundNamesOf(IEnumerable<IrDeconstructionElement> elements) =>
        BoundElementsOf(elements).Select(element => element.Name!);

    /// <summary>
    /// The elements of <paramref name="elements"/> that bind a local, nested ones
    /// included: each has a <see cref="Name"/>.
    /// </summary>
    public static IEnumerable<IrDeconstructionElement> BoundElementsOf(
        IEnumerable<IrDeconstructionElement> elements
    ) =>
        elements.SelectMany(element =>
            element.Nested is { } nested ? BoundElementsOf(nested.Elements)
            : element.Name is not null ? [element]
            : []
        );
}

/// <summary>
/// The nested deconstruction of one part of an
/// <see cref="IrTupleDeconstruction"/>, with the same reading rules: by
/// position, or by the member <see cref="Members"/> names for each element.
/// </summary>
public sealed record IrNestedDeconstruction(
    IReadOnlyList<IrDeconstructionElement> Elements,
    IReadOnlyList<IrPositionalElementMember>? Members = null
);

/// <summary>
/// An <c>if</c> statement with optional <c>else</c> branch.
/// </summary>
public sealed record IrIfStatement(
    IrExpression Condition,
    IReadOnlyList<IrStatement> Then,
    IReadOnlyList<IrStatement>? Else = null
) : IrStatement;

/// <summary>
/// A <c>switch</c> statement.
/// </summary>
public sealed record IrSwitchStatement(IrExpression Expression, IReadOnlyList<IrSwitchCase> Cases)
    : IrBreakableStatement;

/// <summary>
/// A section of a <c>switch</c> statement: one or more labels sharing a body.
/// </summary>
/// <param name="Labels">The section's labels in source order — constants,
/// patterns (with their <c>when</c> guards) and <c>default</c>, which may sit
/// anywhere among them.</param>
/// <param name="Body">Statements in this section.</param>
public sealed record IrSwitchCase(
    IReadOnlyList<IrCaseLabel> Labels,
    IReadOnlyList<IrStatement> Body
);

/// <summary>
/// A <c>throw</c> statement.
/// </summary>
public sealed record IrThrowStatement(IrExpression Expression) : IrStatement;

/// <summary>
/// The check a C# <c>lock</c> runs on its gate before the body: a <c>null</c>
/// <see cref="Gate"/> throws, without running the body. No lock is taken — the
/// generated code runs on a single thread.
/// </summary>
/// <param name="Gate">The expression the <c>lock</c> names, evaluated once.</param>
/// <param name="NullGateException">The CLR type name of the exception .NET throws for a
/// <c>null</c> gate.</param>
/// <param name="NullGateParameter">The parameter name that exception reports, or
/// <c>null</c> when it has none.</param>
public sealed record IrLockGateCheckStatement(
    IrExpression Gate,
    string NullGateException,
    string? NullGateParameter
) : IrStatement;

/// <summary>
/// A <c>throw;</c> statement: rethrows the exception the innermost enclosing
/// catch clause caught, whatever the clause's variable holds by then.
/// </summary>
public sealed record IrRethrowStatement() : IrStatement;

/// <summary>
/// A <c>foreach</c> / <c>for..of</c> loop.
/// </summary>
public sealed record IrForEachStatement(
    string Variable,
    IrTypeRef? VariableType,
    IrExpression Collection,
    IReadOnlyList<IrStatement> Body
) : IrBreakableStatement
{
    /// <summary>
    /// The static type of the enumerated expression, <c>null</c> when
    /// unknown: a target lowers a loop over a <c>List&lt;T&gt;</c> to its own
    /// indexed form (spec 011 FR-057).
    /// </summary>
    public IrTypeRef? CollectionType { get; init; }

    /// <summary>
    /// <c>await foreach</c>: the loop enumerates an asynchronous sequence and
    /// awaits each step.
    /// </summary>
    public bool IsAwait { get; init; }
}

/// <summary>
/// A <c>for</c> loop.
/// </summary>
/// <param name="Initializers">The header's initializer section, in source
/// order: one <see cref="IrVariableDeclaration"/> per declarator of
/// <c>for (int i = 0, j = n; …)</c>, or one <see cref="IrExpressionStatement"/>
/// per expression of <c>for (i = 0, j = n; …)</c>. Empty when the section is.
/// A declaration is per-iteration, as in C#: a closure made in the body keeps
/// the value its own iteration saw, so a backend must not share one variable
/// across iterations.</param>
/// <param name="Condition">The loop condition, or null when omitted.</param>
/// <param name="Incrementors">The header's iterator expressions, in source
/// order (<c>i++, j--</c>). Empty when the section is.</param>
/// <param name="Body">The loop body.</param>
public sealed record IrForStatement(
    IReadOnlyList<IrStatement> Initializers,
    IrExpression? Condition,
    IReadOnlyList<IrExpression> Incrementors,
    IReadOnlyList<IrStatement> Body
) : IrBreakableStatement;

/// <summary>
/// A <c>while</c> loop.
/// </summary>
public sealed record IrWhileStatement(IrExpression Condition, IReadOnlyList<IrStatement> Body)
    : IrBreakableStatement;

/// <summary>
/// A <c>do..while</c> loop.
/// </summary>
public sealed record IrDoWhileStatement(IReadOnlyList<IrStatement> Body, IrExpression Condition)
    : IrBreakableStatement;

/// <summary>
/// A <c>try..catch..finally</c> statement.
/// </summary>
public sealed record IrTryStatement(
    IReadOnlyList<IrStatement> Body,
    IReadOnlyList<IrCatchClause>? Catches = null,
    IReadOnlyList<IrStatement>? Finally = null
) : IrStatement;

/// <summary>
/// A catch clause in a try statement.
/// </summary>
/// <param name="ExceptionType">The caught exception type, if any.</param>
/// <param name="VariableName">The exception variable name, if any.</param>
/// <param name="Body">Catch body statements.</param>
/// <param name="Filter">The <c>when (…)</c> exception filter, if any: the
/// clause handles the exception only when it holds, and the next clause is
/// tried otherwise. It may read <paramref name="VariableName"/>.</param>
public sealed record IrCatchClause(
    IrTypeRef? ExceptionType,
    string? VariableName,
    IReadOnlyList<IrStatement> Body,
    IrExpression? Filter = null
)
{
    /// <summary>
    /// Whether the clause's type accepts every exception: a general
    /// <c>catch</c>, or <c>catch (System.Exception)</c>.
    /// </summary>
    public bool AcceptsEveryExceptionType =>
        ExceptionType is null or IrNamedTypeRef { Name: "Exception", Namespace: "System" };

    /// <summary>
    /// Whether the clause handles every exception that reaches it: it accepts
    /// every exception and has no filter, so no later clause is ever tried.
    /// </summary>
    public bool IsUnconditional => AcceptsEveryExceptionType && Filter is null;

    /// <summary>
    /// The clauses C# can reach, in order: up to the first unconditional one,
    /// which takes every exception, so the ones after it are never tried.
    /// </summary>
    public static IEnumerable<IrCatchClause> Reachable(IEnumerable<IrCatchClause> clauses)
    {
        foreach (var clause in clauses)
        {
            yield return clause;

            if (clause.IsUnconditional)
                yield break;
        }
    }
}

/// <summary>
/// A statement a <c>break</c> leaves: a loop or a <c>switch</c>. C# 15 lets a
/// label name it (<c>outer: for (…)</c>) so a nested <c>break outer;</c> /
/// <c>continue outer;</c> targets it; every target has a native equivalent
/// (a JavaScript or Dart label on the same statement).
/// </summary>
public abstract record IrBreakableStatement : IrStatement
{
    /// <summary>The C# label on the statement, or <c>null</c> when it has none.</summary>
    public string? Label { get; init; }
}

/// <summary>
/// A <c>break</c> statement.
/// </summary>
/// <param name="Label">The label of the statement it leaves (<c>break outer;</c>),
/// or <c>null</c> for the innermost one.</param>
public sealed record IrBreakStatement(string? Label = null) : IrStatement;

/// <summary>
/// A <c>continue</c> statement.
/// </summary>
/// <param name="Label">The label of the loop it continues (<c>continue outer;</c>),
/// or <c>null</c> for the innermost one.</param>
public sealed record IrContinueStatement(string? Label = null) : IrStatement;

/// <summary>
/// A <c>yield break</c> statement (terminates an iterator).
/// </summary>
public sealed record IrYieldBreakStatement() : IrStatement;

/// <summary>
/// A block of statements (scoped).
/// </summary>
public sealed record IrBlockStatement(IReadOnlyList<IrStatement> Statements) : IrStatement;

/// <summary>
/// A comment of a C# block that holds no statement (#815). It runs nothing. Extraction
/// emits it only in place of such a block's statements, for a target that sets
/// <c>IrExtractionContext.KeepsEmptyBlockComments</c>; later lowering may put statements
/// beside it (constructor field stores, the <c>foreach</c> element binding).
/// </summary>
/// <param name="Lines">The lines of the comment as the source wrote it. The delimiters are
/// C#'s (<c>//</c>, <c>/* */</c> and their documentation forms), which TypeScript and Dart
/// share.</param>
public sealed record IrCommentStatement(IReadOnlyList<string> Lines) : IrStatement;
