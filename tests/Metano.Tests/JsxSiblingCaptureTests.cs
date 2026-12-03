using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

public class JsxSiblingCaptureTests
{
    [Test]
    [Arguments(
        "string Read() => \"ok\";",
        "Read()",
        "function read(): string {\n      return \"ok\";\n    }"
    )]
    [Arguments(
        "string Read() => Label;",
        "Read()",
        "function read(): string {\n      return props$label;\n    }"
    )]
    [Arguments(
        "string Read() => Label; string Outer() => Read();",
        "Outer()",
        "function read(): string {\n      return props$label;\n    }\n\n    function outer(): string {\n      return read();\n    }"
    )]
    [Arguments(
        "System.Collections.Generic.IEnumerable<string> Read() { yield return \"ok\"; }",
        "string.Join(\",\", Read())",
        "function* read(): Generator<string> {\n      yield \"ok\";\n    }"
    )]
    public async Task JsxSiblingIdentity_DoesNotInventCapture(
        string declaration,
        string value,
        string expected
    )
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

        await Assert.That(files["panel.tsx"]).Contains(expected);

        await Assert
            .That(files["panel.tsx"])
            .Contains("const read = (): string => {\n      return this.toString();\n    };");
    }
}
