namespace Metano.Tests;

/// <summary>
/// A relational pattern over a <c>[StringEnum]</c> value follows the members'
/// underlying values, as in C#, instead of comparing the emitted strings
/// (#876): it lowers to a test for the members the constant selects, so
/// <c>l is &gt; Level.Low</c> keeps <c>Level.High</c> although
/// <c>"High" &lt; "Low"</c>.
/// </summary>
public class StringEnumRelationalPatternTests
{
    private const string Source = """
        #nullable enable
        using Metano.Annotations;

        [Transpile, StringEnum, EmitInFile("probes")]
        public enum Level { Low, Mid, High }

        [Transpile, StringEnum, EmitInFile("probes")]
        public enum Gap { A = 5, B = 1, C = 3 }

        [Transpile, EmitInFile("probes")]
        public static class Patterns
        {
            public static bool AboveLow(Level l) => l is > Level.Low;

            public static bool AtMostMid(Level l) => l is <= Level.Mid;

            public static bool InRange(Gap g) => g is >= Gap.C and <= Gap.A;

            public static bool AboveTop(Gap g) => g is > Gap.A;

            public static bool Edges(Level l) => l is < Level.Mid or Level.High;

            public static bool MidOnly(Level l) => l is not Level.Low and <= Level.Mid;

            public static int AfterLow(Level l)
            {
                if (l is Level.Low)
                    return 0;

                return l is <= Level.Mid ? 1 : 2;
            }

            public static string Rank(Level l) =>
                l switch
                {
                    Level.Low => "low",
                    <= Level.Mid => "mid",
                    _ => "high",
                };

            public static string RankStatement(Level l)
            {
                switch (l)
                {
                    case Level.Low:
                        return "low";
                    case <= Level.Mid:
                        return "mid";
                    default:
                        return "high";
                }
            }

            public static bool NullableAboveLow(Level? l) => l is > Level.Low;

            public static bool BoxedAboveLow(object? o) => o is > Level.Low;

            public static bool BoxedMidAboveLow(object? o) => o is Level.Mid and > Level.Low;

            public static bool BoxedAboveHigh(object? o) => o is > Level.High;

            public static string Describe(Level l) =>
                l switch
                {
                    < Level.Mid => "low",
                    _ => "high",
                };

            public static string DescribeStatement(Gap g)
            {
                switch (g)
                {
                    case <= Gap.B:
                        return "bottom";
                    case > Gap.C:
                        return "top";
                    default:
                        return "middle";
                }
            }
        }
        """;

    [Test]
    public async Task RelationalPattern_TestsTheSelectedMembers()
    {
        var probes = TranspileHelper.Transpile(Source)["probes.ts"];

        await Assert
            .That(probes)
            .Contains("return l as Level === Level.Mid || l as Level === Level.High;");
        await Assert
            .That(probes)
            .Contains("return l as Level === Level.Low || l as Level === Level.Mid;");
        await Assert.That(probes).DoesNotContain("l > Level.Low");
    }

    [Test]
    public async Task RelationalPattern_FollowsTheUnderlyingValues()
    {
        var probes = TranspileHelper.Transpile(Source)["probes.ts"];

        await Assert.That(probes).Contains("return g as Gap === Gap.A || g as Gap === Gap.C;");
    }

    [Test]
    public async Task CombinedPatterns_FoldIntoOneMemberTest()
    {
        var probes = TranspileHelper.Transpile(Source)["probes.ts"];

        await Assert
            .That(probes)
            .Contains("return l as Level === Level.Low || l as Level === Level.High;");
        await Assert.That(probes).Contains("return l as Level === Level.Mid;");
    }

    [Test]
    public async Task RelationalPattern_OverNumericEnum_StaysAComparison()
    {
        var probes = TranspileHelper.Transpile(
            """
            using Metano.Annotations;

            [Transpile, EmitInFile("probes")]
            public enum Color { Red, Green, Blue }

            [Transpile, EmitInFile("probes")]
            public static class Patterns
            {
                public static bool AboveRed(Color c) => c is > Color.Red;
            }
            """
        )["probes.ts"];

        await Assert.That(probes).Contains("return c > Color.Red;");
    }

    [Test]
    public async Task Output_TypeChecksUnderStrict()
    {
        var files = TranspileHelper.Transpile(Source);

        var (exitCode, output) = await Support.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    [Test]
    public async Task Patterns_ReturnTheCSharpValues()
    {
        var files = TranspileHelper.Transpile(Source);

        var driver = """
            import { Gap, Level, Patterns } from "./probes.ts";

            const levels = [Level.Low, Level.Mid, Level.High];
            const gaps = [Gap.B, Gap.C, Gap.A];
            const flags = (values: boolean[]) => values.map((v) => (v ? "T" : "F")).join("");

            console.log(
                [
                    `aboveLow=${flags(levels.map(Patterns.aboveLow))}`,
                    `atMostMid=${flags(levels.map(Patterns.atMostMid))}`,
                    `inRange=${flags(gaps.map(Patterns.inRange))}`,
                    `aboveTop=${flags(gaps.map(Patterns.aboveTop))}`,
                    `edges=${flags(levels.map(Patterns.edges))}`,
                    `midOnly=${flags(levels.map(Patterns.midOnly))}`,
                    `afterLow=${levels.map(Patterns.afterLow).join("")}`,
                    `rank=${levels.map(Patterns.rank).join(" ")}`,
                    `rankStatement=${levels.map(Patterns.rankStatement).join(" ")}`,
                    `nullable=${flags([null, ...levels].map(Patterns.nullableAboveLow))}`,
                    `boxed=${flags([null, "x", ...levels].map(Patterns.boxedAboveLow))}`,
                    `boxedMid=${flags([null, ...levels].map(Patterns.boxedMidAboveLow))}`,
                    `boxedAboveHigh=${flags([null, ...levels].map(Patterns.boxedAboveHigh))}`,
                    `describe=${levels.map(Patterns.describe).join(" ")}`,
                    `describeStatement=${gaps.map(Patterns.describeStatement).join(" ")}`,
                ].join("\n")
            );
            """;

        await Assert
            .That(await Support.BunTestRunner.Run(files["probes.ts"], driver))
            .IsEqualTo(
                """
                aboveLow=FTT
                atMostMid=TTF
                inRange=FTT
                aboveTop=FFF
                edges=TFT
                midOnly=FTF
                afterLow=012
                rank=low mid high
                rankStatement=low mid high
                nullable=FFTT
                boxed=FFFTT
                boxedMid=FFTF
                boxedAboveHigh=FFFF
                describe=low high high
                describeStatement=bottom middle top
                """
            );
    }
}
