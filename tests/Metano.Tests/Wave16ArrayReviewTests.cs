using Metano.Compiler.Diagnostics;
using Metano.Compiler.Extraction;
using Metano.Compiler.TypeScript.Bridge;
using Metano.Tests.TreeShaking;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Tests;

/// <summary>Retained reproductions of Group B review findings 4 and 6 (#840).</summary>
public class Wave16ArrayReviewTests
{
    [Test]
    public async Task ConcreteRectangularInitializer_ReportsAtTheCreation()
    {
        const string creation = "new int[,] { { 1, 2 } }";

        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile]
            public static class Probes
            {
                public static int[,] Grid() => new int[,] { { 1, 2 } };
            }
            """
        );

        var unsupported = diagnostics.Single(d => d.Code == DiagnosticCodes.UnsupportedFeature);

        await Assert
            .That(
                unsupported
                    .Location!.SourceTree!.GetText()
                    .ToString(unsupported.Location.SourceSpan)
            )
            .IsEqualTo(creation);
    }

    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    [Arguments(true, true)]
    public async Task RectangularRejection_IsIndependentOfGenericDefaults(
        bool defaults,
        bool reject
    )
    {
        var tree = CSharpSyntaxTree.ParseText(
            "class Probe { int[,] Grid() => new int[,] { { 1, 2 } }; }"
        );

        var compilation = CSharpCompilation.Create(
            "Probe",
            [tree],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)]
        );

        var creation = tree.GetRoot()
            .DescendantNodes()
            .OfType<ArrayCreationExpressionSyntax>()
            .Single();

        var diagnostics = new List<MetanoDiagnostic>();
        var context = new IrExtractionContext(null, compilation)
        {
            LowersGenericArrayCreation = defaults,
            RejectsRectangularArrayCreation = reject,
        };

        using var recording = ExtractionDiagnostics.Open(diagnostics.Add);

        var ir = new IrExpressionExtractor(compilation.GetSemanticModel(tree), context).Extract(
            creation
        );

        var emitted = Metano.Compiler.TypeScript.DeferredHelperNames.Resolve(
            new Metano.Compiler.TypeScript.Printer().PrintExpressionFragment(
                IrToTsExpressionBridge.Map(ir, IrToTsBridgeContext.For(null))
            ),
            null
        );

        // With rejection off, this is origin/main's legacy extraction path:
        // the nested initializer throws, and the outer array loses its rank.
        await Assert.That(diagnostics.Count).IsEqualTo(1);

        await Assert
            .That(diagnostics[0].Location!.SourceSpan)
            .IsEqualTo(reject ? creation.Span : creation.Initializer!.Expressions[0].Span);

        await Assert
            .That(emitted)
            .IsEqualTo(
                reject
                    ? "throwError(new Error(\"Unsupported expression: ArrayCreationExpression\"))"
                    : "[throwError(new Error(\"Unsupported expression: ArrayInitializerExpression\"))]"
            );

        var native = new int[,]
        {
            { 1, 2 },
        };
        await Assert.That($"{native.Rank}|{native.Length}|{native[0, 1]}").IsEqualTo("2|2|2");
    }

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
