using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

public class LocalFunctionLoweringTests
{
    [Test]
    public async Task OutArgumentsAndDefaults_UseTheSharedTupleLowering()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile] public class Probe
            {
                public static int Run()
                {
                    static bool Read(out int value, int input = 4) { value = input * 2; return true; }
                    return Read(out var result) ? result : 0;
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEmpty();

        await Assert.That(files["probe.ts"]).Contains("function read(input: number = 4)");
        await Assert.That(files["probe.ts"]).Contains("result");
        await Assert.That(files["probe.ts"]).DoesNotContain("Unsupported expression");
    }

    [Test]
    public async Task HoistedGenericRecursiveAndIteratorDeclarations_HaveFunctionShape()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System.Collections.Generic;
            [Transpile] public class Probe
            {
                public static int Run(int n)
                {
                    var result = Sum(n);
                    T Id<T>(T value) => value;
                    int Sum(int x) => x <= 0 ? 0 : Id<int>(x) + Sum(x - 1);
                    IEnumerable<int> Values() { yield return result; yield break; }
                    foreach (var value in Values()) result += value;
                    return result;
                }
            }
            """
        );

        var output = files["probe.ts"];

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEmpty();

        await Assert.That(output).Contains("function id<T>(value: T): T");
        await Assert.That(output).Contains("function sum(x: number): number");
        await Assert.That(output).Contains("function* values()");
        await Assert.That(output).DoesNotContain("static *run");
        await Assert.That(output).DoesNotContain("Probe.sum");
    }

    [Test]
    public async Task CapturedThis_UsesLexicalArrowAndAsyncUsesFunction()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System.Threading.Tasks;
            [Transpile] public class Probe
            {
                public int Value = 2;
                public int Run(int n)
                {
                    int Read(int x) => Value + x;
                    return Read(n);
                }
                public static async Task<int> Later()
                {
                    async Task<int> Read() { await Task.CompletedTask; return 3; }
                    return await Read();
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEmpty();

        await Assert.That(files["probe.ts"]).Contains("const read = (x: number): number =>");
        await Assert.That(files["probe.ts"]).Contains("async function read(): Promise<number>");
    }

    [Test]
    public async Task CapturedThis_ReferencedBeforeDeclaration_ReportsMs0001AtSource()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile] public class Probe
            {
                public int Value;
                public int Run() { return Read(); int Read() => Value; }
            }
            """
        );

        var error = diagnostics.Single(d => d.Code == DiagnosticCodes.UnsupportedFeature);
        await Assert.That(error.Severity).IsEqualTo(MetanoDiagnosticSeverity.Error);
        await Assert.That(error.Message).Contains("before its declaration");
        await Assert.That(error.Location).IsNotNull();
    }

    [Test]
    public async Task LocalFunctionNames_AreDisambiguatedWithLocals()
    {
        var output = TranspileHelper.Transpile(
            """
            [Transpile] public class Probe
            {
                public static int Run()
                {
                    var twice = 3;
                    int Twice(int value) => value + twice;
                    return Twice(2);
                }
            }
            """
        )["probe.ts"];

        await Assert.That(output).Contains("function twice$1");
        await Assert.That(output).Contains("return twice$1(2)");
    }
}
