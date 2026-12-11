namespace Metano.Tests;

/// <summary>
/// Every member that overrides an emitted base member carries the TypeScript
/// <c>override</c> modifier: methods, computed getters, auto-properties over
/// per-class backing fields, hand-written accessors and a single overridden
/// accessor, so the output compiles under <c>noImplicitOverride</c>; a class
/// with no emitted base keeps none (#342, #385).
/// </summary>
public class OverrideModifierCoverageTests
{
    private const string Source = """
        [Transpile, EmitInFile("probes")]
        public static class Trace
        {
            public static int Next(string s) => s.Length;
        }

        [Transpile, EmitInFile("probes")]
        public class VBase
        {
            public virtual int M() => 1;

            public virtual int P { get; } = 1;

            public virtual int Q => 1;

            public virtual int Slot { get; set; }

            public virtual int Count { get; set; }

            public virtual int Level { get; set; }
        }

        [Transpile, EmitInFile("probes")]
        public class VDer : VBase
        {
            public override int M() => 2;

            public override int P { get; } = 2;

            public override int Q => 2;

            public override int Slot { get => Trace.Next("o"); set { } }

            public override int Count { get; set; } = 5;

            public override int Level { get => base.Level + 10; }
        }

        [Transpile, EmitInFile("probes")]
        public class Standalone
        {
            public override string ToString() => "standalone";
        }
        """;

    [Test]
    public async Task OverridingMembers_CarryTheOverrideModifier()
    {
        var probes = TranspileHelper.Transpile(Source)["probes.ts"];

        await Assert.That(probes).Contains("  override m(): number {");
        await Assert.That(probes).Contains("  override get p(): number {");
        await Assert.That(probes).Contains("  override get q(): number {");
        await Assert.That(probes).Contains("  override get slot(): number {");
        await Assert.That(probes).Contains("  override set slot(value: number) {");
        await Assert.That(probes).Contains("  override get count(): number {");
        await Assert.That(probes).Contains("  override set count(value: number) {");
        await Assert.That(probes).Contains("  override get level(): number {");
        await Assert.That(probes).DoesNotContain("override toString()");
    }

    [Test]
    public async Task Output_TypeChecksUnderNoImplicitOverride()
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
    public async Task OverridingMembers_ReturnTheDerivedValues()
    {
        var files = TranspileHelper.Transpile(Source);

        var driver = """
            import { VDer } from "./probes.ts";

            const v = new VDer();
            v.slot = 9;
            v.level = 3;
            const counted = v.count;
            v.count = 8;
            console.log([v.m(), v.p, v.q, v.slot, counted, v.count, v.level].join(","));
            """;

        await Assert
            .That(await Support.BunTestRunner.Run(files["probes.ts"], driver))
            .IsEqualTo("2,2,2,1,5,8,13");
    }
}
