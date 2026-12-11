namespace Metano.Tests;

/// <summary>Goldens recorded from an origin/main snapshot, never from the branch under review.</summary>
public class FinalFixBaselineTests
{
    [Test]
    public async Task NonvirtualHiding_KeepsTheBaselineName()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile]
            public class Base { public void Reset() { } }
            [Transpile]
            public class Derived : Base { public new void Reset() { } }
            """
        );

        await Assert.That(diagnostics).IsEmpty();
        await TranspileHelper.AssertGolden("final-fix-nonvirtual-hiding.ts", files["derived.ts"]);
    }

    [Test]
    public async Task NewHidingAnEmittedVirtual_TakesTheFastPathNameAndKeepsBaseDispatch()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile]
            public class Base { public virtual string Reset() => "base"; }
            [Transpile]
            public class Mid : Base { public new string Reset() => "mid"; }
            """
        );

        await Assert.That(diagnostics).IsEmpty();
        await TranspileHelper.AssertGolden("final-fix-virtual-hiding.ts", files["mid.ts"]);
    }

    [Test]
    public async Task Dart_SingleInterfaceAnchoredAncestor_IsByteIdentical()
    {
        var (files, _) = DartTranspileHelper.Transpile(
            """
            [Transpile]
            public interface IRunner
            {
                string Run(int x);
                string Run(string x);
            }
            [Transpile]
            public class Root : IRunner
            {
                public virtual string Run(int x) => "int";
                public string Run(string x) => "string";
            }
            [Transpile]
            public class Middle : Root, IRunner
            {
                public new virtual string Run(int x) => "middle";
            }
            [Transpile]
            public class Leaf : Middle { public string Run(bool b) => "bool"; }
            """
        );

        await TranspileHelper.AssertGolden("final-fix-dart-anchored-ancestor.dart", Combine(files));
    }

    [Test]
    public async Task Dart_MixedStaticAndInstanceAncestor_IsByteIdentical()
    {
        var (files, _) = DartTranspileHelper.Transpile(
            """
            [Transpile]
            public class Root
            {
                public string Run(int x) => "int";
                public static string Run(string x) => "string";
            }
            [Transpile]
            public class Leaf : Root { public string Run(bool b) => "bool"; }
            """
        );

        await TranspileHelper.AssertGolden("final-fix-dart-mixed-ancestor.dart", Combine(files));
    }

    [Test]
    [Arguments("emitted host")]
    [Arguments("import")]
    [Arguments("external")]
    public async Task BoundExtensionHost_NestedTypesAndInitialization_KeepBaselineEmission(
        string variant
    )
    {
        var imported = variant != "emitted host";
        var attribute = variant switch
        {
            "import" => "Import(\"Host\", \"acme-host\")",
            "external" => "External",
            _ => "",
        };

        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            using Metano.Annotations.TypeScript;
            [Transpile{{(attribute == "" ? "" : ", " + attribute)}}]
            public static class Host
            {
                public static int Value = 3;
                static Host() { Value = 4; }
                public static int Extend(this int x) => x;
                [Transpile] public class Nested { public int Value => 7; }
            }
            [Transpile]
            public static class Calls
            {
                public static int Call() => Host.Value + new Host.Nested().Value;
            }
            """
        );

        await Assert
            .That(files.Keys)
            .IsEquivalentTo(
                imported
                    ? new[] { "calls.ts", "index.ts" }
                    : new[] { "calls.ts", "host.ts", "index.ts" }
            );

        // An emitted host declares `Value` as a module variable (#859), and its
        // static constructor has no module form, so it reports MS0001: the
        // snapshot below is produced under that error.
        await Assert
            .That(diagnostics.Any(d => d.Message.Contains("static constructor")))
            .IsEqualTo(!imported);

        foreach (var file in files)
        {
            // Main's emitted host namespace retains module-load code. Preserve
            // these baseline bytes as a snapshot, not an executable tree-shaking
            // golden.
            var filename = !imported && file.Key == "host.ts" ? "host.txt" : file.Key;

            await TranspileHelper.AssertGolden(
                $"final-fix-{variant.Replace(' ', '-')}-extension-{filename}",
                file.Value
            );
        }
    }

    private static string Combine(IReadOnlyDictionary<string, string> files) =>
        string.Join(
            "\n",
            files
                .OrderBy(file => file.Key, StringComparer.Ordinal)
                .Select(file => $"// {file.Key}\n{file.Value}")
        );
}
