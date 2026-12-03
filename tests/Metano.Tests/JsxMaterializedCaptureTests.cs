using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

public class JsxMaterializedCaptureTests
{
    [Test]
    [Arguments("this.ToString()", "")]
    [Arguments("Read()", "string Read() => this.ToString();")]
    public async Task JsxMaterializedInlineInstanceArgument_KeepsSafetyDiagnostic(
        string argument,
        string declaration
    )
    {
        var (_, diagnostics) = TranspileHelper.TranspileJsxWithDiagnostics(
            JsxInlineSource(argument, declaration)
        );

        await Assert
            .That(diagnostics.Any(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsTrue();
    }

    [Test]
    public async Task JsxMaterializedInlinePropArgument_IsRewritten()
    {
        var (files, diagnostics) = TranspileHelper.TranspileJsxWithDiagnostics(
            JsxInlineSource("Count.ToString()")
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEmpty();

        await Assert.That(files["panel.tsx"]).Contains("props$count");
        await Assert.That(files["panel.tsx"]).DoesNotContain("this.count");
    }

    private static string JsxInlineSource(string argument, string declaration = "") =>
        $$"""
            using Metano.TypeScript.SolidJs;
            using Metano.TypeScript.SolidJs.Web;
            using Metano.TypeScript.DOM;
            [Transpile] public class Guarded
            {
                public static int Init;
                static Guarded() { Init = 1; }
                [Inline(InlineMode.Substitute)] public static string Const(string unused) => "ok";
            }
            [Transpile] public sealed record Panel : JsxComponent
            {
                public int Count { get; init; } = 7;
                public override JsxElement Render()
                {
                return Build();
                {{declaration}}
                    JsxElement Build() => new Html.Div { Children = [Text(Guarded.Const({{argument}}))] };
                }
            }
            """;
}
