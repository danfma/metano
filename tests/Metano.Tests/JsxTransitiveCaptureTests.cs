using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

public class JsxTransitiveCaptureTests
{
    [Test]
    [Arguments(
        "JsxElement Build() => new Html.Div { Children = [Text(Read())] };",
        "return Build();"
    )]
    [Arguments(
        "JsxElement Build() { System.Func<string> read = Read; return new Html.Div { Children = [Text(read())] }; }",
        "return Build();"
    )]
    [Arguments(
        "System.Collections.Generic.IEnumerable<string> Build() { yield return Read(); }",
        "return new Html.Div { Children = [Text(string.Join(\",\", Build()))] };"
    )]
    public async Task JsxTransitiveInstanceCapture_KeepsSafetyDiagnostic(
        string declaration,
        string call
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
                    {{call}}
                    string Read() => this.ToString();
                    {{declaration}}
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Any(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsTrue();
    }

    [Test]
    public async Task JsxTransitivePropCapture_IsHoistedAfterRewriting()
    {
        var (files, diagnostics) = TranspileHelper.TranspileJsxWithDiagnostics(
            """
            using Metano.TypeScript.SolidJs;
            using Metano.TypeScript.SolidJs.Web;
            using Metano.TypeScript.DOM;
            [Transpile] public sealed record Panel : JsxComponent
            {
                public int Count { get; init; } = 7;
                public override JsxElement Render()
                {
                    return Build();
                    int Read() => Count;
                    int Outer() => Read();
                    JsxElement Build() => new Html.Div { Children = [Text(Outer())] };
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEmpty();

        await Assert.That(files["panel.tsx"]).Contains("function build()");
        await Assert.That(files["panel.tsx"]).Contains("function outer()");
        await Assert.That(files["panel.tsx"]).Contains("function read()");
        await Assert.That(files["panel.tsx"]).DoesNotContain("this");
    }
}
