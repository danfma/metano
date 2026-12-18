using Metano.Compiler.Diagnostics;
using Metano.Compiler.Extraction;
using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;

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

    /// <summary>
    /// The diagnostic for an operator of a Temporal-backed type that C# applies where no
    /// helper call can be emitted, or <c>null</c> for any other operator.
    /// </summary>
    internal static MetanoDiagnostic? UnappliedTemporalOperator(
        IMethodSymbol method,
        UnappliedOperatorSite site,
        Location location
    )
    {
        var declaringType = method.ContainingType.ToDisplayString();

        if (!IsTemporalType(declaringType))
            return null;

        return new MetanoDiagnostic(
            MetanoDiagnosticSeverity.Warning,
            DiagnosticCodes.UnmappedTemporalMember,
            $"'{declaringType}.{method.Name}' has no supported Temporal mapping "
                + ConsequenceAt(site),
            location
        );
    }

    /// <summary>
    /// <paramref name="call"/> with the C# type it was synthesized on (an operator, or the
    /// <c>compare</c> of a relational operator) as its Temporal class.
    /// </summary>
    private static IrCallExpression WithTemporalReceiver(IrCallExpression call) =>
        call.Target
            is IrMemberAccess { Target: IrTypeReference { Namespace: "System" } type } access
        && IsSynthesizedFromOperator(call, access)
        && TemporalClassOf($"{type.Namespace}.{type.Name}") is { } temporalClass
            ? call with
            {
                Target = access with { Target = new IrTypeReference(temporalClass) },
            }
            : call;

    // C# code cannot name an `op_` method, and a written `Compare` call keeps its origin.
    private static bool IsSynthesizedFromOperator(IrCallExpression call, IrMemberAccess access) =>
        call.Origin is null
            ? access.MemberName == "compare"
            : access.MemberName.StartsWith("op_", StringComparison.Ordinal);

    private static string? TemporalClassOf(string typeName) =>
        typeName switch
        {
            "System.DateTime" => "Temporal.PlainDateTime",
            "System.DateTimeOffset" => "Temporal.ZonedDateTime",
            "System.DateOnly" => "Temporal.PlainDate",
            "System.TimeOnly" => "Temporal.PlainTime",
            "System.TimeSpan" => "Temporal.Duration",
            _ => null,
        };

    private static string ConsequenceAt(UnappliedOperatorSite site) =>
        site switch
        {
            UnappliedOperatorSite.ExpressionTree =>
                "in an expression tree: evaluating the tree applies the JavaScript operator.",
            UnappliedOperatorSite.ElementConversion =>
                "for an element of a tuple or spread: the element is emitted unconverted.",
            _ => throw new ArgumentOutOfRangeException(nameof(site), site, null),
        };

    private static void ReportUnmappedTemporalCall(IrMemberOrigin? member) =>
        ReportUnmappedTemporalMember(member, "call", isPropertyRead: false);

    private static void ReportUnmappedTemporalRead(IrMemberOrigin? member) =>
        ReportUnmappedTemporalMember(
            member,
            "read",
            isPropertyRead: member?.ParameterTypes is null
        );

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
                    + $"the emitted {useNoun} has no guaranteed JavaScript counterpart.",
                UseSiteOf(member)
            )
        );
    }
}
