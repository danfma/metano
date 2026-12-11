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
        await Assert.That(output).DoesNotContain("String.concat");
        await Assert.That(output).DoesNotContain("String.join");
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
        await Assert.That(output).DoesNotContain("String.concat");
        await Assert.That(output).DoesNotContain("String.join");
    }

    [Test]
    public async Task ObjectOperands_PrintTheirText()
    {
        var output = TranspileText(
            """
            public static string Objects(object a, object b) => string.Concat(a, b);
            public static string Many(int n, bool flag, string s, double d, char c) => string.Concat(n, flag, s, d, c);
            """
        );

        await Assert.That(output).DoesNotContain("String.concat");
        await Assert.That(output).DoesNotContain("String.join");
        await Assert.That(output).Contains(".join(\"\")");
    }

    [Test]
    public async Task Concat_ReportsNoUnmappedCall()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System.Collections.Generic;

            [Transpile]
            public static class Joiner
            {
                public static string All(IEnumerable<string> parts) => string.Concat(parts);
                public static string Pair(string a, string b) => string.Concat(a, b);
            }
            """
        );

        await Assert.That(diagnostics.Any(d => d.Code == "MS0001")).IsFalse();
    }

    private static string TranspileText(string members)
    {
        var result = TranspileHelper.Transpile(
            $$"""
            using System.Collections.Generic;
            using System.Linq;

            [Transpile]
            public static class Text
            {
            {{members}}
            }
            """
        );

        return result["text.ts"];
    }
}
