using Metano.Compiler.Diagnostics;
using Metano.Tests.TreeShaking;

namespace Metano.Tests;

/// <summary>Retained reproductions of Group B review findings 4 and 6 (#840).</summary>
public class Wave16ArrayReviewTests
{
    [Test]
    [Arguments("T[,] grid = { }; return grid;", "{ }")]
    [Arguments("return new[,] { { a, b }, { a, b } };", "new[,] { { a, b }, { a, b } }")]
    [Arguments("return new T[,] { { a, b } };", "new T[,] { { a, b } }")]
    public async Task Finding4_RectangularCreation_ReportsAtTheCreation(
        string body,
        string creation
    )
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [Transpile]
            public static class Probes
            {
                public static T[,] Grid<T>(T a, T b) { {{body}} }
            }
            """
        );

        var unsupported = diagnostics
            .Where(d => d.Code == DiagnosticCodes.UnsupportedFeature)
            .ToList();

        await Assert.That(unsupported.Count).IsEqualTo(1);

        var location = unsupported[0].Location!;
        var actual = location.SourceTree!.GetText().ToString(location.SourceSpan);

        await Assert.That(actual).IsEqualTo(creation);
    }

    [Test]
    [Arguments("class")]
    [Arguments("struct")]
    public async Task Finding6_NullableGenericArray_KeepsElementType(string constraint)
    {
        var files = TranspileHelper.Transpile(
            $$"""
            [Transpile]
            public static class Probes
            {
                public static T?[] Values<T>(int n) where T : {{constraint}}
                {
                    var values = new T?[n];
                    return values;
                }
            }
            """
        );

        var (exitCode, output) = await StrictTypeCheck.Run(new Dictionary<string, string>(), files);

        await Assert.That(exitCode).IsEqualTo(0).Because(output);

        await Assert
            .That(files["probes.ts"])
            .Contains("new Array<T | null>(arrayLength(n)).fill(null)");
    }
}
