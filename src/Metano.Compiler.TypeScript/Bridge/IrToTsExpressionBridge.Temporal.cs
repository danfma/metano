using Metano.Compiler.Diagnostics;
using Metano.Compiler.Extraction;
using Metano.Compiler.IR;

namespace Metano.Compiler.TypeScript.Bridge;

public static partial class IrToTsExpressionBridge
{
    private static readonly IReadOnlyDictionary<
        string,
        HashSet<string>
    > MatchingTemporalProperties = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal)
    {
        ["System.DateOnly"] = new(StringComparer.Ordinal) { "Year", "Month", "Day", "DayOfYear" },
        ["System.TimeOnly"] = new(StringComparer.Ordinal)
        {
            "Hour",
            "Minute",
            "Second",
            "Millisecond",
            "Microsecond",
            "Nanosecond",
        },
        ["System.DateTime"] = new(StringComparer.Ordinal)
        {
            "Year",
            "Month",
            "Day",
            "DayOfYear",
            "Hour",
            "Minute",
            "Second",
            "Millisecond",
            "Microsecond",
            "Nanosecond",
        },
        ["System.DateTimeOffset"] = new(StringComparer.Ordinal)
        {
            "Year",
            "Month",
            "Day",
            "DayOfYear",
            "Hour",
            "Minute",
            "Second",
            "Millisecond",
            "Microsecond",
            "Nanosecond",
        },
        ["System.TimeSpan"] = new(StringComparer.Ordinal)
        {
            "Days",
            "Hours",
            "Minutes",
            "Seconds",
            "Milliseconds",
            "Microseconds",
            "Nanoseconds",
        },
    };

    // UnmodeledBclMembers already reports these during IR extraction.
    private static readonly HashSet<(
        string Type,
        string Member
    )> ExtractorReportedTemporalMembers =
    [
        ("System.DateTime", "Kind"),
        ("System.DateTime", "ToUniversalTime"),
        ("System.DateTime", "ToLocalTime"),
    ];

    private static bool IsTemporalType(string typeName) =>
        MatchingTemporalProperties.ContainsKey(typeName);

    private static void ReportUnmappedTemporalCall(IrMemberOrigin? member) =>
        ReportUnmappedTemporalMember(member, "call", isPropertyRead: false);

    private static void ReportUnmappedTemporalRead(IrMemberOrigin? member)
    {
        // Method accesses are diagnosed by the invocation, not once again as a read.
        if (member?.ParameterTypes is null)
            ReportUnmappedTemporalMember(member, "read", isPropertyRead: true);
    }

    private static void ReportUnmappedTemporalMember(
        IrMemberOrigin? member,
        string useNoun,
        bool isPropertyRead
    )
    {
        if (
            member is null
            || !MatchingTemporalProperties.TryGetValue(
                member.DeclaringTypeFullName,
                out var matchingProperties
            )
            || ExtractorReportedTemporalMembers.Contains(
                (member.DeclaringTypeFullName, member.MemberName)
            )
            || (
                isPropertyRead && !member.IsStatic && matchingProperties.Contains(member.MemberName)
            )
        )
            return;

        ExtractionDiagnostics.Report(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Warning,
                DiagnosticCodes.UnmappedTemporalMember,
                $"'{member.DeclaringTypeFullName}.{member.MemberName}' has no supported Temporal mapping; "
                    + $"the emitted {useNoun} has no guaranteed JavaScript counterpart."
            )
        );
    }
}
