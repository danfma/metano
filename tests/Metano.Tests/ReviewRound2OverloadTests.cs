namespace Metano.Tests;

public class ReviewRound2OverloadTests
{
    [Test]
    public async Task Finding1_MetadataFallbackWithoutDispatcher_ReportsUnsupported()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithLibraryImageAndDiagnostics(
            """
            using Metano.Annotations;
            [assembly: TranspileAssembly]
            [assembly: EmitPackage("acme-lib")]
            namespace Lib;
            public class Root { public virtual string Run() => "root"; }
            public class Middle : Root
            {
                public override string Run() => "middle";
                public string Run(int x) => "count";
            }
            """,
            """
            [Transpile]
            public static class Calls
            {
                public static string Call() => new Lib.Middle().Run(1);
                public static System.Func<int, string> Bind() => new Lib.Middle().Run;
            }
            """
        );

        await Assert.That(diagnostics.Any(d => d.Code == "MS0001")).IsTrue();
        await Assert.That(files["calls.ts"]).DoesNotContain(".run(1)");
        await Assert.That(files["calls.ts"]).DoesNotContain(".run.bind");
    }

    [Test]
    public async Task Finding1_DynamicCallWithoutDispatcher_ReportsMs0053()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile]
            public class Root { public virtual string Run() => "root"; }
            [Transpile]
            public class Middle : Root
            {
                public override string Run() => "middle";
                public string Run(int x) => "count";
                public string Run(string x) => "text";
                public string Call() => Run((dynamic)1);
            }
            """
        );

        await Assert.That(diagnostics.Any(d => d.Code == "MS0053")).IsTrue();
    }

    [Test]
    public async Task Finding2_SingleOverrideAncestor_ReservesPlainName()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile]
            public class Root { public virtual string Run() => "root"; }
            [Transpile]
            public class Middle : Root { public override string Run() => "middle"; }
            [Transpile]
            public class Leaf : Middle { public string Run(int x) => "count"; }
            """
        );

        await Assert.That(files["leaf.ts"]).Contains("runX(x: number)");
        await Assert.That(files["leaf.ts"]).DoesNotContain("override run(");
        await AssertStrict(files, diagnostics);
    }

    [Test]
    public async Task Finding2_OneFastPathAncestor_RemainsVisibleToNaming()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile]
            public class Root { public virtual string Run() => "root"; }
            [Transpile]
            public class Middle : Root
            {
                public override string Run() => "middle";
                public string Run(int x) => "int";
            }
            [Transpile]
            public class Leaf : Middle { public string Run(string x) => "string"; }
            """
        );

        await Assert.That(files["leaf.ts"]).DoesNotContain("runX(x: string)");
        await AssertStrict(files, diagnostics);
    }

    [Test]
    public async Task Finding2_InterfaceConflict_ReportsUnsupported()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile]
            public class Widget { public virtual string Build() => "widget"; }
            [Transpile]
            public interface IBuilder
            {
                string Build(int x);
                string Build(string x);
            }
            [Transpile]
            public class Custom : Widget, IBuilder
            {
                public override string Build() => "custom";
                public string Build(int x) => "int";
                public string Build(string x) => "string";
            }
            """
        );

        await Assert.That(diagnostics.Any(d => d.Code == "MS0001")).IsTrue();
    }

    [Test]
    public async Task Finding2_MultipleSegregatedOverrides_ReportsUnsupported()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile]
            public class Root
            {
                public virtual string Run(int x) => "int";
                [Ignore] public virtual string Run(string x) => "string";
            }
            [Transpile]
            public class Leaf : Root
            {
                public override string Run(int x) => "leaf-int";
                public override string Run(string x) => "leaf-string";
            }
            """
        );

        await Assert.That(diagnostics.Any(d => d.Code == "MS0001")).IsTrue();
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Finding3_StaticAndInstanceNames_AreIndependent(bool hasInstanceOverload)
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [Transpile]
            public class Root { public virtual string Run() => "root"; }
            [Transpile]
            public class Derived : Root
            {
                public override string Run() => "derived";
                {{(hasInstanceOverload ? "public string Run(int x) => \"instance\";" : "")}}
                public static string Run(int a, int b) => "static";
            }
            [Transpile]
            public static class Calls
            {
                public static string Call() => Derived.Run(1, 2);
            }
            """
        );

        await Assert.That(files["derived.ts"]).Contains("static run(");
        await Assert.That(files["derived.ts"]).DoesNotContain("run(x: number)");
        await AssertStrict(files, diagnostics);
    }

    [Test]
    public async Task Finding4_NonexistentDispatcher_HasNoWarningsOrRuntimeBrands()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile] public interface IFoo { int Value { get; } }
            [Transpile] public class Root { public virtual string Run() => "root"; }
            [Transpile]
            public class Middle : Root
            {
                public override string Run() => "middle";
                public string Run(IFoo a) => "foo";
                public string Run(System.Collections.Generic.List<int> b) => "list";
                public string Run(int[] c) => "array";
            }
            """
        );

        await Assert.That(diagnostics.Any(d => d.Code is "MS0063" or "MS0067")).IsFalse();
        await Assert.That(string.Join("\n", files.Values)).DoesNotContain("IFoo$runtimeType");
        await AssertStrict(files, diagnostics);
    }

    private static async Task AssertStrict(
        Dictionary<string, string> files,
        IReadOnlyList<Metano.Compiler.Diagnostics.MetanoDiagnostic> diagnostics
    )
    {
        await Assert.That(diagnostics).IsEmpty();

        var (code, output) = await TreeShaking.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        await Assert.That(output).IsEmpty();
        await Assert.That(code).IsEqualTo(0);
    }
}
