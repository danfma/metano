using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

public class SwitchLocalFunctionReviewTests
{
    [Test]
    [Arguments(
        "case 1: return F(); case 2: static int G() => 7; static int F() => G(); return 0;",
        "function g"
    )]
    [Arguments("case 1: int F() => Value; return 0; default: return F();", "const f =")]
    [Arguments("case 1: return F(); case 2: int F() => Value; return 0;", "const f =")]
    [Arguments(
        "case 1: return F(); case 2: int G() => Value; int F() => G(); return 0;",
        "const g ="
    )]
    [Arguments("case 1: static int G() => 7; return 0; default: return G();", "function g")]
    [Arguments(
        "case 1: int x = 5; int C() { x = 3; return x; } return x; default: return C();",
        "function c"
    )]
    public async Task DirectSectionFunctions_AreDeclaredBeforeSwitch(
        string sections,
        string declaration
    )
    {
        var files = TranspileHelper.Transpile(
            $$"""
            [Transpile] public class Probe
            {
                public int Value = 4;
                public int Run(int key)
                {
                    switch (key) { {{sections}} }
                    return -1;
                }
            }
            """
        );

        var output = files["probe.ts"];

        await Assert.That(output).Contains(declaration);

        await Assert
            .That(output.IndexOf(declaration, StringComparison.Ordinal))
            .IsLessThan(output.IndexOf("switch (", StringComparison.Ordinal));
    }

    [Test]
    public async Task PatternIndependentFunction_IsDeclaredOutsideSection()
    {
        var files = TranspileHelper.Transpile(
            """
            [Transpile] public class Probe
            {
                public static int Run(object value)
                {
                    switch (value)
                    {
                        case string: return H();
                        case int n: static int H() => 9; return n;
                        default: return -1;
                    }
                }
            }
            """
        );

        var output = files["probe.ts"];

        await Assert.That(output).Contains("function h");

        await Assert
            .That(output.IndexOf("function h", StringComparison.Ordinal))
            .IsLessThan(output.IndexOf("switch (", StringComparison.Ordinal));
    }

    [Test]
    public async Task PatternDesignatorCapture_ReportsErrorAtDeclaration()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile] public class Probe
            {
                public static int Run(object value)
                {
                    switch (value)
                    {
                        case int n: int H() => n; return H();
                        default: return -1;
                    }
                }
            }
            """
        );

        var error = diagnostics.Single(diagnostic =>
            diagnostic.Code == DiagnosticCodes.UnsupportedFeature
        );

        await Assert.That(error.Severity).IsEqualTo(MetanoDiagnosticSeverity.Error);
        await Assert.That(error.Message).Contains("designator");
        await Assert.That(error.Location).IsNotNull();
    }

    [Test]
    public async Task CollidingSubject_IsEvaluatedOutsideFunctionWrapper()
    {
        var files = TranspileHelper.Transpile(
            """
            [Transpile, ExportedAsModule] public static class Mod
            {
                public static int F() => 1;
                public static int Run()
                {
                    switch (F())
                    {
                        case 1: return F() * 10;
                        case 2: static int F() => 7; return 0;
                        default: return -1;
                    }
                }
            }
            """
        );

        var output = files["mod.ts"];

        await Assert.That(output).Contains("const $subject");

        await Assert
            .That(output.IndexOf("const $subject", StringComparison.Ordinal))
            .IsLessThan(
                output.IndexOf(
                    "function f()",
                    output.IndexOf("function run", StringComparison.Ordinal),
                    StringComparison.Ordinal
                )
            );

        await Assert.That(output).DoesNotContain("(() =>");
    }
}
