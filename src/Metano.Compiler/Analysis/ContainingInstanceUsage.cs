using Metano.Compiler.IR;

namespace Metano.Compiler.Analysis;

/// <summary>Containing-instance requirements, closed over references to local functions.</summary>
public static class ContainingInstanceUsage
{
    /// <summary>
    /// A function needs the instance when it reads it directly or references any
    /// function that needs it. Cycles without an instance read remain non-capturing.
    /// </summary>
    public static bool Uses<T>(
        T function,
        Func<T, bool> readsInstance,
        Func<T, IEnumerable<T>> references
    )
        where T : class => Uses(function, readsInstance, references, new HashSet<T>());

    /// <summary>Instance reads in a body, including deferred nested bodies.</summary>
    public static bool Contains(IEnumerable<IrStatement> body) => body.Any(Contains);

    /// <summary>All local functions in a body, including those nested in lambdas.</summary>
    public static IEnumerable<IrLocalFunctionStatement> LocalFunctions(
        IEnumerable<IrStatement> body
    ) => body.SelectMany(LocalFunctions);

    private static bool Uses<T>(
        T function,
        Func<T, bool> readsInstance,
        Func<T, IEnumerable<T>> references,
        HashSet<T> visited
    )
        where T : class =>
        visited.Add(function)
        && (
            readsInstance(function)
            || references(function).Any(callee => Uses(callee, readsInstance, references, visited))
        );

    private static bool Contains(IrStatement statement) =>
        IrNodeChildren.ExpressionsOf(statement).Any(Contains)
        || IrNodeChildren.StatementsOf(statement).Any(Contains);

    private static bool Contains(IrExpression expression) =>
        expression
            is IrThisExpression
                or IrBaseExpression
                or IrBaseObjectMemberCall { Member: IrObjectMember.Equals }
        || expression.BoundStaticCall?.MaterializedCall is { } materialized
            && Contains(materialized)
        || IrNodeChildren.ExpressionsOf(expression).Any(Contains)
        || IrNodeChildren.StatementsOf(expression).Any(Contains);

    private static IEnumerable<IrLocalFunctionStatement> LocalFunctions(IrStatement statement) =>
        (statement is IrLocalFunctionStatement local ? new[] { local } : [])
            .Concat(LocalFunctions(IrNodeChildren.StatementsOf(statement)))
            .Concat(IrNodeChildren.ExpressionsOf(statement).SelectMany(LocalFunctions));

    private static IEnumerable<IrLocalFunctionStatement> LocalFunctions(IrExpression expression) =>
        LocalFunctions(IrNodeChildren.StatementsOf(expression))
            .Concat(IrNodeChildren.ExpressionsOf(expression).SelectMany(LocalFunctions))
            .Concat(
                expression.BoundStaticCall?.MaterializedCall is { } materialized
                    ? LocalFunctions(materialized)
                    : []
            );
}
