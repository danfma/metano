using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

public class LocalFunctionFinalReviewTests
{
    [Test]
    public async Task JsxInsidePlainLocalFunction_SelectsTsxExtension()
    {
        var files = TranspileHelper.TranspileJsx(
            """
            using Metano.TypeScript.SolidJs;
            using Metano.TypeScript.SolidJs.Web;
            using Metano.TypeScript.DOM;
            [Transpile] public static class Panel
            {
                public static JsxElement Render()
                {
                    JsxElement Build() => new Html.Div();
                    return Build();
                }
            }
            """
        );

        await Assert.That(files.ContainsKey("panel.tsx")).IsTrue();
        await Assert.That(files.ContainsKey("panel.ts")).IsFalse();
    }

    [Test]
    public async Task JsxInsideLocalFunction_SelectsTsxExtension()
    {
        var files = TranspileHelper.TranspileJsx(
            """
            using Metano.TypeScript.SolidJs;
            using Metano.TypeScript.SolidJs.Web;
            using Metano.TypeScript.DOM;
            [Transpile] public sealed record Panel : JsxComponent
            {
                public override JsxElement Render()
                {
                    JsxElement Build() => new Html.Div { Children = [Text("local")] };
                    return Build();
                }
            }
            """
        );

        await Assert.That(files.ContainsKey("panel.tsx")).IsTrue();
        await Assert.That(files.ContainsKey("panel.ts")).IsFalse();
    }

    [Test]
    [Arguments("return Build(); JsxElement Build() => new Html.Div { Children = [Text(Count)] };")]
    [Arguments(
        "return Build(); JsxElement Build() { int Read() => Count; return new Html.Div { Children = [Text(Read())] }; }"
    )]
    [Arguments(
        "return Build(); JsxElement Build() { System.Func<int> read = () => Count; return new Html.Div { Children = [Text(read())] }; }"
    )]
    public async Task DeferredJsxLocalFunction_WithRewrittenProps_IsHoisted(string body)
    {
        var (files, diagnostics) = TranspileHelper.TranspileJsxWithDiagnostics(
            $$"""
            using Metano.TypeScript.SolidJs;
            using Metano.TypeScript.SolidJs.Web;
            using Metano.TypeScript.DOM;
            [Transpile] public sealed record Panel : JsxComponent
            {
                public int Count { get; init; } = 7;
                public override JsxElement Render()
                {
                    {{body}}
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEmpty();

        var output = files["panel.tsx"];

        await Assert.That(output).Contains("const props$count = props.count ?? 7;");
        await Assert.That(output).Contains("function build()");
        await Assert.That(output).DoesNotContain("this");
        await Assert.That(output).DoesNotContain("const build =");
    }

    [Test]
    [Arguments("this.ToString()")]
    [Arguments("base.Equals(null)")]
    public async Task DeferredJsxLocalFunction_WithRemainingInstanceCapture_KeepsDiagnostic(
        string instanceRead
    )
    {
        var (_, diagnostics) = TranspileHelper.TranspileJsxWithDiagnostics(
            $$"""
            using Metano.TypeScript.SolidJs;
            using Metano.TypeScript.SolidJs.Web;
            using Metano.TypeScript.DOM;
            [Transpile] public sealed record Panel : JsxComponent
            {
                public override JsxElement Render()
                {
                    return Build();
                    JsxElement Build() => new Html.Div { Children = [Text({{instanceRead}})] };
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Any(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsTrue();
    }

    [Test]
    [Arguments("int H() => n; return H();")]
    [Arguments("int H() => n; int G() => H(); return G();")]
    public async Task OwningSectionDesignatorCapture_StaysInPlaceWithoutDiagnostic(string body)
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [Transpile] public class Probe
            {
                public static int Run(object value)
                {
                    switch (value)
                    {
                        case int n: {{body}}
                        default: return -1;
                    }
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEmpty();

        var output = files["probe.ts"];

        await Assert.That(output).Contains("function h");

        await Assert
            .That(output.IndexOf("function h", StringComparison.Ordinal))
            .IsGreaterThan(output.IndexOf("switch (", StringComparison.Ordinal));

        if (body.Contains("G()"))
            await Assert
                .That(output.IndexOf("function g", StringComparison.Ordinal))
                .IsGreaterThan(output.IndexOf("switch (", StringComparison.Ordinal));
    }

    [Test]
    public async Task SharedLocalEmittedName_DoesNotShadowModuleSubject()
    {
        var files = TranspileHelper.Transpile(
            """
            [Transpile, ExportedAsModule] public static class Mod
            {
                [Name("f")] public static int Subject() => 1;
                public static int Run(int key)
                {
                    switch (Subject())
                    {
                        case 1: int f = 7; return f;
                        case 2: f = 9; return f;
                        default: return -1;
                    }
                }
            }
            """
        );

        await Assert.That(files["mod.ts"]).Contains("switch (f())");
        await Assert.That(files["mod.ts"]).Contains("let f$1: number");
    }

    [Test]
    public async Task ConstructorLocalThisRead_IsDeferredUntilAfterBaseCall()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile] public class Base { public int Value; public Base(int value) { Value = value; } }
            [Transpile] public class Probe : Base
            {
                public int Result;
                public Probe(int value) : base(value)
                {
                    int Read() => this.Value;
                    Result = Read();
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        var output = files["probe.ts"];

        await Assert.That(output).Contains("super(");
        await Assert.That(output).Contains("const read =");

        await Assert
            .That(output.IndexOf("super(", StringComparison.Ordinal))
            .IsLessThan(output.IndexOf("const read =", StringComparison.Ordinal));
    }
}
