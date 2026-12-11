using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// Under <c>[assembly: TranspileAssembly]</c>, a type nested without a
/// <c>[Transpile]</c> of its own is emitted, so the runtime questions its code asks
/// reach their descriptors as a top-level type's do (#914): a type test of an
/// interface, a <c>typeof</c> and a pattern over an enum. So are the members of a
/// C# 14 extension block, an unnamed nested type that no <c>[Transpile]</c> marks.
/// Before #914 the type test failed the compile with the internal error that the
/// scan and the bridge disagree (spec 011 D29), and a struct default read there
/// called a <c>$default</c> the struct did not declare.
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

    [Test]
    public async Task ExtensionBlockOfTranspiledClass_ReachesItsDescriptorsAndDefaults()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile]
            public interface IShape { }

            [Transpile]
            public class Square : IShape { }

            [Transpile]
            public struct Point
            {
                public int X;

                public Point(int x)
                {
                    X = x;
                }
            }

            [Transpile]
            public static class Ext
            {
                extension(object o)
                {
                    public bool IsShape => o is IShape;

                    public Point Origin => default;
                }
            }

            [Transpile]
            public static class Use
            {
                public static string Run() =>
                    $"{new Square().IsShape}|{"x".IsShape}|{"x".Origin.X}";
            }
            """
        );

        await Assert.That(files["point.ts"]).Contains("static $default(): Point {");

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        var driver = """
            import { Use } from './use.ts';

            console.log(Use.run());
            """;

        await Assert.That(await Support.BunTestRunner.Run(files, driver)).IsEqualTo("True|False|0");
    }
}
