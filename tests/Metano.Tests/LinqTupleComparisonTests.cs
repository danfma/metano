using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// A LINQ operator that compares C# tuples by value reports MS0001, as the collection lookups
/// do: the tuples lower to arrays the runtime compares by reference (#746).
/// </summary>
public class LinqTupleComparisonTests
{
    [Test]
    [Arguments("items.Distinct().Count()")]
    [Arguments("items.GroupBy(item => item).Count()")]
    [Arguments("items.Select(item => item).Distinct().Count()")]
    [Arguments("items.DistinctBy(item => (item.Item1, item.Item2)).Count()")]
    [Arguments("items.ExceptBy(items, item => item).Count()")]
    [Arguments("items.IntersectBy(items, item => item).Count()")]
    [Arguments("items.Distinct(null).Count()")]
    [Arguments("items.Select(item => ((int, int)?)item).Distinct().Count()")]
    [Arguments("items.ToHashSet().Count")]
    [Arguments("items.ToDictionary(item => item).Count")]
    [Arguments("items.Except(items).Count()")]
    [Arguments("items.Distinct((IEqualityComparer<(int, int)>?)null).Count()")]
    [Arguments("items.Distinct(default(IEqualityComparer<(int, int)>)).Count()")]
    [Arguments("items.Distinct(EqualityComparer<(int, int)>.Default).Count()")]
    [Arguments(
        "items.Distinct((IEqualityComparer<(int, int)>)EqualityComparer<(int, int)>.Default).Count()"
    )]
    [Arguments("items.ToDictionary(comparer: null, keySelector: item => item).Count")]
    [Arguments(
        "items.ToDictionary(comparer: EqualityComparer<(int, int)>.Default, keySelector: item => item).Count"
    )]
    [Arguments(
        "items.Join(items, o => o, i => i, (o, i) => o, comparer: EqualityComparer<(int, int)>.Default).Count()"
    )]
    public async Task LinqOverTuples_ReportsTheReferenceComparison(string expression)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            using System.Collections.Generic;
            using System.Linq;

            [Transpile]
            public class Queries
            {
                public object Run(List<(int, int)> items) => {{expression}};
            }
            """
        );

        var report = diagnostics.Single(diagnostic =>
            diagnostic.Code == DiagnosticCodes.UnsupportedFeature
            && diagnostic.Message.Contains("a LINQ operator")
        );

        await Assert.That(report.Message).Contains("compares C# tuples by value");
    }

    /// <summary>
    /// <c>EqualityComparer&lt;T&gt;.Default</c> means the comparer-less overload, so the only
    /// report left is the tuple comparison: no ignored comparer and no placeholder.
    /// </summary>
    [Test]
    [Arguments(
        "items.ToDictionary(comparer: EqualityComparer<(int, int)>.Default, keySelector: item => item).Count"
    )]
    [Arguments("items.ToHashSet(EqualityComparer<(int, int)>.Default).Count")]
    public async Task TupleCollections_WithTheDefaultComparerReportOnlyTheTupleComparison(
        string expression
    )
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            using System.Collections.Generic;
            using System.Linq;

            [Transpile]
            public class Queries
            {
                public object Run(List<(int, int)> items) => {{expression}};
            }
            """
        );

        var report = diagnostics.Single(diagnostic =>
            diagnostic.Code == DiagnosticCodes.UnsupportedFeature
        );

        await Assert.That(report.Message).Contains("compares C# tuples by value");
        await Assert.That(files["queries.ts"]).DoesNotContain("throwError");
    }

    [Test]
    [Arguments("items.Distinct(same).Count()")]
    [Arguments("items.Distinct(comparer: same).Count()")]
    [Arguments("new HashSet<(int, int)>(same).Count")]
    [Arguments("new HashSet<(int, int)>(items, same).Count")]
    [Arguments("new Dictionary<(int, int), int>(comparer: same, capacity: 3).Count")]
    public async Task TupleComparisons_WithACustomComparerReportNothing(string expression)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            using System.Collections.Generic;
            using System.Linq;

            [Transpile]
            public class Queries
            {
                public int Run(List<(int, int)> items, IEqualityComparer<(int, int)> same) =>
                    {{expression}};
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEmpty();
    }

    [Test]
    [Arguments("new HashSet<(int, int)>().Count", "a HashSet")]
    [Arguments("new HashSet<(int, int)>((IEqualityComparer<(int, int)>?)null).Count", "a HashSet")]
    [Arguments("new HashSet<(int, int)>(EqualityComparer<(int, int)>.Default).Count", "a HashSet")]
    [Arguments(
        "new Dictionary<(int, int), int>(comparer: null, capacity: 3).Count",
        "a Dictionary"
    )]
    public async Task HashedConstructors_WithTheDefaultComparerReportTheReferenceComparison(
        string expression,
        string owner
    )
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            using System.Collections.Generic;

            [Transpile]
            public class Queries
            {
                public int Run() => {{expression}};
            }
            """
        );

        var report = await Assert.That(diagnostics).HasSingleItem();

        await Assert.That(report.Message).Contains($"compares C# tuples by value in {owner}");
    }
}
