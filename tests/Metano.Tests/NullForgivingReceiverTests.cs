namespace Metano.Tests;

/// <summary>
/// A nullable receiver that the null-forgiving operator makes non-null keeps a
/// TypeScript non-null assertion, so strict output accepts the call or member
/// access on it (#377).
/// </summary>
public class NullForgivingReceiverTests
{
    private const string Source = """
        [Transpile, EmitInFile("probes")]
        public static class Calls
        {
            public static Func<int, int, int>? Make() => (a, b) => a + b;

            public static int Use(int h) => Make()!.Invoke(h, 31);

            public static string? Name() => "name";

            public static int Length() => Name()!.Length;
        }
        """;

    [Test]
    public async Task NullForgivenReceiver_KeepsTheNonNullAssertion()
    {
        var probes = TranspileHelper.Transpile(Source)["probes.ts"];

        await Assert.That(probes).Contains("return Calls.make()!(h, 31);");
        await Assert.That(probes).Contains("return Calls.name()!.length;");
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
    public async Task Calls_ReturnTheCSharpValues()
    {
        var files = TranspileHelper.Transpile(Source);

        var driver = """
            import { Calls } from "./probes.ts";

            console.log([Calls.use(1), Calls.length()].join(","));
            """;

        await Assert
            .That(await Support.BunTestRunner.Run(files["probes.ts"], driver))
            .IsEqualTo("32,4");
    }
}
