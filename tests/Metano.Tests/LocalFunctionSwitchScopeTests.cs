using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

public class LocalFunctionSwitchScopeTests
{
    [Test]
    public async Task EarlierSwitchSectionReference_WithoutThis_IsHoistedBeforeSwitch()
    {
        var files = TranspileHelper.Transpile(
            """
            [Transpile] public class Probe
            {
                public static int Run(int k)
                {
                    switch (k)
                    {
                        case 1: return F();
                        case 2: static int F() => 7; return 0;
                        default: return -1;
                    }
                }
            }
            """
        );

        var output = files["probe.ts"];

        await Assert
            .That(output.IndexOf("function f", StringComparison.Ordinal))
            .IsLessThan(output.IndexOf("switch (", StringComparison.Ordinal));
    }

    [Test]
    public async Task EarlierSwitchSectionReference_HoistsLexicalThisSafely()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile] public class Probe
            {
                public int Value = 7;
                public int Run(int k)
                {
                    switch (k)
                    {
                        case 1: return F();
                        case 2: int F() => Value; return 0;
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

        await Assert
            .That(output.IndexOf("const f =", StringComparison.Ordinal))
            .IsLessThan(output.IndexOf("switch (", StringComparison.Ordinal));
    }

    [Test]
    public async Task LaterSwitchSectionReference_PreservesLexicalThis()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile] public class Probe
            {
                public int Value = 7;
                public int Run(int k)
                {
                    switch (k)
                    {
                        case 1: return 0;
                        case 2: int F() => Value; return F();
                        default: return -1;
                    }
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEmpty();

        await Assert.That(files["probe.ts"]).Contains("const f =");
    }
}
