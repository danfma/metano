using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// Under <c>[assembly: TranspileAssembly]</c>, a type nested without a
/// <c>[Transpile]</c> of its own is emitted, so the runtime questions its code asks
/// reach their descriptors as a top-level type's do (#914): a type test of an
/// interface, a <c>typeof</c> and a pattern over an enum.
/// </summary>
public class NestedTypeRuntimeQuestionTests
{
    [Test]
    public async Task NestedTypeWithoutTranspile_UnderTranspileAssembly_ReachesItsDescriptors()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [assembly: TranspileAssembly]

            public interface IShape { }

            public class Square : IShape { }

            public enum Tone
            {
                Low,
                High,
            }

            public class Host
            {
                public class Check
                {
                    public static bool IsShape(object o) => o is IShape;

                    public static string NameOf() => typeof(Square).Name;

                    public static string ToneOf(object o) => o is Tone t ? t.ToString() : "none";
                }
            }

            public static class Use
            {
                public static string Run() =>
                    $"{Host.Check.IsShape(new Square())}|{Host.Check.IsShape("x")}"
                    + $"|{Host.Check.NameOf()}|{Host.Check.ToneOf(Tone.High)}";
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        var driver = """
            import { Use } from './use.ts';

            console.log(Use.run());
            """;

        await Assert
            .That(await Support.BunTestRunner.Run(files, driver))
            .IsEqualTo("True|False|Square|High");
    }
}
