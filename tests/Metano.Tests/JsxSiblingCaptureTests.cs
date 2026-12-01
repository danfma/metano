using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

public class JsxSiblingCaptureTests
{
    [Test]
    [Arguments("string Read() => \"ok\";", "Read()")]
    [Arguments("string Read() => Label;", "Read()")]
    [Arguments("string Read() => Label; string Outer() => Read();", "Outer()")]
    [Arguments(
        "System.Collections.Generic.IEnumerable<string> Read() { yield return \"ok\"; }",
        "string.Join(\",\", Read())"
    )]
    public async Task JsxSiblingIdentity_DoesNotInventCapture(string declaration, string value)
    {
        var (files, diagnostics) = TranspileHelper.TranspileJsxWithDiagnostics(
            $$"""
            using Metano.TypeScript.SolidJs;
            using Metano.TypeScript.SolidJs.Web;
            using Metano.TypeScript.DOM;
            [Transpile] public sealed record Panel : JsxComponent
            {
                public bool Flag { get; init; }
                public string Label { get; init; } = "ok";
                public override JsxElement Render()
                {
                    if (Flag) { string Read() => this.ToString(); return new Html.Div { Children = [Text(Read())] }; }
                    else { return new Html.Div { Children = [Text({{value}})] }; {{declaration}} }
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEmpty();

        await Assert.That(files["panel.tsx"]).Contains("function");
    }
}
