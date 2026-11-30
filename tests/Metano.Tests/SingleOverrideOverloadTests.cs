namespace Metano.Tests;

public class SingleOverrideOverloadTests
{
    private const string Hierarchy = """
        [Transpile]
        public class Root
        {
            public virtual string Run() => "root";
        }

        [Transpile]
        public class Middle : Root
        {
            public override string Run() => "middle";

            public virtual string Run(int count) => "count";

            public string Run(string text) => text;

            public string RunCount() => "collision";
        }

        [Transpile]
        public class Gap : Middle { }

        [Transpile]
        public class Leaf : Gap
        {
            public override string Run() => "leaf";

            public override string Run(int count) => "leaf-count";

            public string Run(bool flag) => "flag";
        }

        [Transpile]
        public static class Calls
        {
            public static string Check()
            {
                var leaf = new Leaf();
                Root root = leaf;
                Middle middle = leaf;
                return root.Run() + middle.Run(1) + leaf.Run(true) + leaf.Run("text");
            }
        }
        """;

    [Test]
    public async Task SingleInheritedOverride_KeepsItsNameBesideNewOverloads()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile]
            public abstract class Node
            {
                internal abstract bool Update();
            }

            [Transpile]
            public sealed class Signal<T> : Node
            {
                internal override bool Update() => true;

                public void Update(System.Func<T, T> update) { }
            }
            """
        );

        await Assert.That(files["signal.ts"]).Contains("override update(): boolean");
        await Assert.That(files["signal.ts"]).Contains("updateUpdate(update:");
        await Assert.That(files["signal.ts"]).DoesNotContain("override updateUpdate");
        await Assert.That(diagnostics).IsEmpty();
    }

    [Test]
    public async Task MultipleOverloadsAndFurtherOverrides_KeepBaseDispatchAndClaimCollisions()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(Hierarchy);

        await Assert.That(files["middle.ts"]).Contains("runCount$(count: number)");
        await Assert.That(files["leaf.ts"]).Contains("override runCount$(count: number)");
        await Assert.That(files["leaf.ts"]).Contains("override run(): string");
        await Assert.That(files["leaf.ts"]).DoesNotContain("...args: unknown[]");
        await Assert.That(diagnostics.Select(d => d.Code)).IsEquivalentTo(["MS0067"]);

        var (exitCode, output) = await TreeShaking.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    [Test]
    public async Task MetadataSingleVirtual_KeepsBaseNameAndTypesCheckStrictly()
    {
        const string library = """
            using Metano.Annotations;
            [assembly: TranspileAssembly]
            [assembly: EmitPackage("acme-lib")]
            namespace Lib;
            public class Root
            {
                public virtual string Run() => "root";
            }
            """;

        const string consumer = """
            [Transpile]
            public class Derived : Lib.Root
            {
                public override string Run() => "derived";

                public string Run(int count) => "count";
            }

            [Transpile]
            public static class Calls
            {
                public static string Check()
                {
                    var derived = new Derived();
                    Lib.Root root = derived;
                    return root.Run() + derived.Run(1);
                }
            }
            """;

        var (files, diagnostics) = TranspileHelper.TranspileWithLibraryImageAndDiagnostics(
            library,
            consumer
        );

        await Assert.That(files["derived.ts"]).Contains("override run(): string");
        await Assert.That(files["derived.ts"]).Contains("runCount(count: number)");
        await Assert.That(files["calls.ts"]).Contains("derived.runCount(1)");
        await Assert.That(diagnostics).IsEmpty();

        var (exitCode, output) = await TreeShaking.StrictTypeCheck.Run(
            TranspileHelper.Transpile(library),
            files
        );

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }
}
