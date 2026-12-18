using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Metano.Compiler.Extraction;

/// <summary>
/// Collection lookups that compare a C# tuple by value. C# tuples are equal
/// element by element, so <c>list.Contains((1, "a"))</c>, a
/// <c>HashSet&lt;(int, int)&gt;</c> or a <c>Dictionary&lt;(int, int), V&gt;</c>
/// key finds an equal tuple. The tuple lowers to a JS array, which the lowered
/// lookups (<c>Array.includes</c> / <c>indexOf</c>, a JS <c>Map</c>, the runtime
/// <c>HashSet</c>) compare by reference, so the same code finds nothing. The
/// lowering stays, but each such use reports MS0001 so the divergence is
/// never silent. The LINQ operators that compare elements or keys by default
/// (<c>Distinct</c>, <c>GroupBy</c>, <c>Contains</c>, …) report the same way (#746).
/// </summary>
public sealed partial class IrExpressionExtractor
{
    private const string GenericCollectionsNamespace = "System.Collections.Generic";

    private const string EqualityComparerInterfaceName =
        "System.Collections.Generic.IEqualityComparer<T>";

    private const string EqualityComparerClassName =
        "System.Collections.Generic.EqualityComparer<T>";

    /// <summary>
    /// The members, per generic collection type, that compare their first
    /// type argument (the element, or the dictionary key) by equality; the
    /// constructor stands for the hashed collection itself.
    /// </summary>
    private static readonly Dictionary<string, HashSet<string>> TupleSensitiveMembersByType = new(
        StringComparer.Ordinal
    )
    {
        ["List"] = ["Contains", "IndexOf", "LastIndexOf", "Remove"],
        ["IList"] = ["IndexOf"],
        ["ICollection"] = ["Contains", "Remove"],
        ["HashSet"] = [WellKnownMemberNames.InstanceConstructorName, "Add", "Contains", "Remove"],
        ["ISet"] = ["Add", "Contains", "Remove"],
        ["IReadOnlySet"] = ["Contains"],
        ["Dictionary"] =
        [
            WellKnownMemberNames.InstanceConstructorName,
            "Add",
            "ContainsKey",
            "Remove",
            "TryAdd",
            "TryGetValue",
        ],
        ["IDictionary"] = ["Add", "ContainsKey", "Remove", "TryGetValue"],
        ["IReadOnlyDictionary"] = ["ContainsKey", "TryGetValue"],
    };

    /// <summary>
    /// The LINQ operators that compare their elements or keys through
    /// <c>EqualityComparer&lt;T&gt;.Default</c> when no comparer is passed, with the index of
    /// the method type argument that is the compared type (<c>TSource</c>, or <c>TKey</c>
    /// for the grouping and keyed operators).
    /// </summary>
    private static readonly Dictionary<string, int> TupleSensitiveLinqOperators = new(
        StringComparer.Ordinal
    )
    {
        ["Contains"] = 0,
        ["Distinct"] = 0,
        ["Except"] = 0,
        ["Intersect"] = 0,
        ["Union"] = 0,
        ["SequenceEqual"] = 0,
        ["ToHashSet"] = 0,
        ["DistinctBy"] = 1,
        ["ExceptBy"] = 1,
        ["IntersectBy"] = 1,
        ["GroupBy"] = 1,
        ["ToDictionary"] = 1,
        ["ToLookup"] = 1,
        ["Join"] = 2,
        ["GroupJoin"] = 2,
    };

    /// <summary>
    /// Reports MS0001 at <paramref name="node"/> when <paramref name="method"/>
    /// is a collection lookup over a tuple element or key
    /// (<see cref="TupleSensitiveMembersByType"/>). The span searches report
    /// from <see cref="RewriteUnloweredSpanCall"/>, which knows whether the
    /// call lowers at all.
    /// TODO(#549): the divergence is the TypeScript representation of a
    /// tuple (an array compared by reference), but the check runs for every
    /// target.
    /// </summary>
    private void ReportTupleValueLookup(SyntaxNode node, IMethodSymbol? method)
    {
        if (method is null || !ComparesTupleElementInCollection(node, method))
            return;

        ReportTupleComparison(node, method);
    }

    /// <summary>
    /// The inner stages of a fused LINQ chain never reach <see cref="ExtractInvocation"/>, so
    /// each reports here; the outermost call reported there already.
    /// </summary>
    private void ReportTupleValueLookupsInInnerStages(
        IEnumerable<LinqStageSite> sites,
        InvocationExpressionSyntax outermost
    )
    {
        foreach (var site in sites.Where(site => site.Call != outermost))
            ReportTupleValueLookup(site.Call, site.Method);
    }

    private static void ReportTupleComparison(SyntaxNode node, IMethodSymbol method) =>
        ReportUnsupportedFeature(
            node,
            $"Expression '{node}' compares C# tuples by value in {LookupOwnerOf(method)}; "
                + "the tuples lower to arrays, which the emitted lookup compares by "
                + "reference, so equal tuples are not found. Use a record as the element or "
                + "key instead."
        );

    /// <summary>
    /// Whether the call compares tuple elements or keys by reference: a tuple-keyed generic
    /// collection member or LINQ operator without a custom comparer. A comparer passed to the
    /// operator or to the hashed collection's constructor decides equality instead.
    /// </summary>
    private bool ComparesTupleElementInCollection(SyntaxNode node, IMethodSymbol method) =>
        (ComparesTupleElementInGenericCollection(method) || ComparesTupleInLinq(method))
        && !SuppliesCustomComparer(node);

    private static bool ComparesTupleElementInGenericCollection(IMethodSymbol method) =>
        method.ContainingType is { TypeArguments: [var first, ..] } type
        && IsTupleOrNullableTuple(first)
        && type.ContainingNamespace?.ToDisplayString() == GenericCollectionsNamespace
        && TupleSensitiveMembersByType.TryGetValue(type.Name, out var members)
        && members.Contains(method.Name);

    /// <summary>A LINQ operator that compares tuple elements or keys by equality.</summary>
    private static bool ComparesTupleInLinq(IMethodSymbol method) =>
        method.ContainingType is { Name: nameof(Enumerable) } owner
        && owner.ContainingNamespace?.ToDisplayString() == "System.Linq"
        && TupleSensitiveLinqOperators.TryGetValue(method.Name, out var index)
        && method.TypeArguments.Length > index
        && IsTupleOrNullableTuple(method.TypeArguments[index]);

    private static bool IsTupleOrNullableTuple(ITypeSymbol type) =>
        type is INamedTypeSymbol { IsTupleType: true }
        || type
            is INamedTypeSymbol
            {
                OriginalDefinition.SpecialType: SpecialType.System_Nullable_T,
                TypeArguments: [INamedTypeSymbol { IsTupleType: true }]
            };

    /// <summary>
    /// Whether the call passes a comparer other than the default one. The argument is found by
    /// the parameter it binds to, so named arguments in any order count. It reads the argument
    /// as written and tracks no values: a variable or field holding the default comparer counts
    /// as custom.
    /// </summary>
    private bool SuppliesCustomComparer(SyntaxNode node) =>
        ArgumentsOf(_semantic.GetOperation(node)).Any(IsCustomComparerArgument);

    private static IEnumerable<IArgumentOperation> ArgumentsOf(IOperation? operation) =>
        operation switch
        {
            IInvocationOperation invocation => invocation.Arguments,
            IObjectCreationOperation creation => creation.Arguments,
            _ => [],
        };

    private static bool IsCustomComparerArgument(IArgumentOperation argument) =>
        argument.Parameter is { } parameter
        && parameter.Type.OriginalDefinition.ToDisplayString() == EqualityComparerInterfaceName
        && !IsDefaultComparer(argument.Value);

    /// <summary>
    /// The default comparer: the <c>null</c> constant (<c>null</c>, <c>default</c>, cast to the
    /// comparer type or not) or <c>EqualityComparer&lt;T&gt;.Default</c>.
    /// </summary>
    private static bool IsDefaultComparer(IOperation value) =>
        value switch
        {
            { ConstantValue: { HasValue: true, Value: null } } => true,
            IConversionOperation { OperatorMethod: null } conversion => IsDefaultComparer(
                conversion.Operand
            ),
            IPropertyReferenceOperation reference => IsEqualityComparerDefault(reference.Property),
            _ => false,
        };

    private static bool IsEqualityComparerDefault(IPropertySymbol property) =>
        property.Name == "Default"
        && property.ContainingType.OriginalDefinition.ToDisplayString()
            == EqualityComparerClassName;

    private static string LookupOwnerOf(IMethodSymbol method) =>
        IsMemoryExtensionsCall(method) ? "an array or span"
        : method.ContainingType.Name == nameof(Enumerable) ? "a LINQ operator"
        : $"a {method.ContainingType.Name}";
}
