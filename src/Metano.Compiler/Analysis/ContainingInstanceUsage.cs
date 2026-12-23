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
        where T : class =>
        Uses(
            function,
            readsInstance,
            references,
            new HashSet<T>(ReferenceEqualityComparer.Instance)
        );

    /// <summary>Instance reads in a body, including deferred nested bodies.</summary>
    public static bool Contains(IEnumerable<IrStatement> body) => body.Any(Contains);

    /// <summary>Only a class parameter's descriptor is read from the containing instance.</summary>
    public static bool RequiresInstance(IrTypeParameterScope scope) =>
        scope == IrTypeParameterScope.Instance;

    /// <summary>All local functions in a body, including those nested in lambdas.</summary>
    public static IEnumerable<IrLocalFunctionStatement> LocalFunctions(
        IEnumerable<IrStatement> body
    ) => body.SelectMany(LocalFunctions);

    /// <summary>Source identities requiring the instance, closed over symbol-resolved references.</summary>
    public static HashSet<string> CapturingDeclarations(IEnumerable<IrStatement> body)
    {
        var functions = LocalFunctions(body).ToList();

        var declarations = functions
            .GroupBy(local => local.DeclarationId)
            .ToDictionary(group => group.Key, group => group.ToArray());

        return functions
            .Where(function =>
                Uses(
                    function,
                    local => Contains(local.Function.Body ?? []),
                    local =>
                        local
                            .ReferencedDeclarationIds.Where(declarations.ContainsKey)
                            .SelectMany(id => declarations[id])
                )
            )
            .Select(local => local.DeclarationId)
            .ToHashSet(StringComparer.Ordinal);
    }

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
        (
            statement is IrSwitchStatement selection
            && selection
                .Cases.SelectMany(c => c.Labels)
                .OfType<IrPatternCaseLabel>()
                .SelectMany(label => RuntimeTypesOf(label.Pattern))
                .Any(ReadsInstanceArgument)
        )
        || IrNodeChildren.ExpressionsOf(statement).Any(Contains)
        || IrNodeChildren.StatementsOf(statement).Any(Contains);

    private static bool Contains(IrExpression expression) =>
        expression
            is IrThisExpression
                or IrBaseExpression
                or IrBaseObjectMemberCall { Member: IrObjectMember.Equals }
        || RuntimeTypesOf(expression).Any(ReadsInstanceArgument)
        || expression.BoundStaticCall?.MaterializedCall is { } materialized
            && Contains(materialized)
        || IrNodeChildren.ExpressionsOf(expression).Any(Contains)
        || IrNodeChildren.StatementsOf(expression).Any(Contains);

    private static IEnumerable<IrTypeRef> RuntimeTypesOf(IrExpression expression) =>
        expression switch
        {
            IrReifiedDefaultExpression defaultValue => [defaultValue.Type],
            IrTypeOfExpression typeOf => [typeOf.Type],
            IrTypeCheck typeCheck => [typeCheck.Type],
            IrCastExpression { IsAssertion: false, ReferenceConversion: not null } cast =>
            [
                cast.TargetType,
            ],
            IrNewExpression creation =>
            [
                .. creation.Type is IrTypeParameterRef ? new[] { creation.Type } : [],
                .. creation.ReifiedTypeArguments ?? [],
            ],
            IrCallExpression call => call.ReifiedTypeArguments ?? [],
            IrIsPatternExpression pattern => RuntimeTypesOf(pattern.Pattern),
            IrSwitchExpression selection => selection.Arms.SelectMany(arm =>
                RuntimeTypesOf(arm.Pattern)
            ),
            _ => [],
        };

    private static IEnumerable<IrTypeRef> RuntimeTypesOf(IrPattern pattern) =>
        pattern switch
        {
            IrTypePattern type => [type.Type],
            IrPropertyPattern property => (property.Type is { } type ? new[] { type } : []).Concat(
                property.Subpatterns.SelectMany(subpattern => RuntimeTypesOf(subpattern.Pattern))
            ),
            IrPositionalPattern positional => (
                positional.Type is { } type ? new[] { type } : []
            ).Concat(positional.Elements.SelectMany(RuntimeTypesOf)),
            IrLogicalPattern logical => RuntimeTypesOf(logical.Left)
                .Concat(logical.Right is { } right ? RuntimeTypesOf(right) : []),
            IrListPattern list => list
                .Elements.SelectMany(RuntimeTypesOf)
                .Concat(list.SlicePattern is { } slice ? RuntimeTypesOf(slice) : []),
            _ => [],
        };

    private static bool ReadsInstanceArgument(IrTypeRef type) =>
        type switch
        {
            IrTypeParameterRef parameter => RequiresInstance(parameter.Scope),
            IrNamedTypeRef named => named.TypeArguments?.Any(ReadsInstanceArgument) ?? false,
            IrCollectionTypeRef collection => collection.TypeArguments.Any(ReadsInstanceArgument),
            IrArrayTypeRef array => ReadsInstanceArgument(array.ElementType),
            IrNullableTypeRef nullable => ReadsInstanceArgument(nullable.Inner),
            _ => false,
        };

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
