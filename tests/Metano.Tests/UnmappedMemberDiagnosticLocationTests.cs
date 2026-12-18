using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// #867: a diagnostic for a member with no TypeScript mapping is reported at each use site, so
/// identical messages stay distinct entries.
/// </summary>
public class UnmappedMemberDiagnosticLocationTests
{
    [Test]
    public async Task UnmappedTemporalMember_ReportsEveryUseSite()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System;
            [assembly: TranspileAssembly]
            public static class Sites
            {
                public static string Twice(DateTime date) =>
                    date.ToLongDateString() + date.ToLongDateString();

                public static double Read(DateTime a, DateTime b)
                {
                    var first = a.TimeOfDay;
                    var second = b.TimeOfDay;

                    return first.TotalDays + second.TotalDays;
                }

                public static string Chain(DateTime date) => date.Date.ToLongDateString();
            }
            """
        );

        // Both ToLongDateString calls, each TimeOfDay read, then Date and the chained call.
        await Assert
            .That(PositionsOf(diagnostics, DiagnosticCodes.UnmappedTemporalMember))
            .IsEqualTo("9:14, 9:40, 13:23, 14:24, 19:55, 19:60");
    }

    [Test]
    public async Task UnmappedStaticAndCollectionMembers_ReportEveryUseSite()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System;
            using System.Collections.Generic;
            [assembly: TranspileAssembly]
            public static class Sites
            {
                public static int Processors() =>
                    Environment.ProcessorCount + Environment.ProcessorCount;

                public static void Trim(List<int> items)
                {
                    items.TrimExcess();
                    items.TrimExcess();
                }
            }
            """
        );

        // Both ProcessorCount reads, then each TrimExcess call.
        await Assert
            .That(PositionsOf(diagnostics, DiagnosticCodes.UnsupportedFeature))
            .IsEqualTo("10:21, 10:50, 14:15, 15:15");
    }

    [Test]
    public async Task ForEachElementConversion_ReportsTheVariableType()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System;
            [assembly: TranspileAssembly]
            public static class Sites
            {
                public static void Each(DateTime[] all)
                {
                    foreach (DateTimeOffset at in all) { }
                }
            }
            """
        );

        await Assert
            .That(PositionsOf(diagnostics, DiagnosticCodes.UnmappedTemporalMember))
            .IsEqualTo("10:18");
    }

    /// <summary>
    /// The one-based <c>line:column</c> of each diagnostic of <paramref name="code"/>, in
    /// source order.
    /// </summary>
    private static string PositionsOf(IReadOnlyList<MetanoDiagnostic> diagnostics, string code)
    {
        var positions = diagnostics
            .Where(diagnostic => diagnostic.Code == code)
            .Select(diagnostic => diagnostic.Location?.GetLineSpan().StartLinePosition)
            .OrderBy(position => position?.Line)
            .ThenBy(position => position?.Character)
            .Select(position =>
                position is { } at ? $"{at.Line + 1}:{at.Character + 1}" : "no location"
            );

        return string.Join(", ", positions);
    }
}
