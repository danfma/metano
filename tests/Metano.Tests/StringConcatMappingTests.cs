using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// Lowering of <c>string.Concat</c> (#879) onto the <c>string.Join("", values)</c> mapping:
/// JS has no static <c>String.concat</c>, so a call emitted by name threw <c>TypeError</c>.
/// Separate operands become an array literal; an array passes through and any other
/// enumerable is spread into one, as for <c>string.Join</c>.
/// </summary>
public class StringConcatMappingTests
{
    [Test]
    public async Task FixedStringOverloads_JoinAnArrayLiteral()
    {
        var output = TranspileText(
            """
            public static string Pair(string a, string b) => string.Concat(a, b);
            public static string Triple(string a, string? b, string c) => string.Concat(a, b, c);
            public static string Quad(string a, string b, string c, string d) => string.Concat(a, b, c, d);
            """
        );

        await Assert.That(output).Contains("return [a, b].join(\"\");");
        await Assert.That(output).Contains("return [a, b, c].join(\"\");");
        await Assert.That(output).Contains("return [a, b, c, d].join(\"\");");
        await Assert.That(output).DoesNotContain("String.concat(");
    }

    [Test]
    public async Task Collections_JoinLikeStringJoin()
    {
        var output = TranspileText(
            """
            public static string All(IEnumerable<string> parts) => string.Concat(parts);
            public static string Array(string[] parts) => string.Concat(parts);
            public static string Reversed(string s) => string.Concat(s.Reverse());
            """
        );

        await Assert.That(output).Contains("return [...parts].join(\"\");");
        await Assert.That(output).Contains("return parts.join(\"\");");
        await Assert.That(output).Contains("return [...linq(s, reverse())].join(\"\");");
        await Assert.That(output).DoesNotContain("String.concat(");
    }

    [Test]
    public async Task ObjectOperands_PrintTheirDotNetText()
    {
        var output = TranspileText(
            """
            public static string Objects(object a, object b) => string.Concat(a, b);
            public static string Many(int n, bool flag, string s, double d, char c) => string.Concat(n, flag, s, d, c);
            """
        );

        await Assert.That(output).Contains("formatBoolean(flag)");
        await Assert.That(output).Contains("formatDouble(d)");
        await Assert.That(output).Contains("objectText(a ");
        await Assert.That(output).DoesNotContain("String(a)");
    }

    [Test]
    public async Task NullableOperandsInObjectSlots_JoinWithoutStringConversion()
    {
        var output = TranspileText(
            """
            public static string WithText(int n, string? s) => string.Concat(n, s);
            public static string Number(int? n) => string.Concat(n, "x");
            """
        );

        await Assert.That(output).Contains("return [n, s].join(\"\");");
        await Assert.That(output).Contains("return [n, \"x\"].join(\"\");");
        await Assert.That(output).DoesNotContain("String(");
    }

    [Test]
    public async Task GenericAndSpanCollections_MapEachElementText()
    {
        var output = TranspileText(
            """
            public static string Flags(IEnumerable<bool> flags) => string.Concat(flags);
            public static string Span(bool b, int n) => string.Concat([b, n]);
            """
        );

        await Assert
            .That(output)
            .Contains("[...flags].map((item: boolean) => formatBoolean(item)).join(\"\")");
        await Assert
            .That(output)
            .Contains(".map((item: Object | null) => objectText(item ?? \"\")).join(\"\")");
    }

    [Test]
    public async Task Concat_ReportsNoUnmappedCall()
    {
        var diagnostics = Diagnostics(
            """
            public static string All(IEnumerable<string> parts) => string.Concat(parts);
            public static string Pair(string a, string b) => string.Concat(a, b);
            """
        );

        await Assert.That(diagnostics.Any(d => d.Code == "MS0001")).IsFalse();
    }

    /// <summary>
    /// A <c>ReadOnlySpan&lt;char&gt;</c> operand is the string it views (spec 011
    /// FR-059), so its overloads join the strings; a <c>Span&lt;char&gt;</c>
    /// operand, which no overload takes, reports where C# converts it.
    /// </summary>
    [Test]
    public async Task ReadOnlyCharSpanOverloads_JoinTheStrings()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Source(
                """
                public static string Spans(string a, string b) => string.Concat(a.AsSpan(), b.AsSpan());
                """
            )
        );

        await Assert.That(diagnostics.Any(d => d.Code == "MS0001")).IsFalse();
        await Assert.That(files["text.ts"]).Contains("return [a, b].join(\"\");");
    }

    [Test]
    public async Task WritableCharSpanOperands_Report()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Source(
                """
                public static string Spans(char[] a, char[] b) => string.Concat(new Span<char>(a), new Span<char>(b));
                """
            )
        );

        var reports = diagnostics
            .Where(d => d.Message.Contains("views chars that are not a string"))
            .ToList();

        await Assert.That(reports.Count).IsEqualTo(2);
        await Assert.That(reports.All(d => d.Code == "MS0001")).IsTrue();

        await Assert
            .That(reports.All(d => d.Severity == MetanoDiagnosticSeverity.Warning))
            .IsTrue();

        await Assert
            .That(files["text.ts"])
            .Contains("throwError(new Error(\"Unsupported expression: CharSpanOverChars\"))");
    }

    private static IReadOnlyList<MetanoDiagnostic> Diagnostics(string members) =>
        TranspileHelper.TranspileWithDiagnostics(Source(members)).Diagnostics;

    private static string TranspileText(string members) =>
        TranspileHelper.Transpile(Source(members))["text.ts"];

    private static string Source(string members) =>
        $$"""
            using System;
            using System.Collections.Generic;
            using System.Linq;

            [Transpile]
            public static class Text
            {
            {{members}}
            }
            """;
}
