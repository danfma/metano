using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// <c>Math.Clamp</c> lowers to runtime helpers that keep each overload's numeric kind (#750).
/// The golden type-checks under <c>tsgo --strict</c>.
/// </summary>
public class MathClampMappingTests
{
    [Test]
    public async Task MathClamp_KeepsTheNumericKindOfEachOverload()
    {
        var files = TranspileHelper.Transpile(
            """
            [Transpile]
            public class Clamps
            {
                public int Int(int v) => Math.Clamp(v, 0, 10);
                public double Double(double v) => Math.Clamp(v, 0.5, 1.5);
                public float Single(float v) => Math.Clamp(v, 0f, 1f);
                public byte Byte(byte v) => Math.Clamp(v, (byte)1, (byte)9);
                public long Long(long v) => Math.Clamp(v, 0L, 10L);
                public decimal Decimal(decimal v) => Math.Clamp(v, 0m, 1m);
                public int StaticInt(int v) => int.Clamp(v, 0, 10);
                public double StaticDouble(double v) => double.Clamp(v, 0.5, 1.5);
                public decimal StaticDecimal(decimal v) => decimal.Clamp(v, 0m, 1m);
                public float StaticSingle(float v) => float.Clamp(v, 0f, 1f);
                public nint Native(nint v) => Math.Clamp(v, 0, 10);
                public nint StaticNative(nint v) => nint.Clamp(v, 0, 10);
                public nuint StaticUnsignedNative(nuint v) => nuint.Clamp(v, 0, 10);
            }
            """
        );

        await TranspileHelper.AssertGolden("math-clamp.ts", files["clamps.ts"]);
    }

    /// <summary>
    /// <c>Int128</c> / <c>UInt128</c> stay unmapped (spec 012 FR-043) and <c>Half</c> has no
    /// TypeScript representation, so each call reports one MS0001 and nothing else.
    /// </summary>
    [Test]
    [Arguments("Half", "Half.Clamp(v, v, v)", "Half.Clamp")]
    [Arguments("Int128", "Int128.Clamp(v, v, v)", "Int128.Clamp")]
    [Arguments("UInt128", "UInt128.Clamp(v, v, v)", "UInt128.Clamp")]
    public async Task UnsupportedNumericClamp_ReportsOnce(
        string type,
        string expression,
        string member
    )
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [Transpile]
            public class Clamps
            {
                public {{type}} Run({{type}} v) => {{expression}};
            }
            """
        );

        var report = await Assert.That(diagnostics).HasSingleItem();

        await Assert.That(report.Code).IsEqualTo(DiagnosticCodes.UnsupportedFeature);
        await Assert.That(report.Message).Contains(member);
    }
}
