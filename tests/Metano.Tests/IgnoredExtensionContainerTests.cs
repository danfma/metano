using Metano.Annotations;
using Metano.Compiler;

namespace Metano.Tests;

public class IgnoredExtensionContainerTests
{
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task IgnoredExtensions_KeepClassAndQualifiedCalls(bool block)
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(Source(block));

        await Assert.That(diagnostics).IsEmpty();
        await Assert.That(files["view.ts"]).Contains("export class View");
        await Assert.That(files["view.ts"]).Contains("static render(");
        await Assert.That(files["calls.ts"]).Contains("View.render(3)");
        await Assert.That(files["view.ts"]).DoesNotContain("dotNetOnly");

        await AssertStrict(files);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task MetadataIgnoredExtensions_KeepQualifiedImports(bool block)
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithLibraryImageAndDiagnostics(
            """
            using Metano.Annotations;
            [assembly: TranspileAssembly]
            [assembly: EmitPackage("acme-view")]
            """ + Source(block, includeCalls: false),
            """
            [Transpile]
            public static class Calls { public static int Call() => View.Render(3); }
            """
        );

        await Assert.That(diagnostics).IsEmpty();
        await Assert.That(files["calls.ts"]).Contains("import { View } from \"acme-view\"");
        await Assert.That(files["calls.ts"]).Contains("View.render(3)");
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task OneKeptExtension_StillEmitsModuleFunctions(bool block)
    {
        var source = block
            ? Source(block)
                .Replace(
                    "public int DotNetOnly() => x;",
                    "public int DotNetOnly() => x; public int Kept() => x;"
                )
            : Source(block)
                .Replace(
                    "public static int Render(int x) => x + 1;",
                    "public static int Render(int x) => x + 1; public static int Kept(this int x) => x;"
                );

        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(source);

        await Assert.That(diagnostics).IsEmpty();
        await Assert.That(files["view.ts"]).Contains("export function render(");
        await Assert.That(files["calls.ts"]).DoesNotContain("View.render");

        await AssertStrict(files);
    }

    [Test]
    public async Task TargetedIgnore_DoesNotLeakAcrossCachedTargets()
    {
        var compilation = TranspileHelper.CompileLibrary(
            "using Metano.Annotations;" + Source(block: true, includeCalls: false)
        );

        var type = compilation.GetTypeByMetadataName("View")!;

        await Assert.That(type.IsEmittedExtensionContainer(TargetLanguage.TypeScript)).IsFalse();
        await Assert.That(type.IsEmittedExtensionContainer(TargetLanguage.Dart)).IsTrue();
        await Assert.That(type.IsEmittedExtensionContainer(TargetLanguage.TypeScript)).IsFalse();
        await Assert.That(type.IsEmittedExtensionContainer(null)).IsTrue();
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task IgnoreForOtherTarget_DoesNotDropExtensions(bool block)
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Source(block).Replace("TargetLanguage.TypeScript", "TargetLanguage.Dart")
        );

        await Assert.That(diagnostics).IsEmpty();
        await Assert.That(files["view.ts"]).Contains("export function render(");
        await Assert.That(files["calls.ts"]).DoesNotContain("View.render");
    }

    [Test]
    public async Task PlainIgnore_AlsoPreservesClassShape()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Source(block: false).Replace("Ignore(TargetLanguage.TypeScript)", "Ignore")
        );

        await Assert.That(diagnostics).IsEmpty();
        await Assert.That(files["view.ts"]).Contains("export class View");
        await Assert.That(files["calls.ts"]).Contains("View.render(3)");
    }

    [Test]
    public async Task StaticConstructor_WithIgnoredExtension_StillUsesClassQualifier()
    {
        var source = Source(block: false)
            .Replace(
                "public static int Render(int x) => x + 1;",
                "static View() { } public static int Render(int x) => x + 1;"
            );

        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(source);

        await Assert.That(diagnostics).IsEmpty();
        await Assert.That(files["view.ts"]).Contains("export class View");
        await Assert.That(files["calls.ts"]).Contains("View.render(3)");

        await AssertStrict(files);
    }

    private static string Source(bool block, bool includeCalls = true) =>
        $$"""
        [Transpile]
        public static class View
        {
            public static int Render(int x) => x + 1;
            {{(block ? """
            extension(int x)
            {
                [Ignore(TargetLanguage.TypeScript)] public int DotNetOnly() => x;
                [Ignore(TargetLanguage.TypeScript)] public int DotNetOnlyProperty => x;
            }
            """ : """
            [Ignore(TargetLanguage.TypeScript)] public static int DotNetOnly(this int x) => x;
            """)}}
        }
        {{(includeCalls ? """
        [Transpile]
        public static class Calls { public static int Call() => View.Render(3); }
        """ : "")}}
        """;

    private static async Task AssertStrict(Dictionary<string, string> files)
    {
        var (code, output) = await TreeShaking.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        await Assert.That(output).IsEmpty();
        await Assert.That(code).IsEqualTo(0);
    }
}
