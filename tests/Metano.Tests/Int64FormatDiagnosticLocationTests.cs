using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// Where <c>MS0066</c> is reported (spec 012 FR-061, contracts/diagnostics.md):
/// at the format or <c>NumberStyles</c> argument, and at the hole for an
/// interpolation. One report per written site.
/// </summary>
public class Int64FormatDiagnosticLocationTests
{
    private const string Host = """
        using System.Globalization;
        using System.Linq;

        [Transpile]
        public class Sites
        {
            private const string Binary = "B";

            private const NumberStyles Exponent = NumberStyles.Float;

        """;

    [Test]
    [Arguments("string M(long l) => l.ToString(\"B\");", "\"B\"")]
    [Arguments("string M(ulong u) => u.ToString(\"#,##0\");", "\"#,##0\"")]
    [Arguments("string M(nint n) => n.ToString(\"B\");", "\"B\"")]
    [Arguments("string M(nuint n) => n.ToString(\"B\");", "\"B\"")]
    [Arguments("string M(long l) => l.ToString(Binary);", "Binary")]
    [Arguments("string M(long l) => l.ToString(\"B\", CultureInfo.InvariantCulture);", "\"B\"")]
    [Arguments("string M(long l) => l.ToString(format: \"B\", provider: null);", "\"B\"")]
    [Arguments("string M(long? l) => l?.ToString(\"B\");", "\"B\"")]
    [Arguments(
        "string M(long[] xs) => string.Join(\",\", xs.Select(x => x.ToString(\"B\")));",
        "\"B\""
    )]
    [Arguments("string M(long l) => $\"{l:#,##0}\";", "{l:#,##0}")]
    [Arguments("string M(ulong? u) => $\"a{u:B}b\";", "{u:B}")]
    [Arguments("string M(nint n) => $\"{n,8:B}\";", "{n,8:B}")]
    [Arguments("long M(string s) => long.Parse(s, NumberStyles.Float);", "NumberStyles.Float")]
    [Arguments("long M(string s) => long.Parse(s, Exponent, null);", "Exponent")]
    [Arguments(
        "ulong M(string s) => ulong.Parse(style: NumberStyles.Float, s: s);",
        "NumberStyles.Float"
    )]
    [Arguments(
        "bool M(string s, out long v) => long.TryParse(s, NumberStyles.Float, null, out v);",
        "NumberStyles.Float"
    )]
    [Arguments(
        "bool M(string s, out ulong v) => ulong.TryParse(s, Exponent, null, out v);",
        "Exponent"
    )]
    [Arguments("int M(string s) => int.Parse(s, NumberStyles.Float);", "NumberStyles.Float")]
    [Arguments(
        "bool M(string s, out byte v) => byte.TryParse(s, NumberStyles.Float, null, out v);",
        "NumberStyles.Float"
    )]
    public async Task ReportsAtTheFormatStyleOrHole(string member, string reportedText)
    {
        var source = Host + "    public " + member + "\n}";

        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(source);

        var location = ReportsOf(diagnostics).Single().Location;
        var line = location!.GetLineSpan().StartLinePosition;
        var lineText = WrittenLineOf(source, line.Line);

        await Assert.That(location.SourceSpan.Length).IsEqualTo(reportedText.Length);

        await Assert
            .That(lineText.Substring(line.Character, reportedText.Length))
            .IsEqualTo(reportedText);

        await Assert.That(lineText).Contains(member);
    }

    [Test]
    public async Task EachSiteOfTheSameFormat_ReportsAtItsOwnLine()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Host
                + """
                    public string M(long l) => l.ToString("B");

                    public string N(long l) => l.ToString("B");
                }
                """
        );

        var lines = ReportsOf(diagnostics)
            .Select(d => d.Location!.GetLineSpan().StartLinePosition.Line)
            .ToList();

        await Assert.That(lines).Count().IsEqualTo(2);
        await Assert.That(lines.Distinct()).Count().IsEqualTo(2);
    }

    private static IEnumerable<MetanoDiagnostic> ReportsOf(
        IEnumerable<MetanoDiagnostic> diagnostics
    ) => diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedInt64Format);

    /// <summary>The line of <paramref name="source"/> that compiled as <paramref name="line"/>.</summary>
    private static string WrittenLineOf(string source, int line) =>
        source.ReplaceLineEndings("\n").Split('\n')[line - TranspileHelper.PreludeLineCount];
}
