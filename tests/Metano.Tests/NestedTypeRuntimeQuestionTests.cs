using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// The runtime-question scan covers the code of every nested type the targets emit
/// (#914), so a type test there reaches its descriptor instead of failing the check
/// that the scan and the bridge agree (spec 011 D29).
/// </summary>
public class NestedTypeRuntimeQuestionTests
{
    /// <summary>
    /// Under <c>[assembly: TranspileAssembly]</c>, a type nested without a
    /// <c>[Transpile]</c> of its own is emitted, so its type test of an interface,
    /// its <c>typeof</c> and its pattern over an enum reach their descriptors as a
    /// top-level type's do.
    /// </summary>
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

    /// <summary>
    /// A C# 14 extension block is an unnamed nested type that no <c>[Transpile]</c>
    /// marks, even without <c>[assembly: TranspileAssembly]</c>. Its members' type
    /// test reaches the interface's descriptor, and a struct default read in a member
    /// calls a <c>$default</c> the struct declares.
    /// </summary>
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

    /// <summary>
    /// The targets emit both accessors of a public extension-block property or
    /// indexer, a narrower accessor included, so the type tests in those accessors
    /// reach their descriptors: a setter's type test the scan missed would fail the
    /// compile with the scan/bridge agreement error (spec 011 D29).
    /// </summary>
    [Test]
    public async Task NarrowerAccessorOfExtensionBlockProperty_ReachesItsDescriptors()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile]
            public interface IShape { }

            [Transpile]
            public class Square : IShape { }

            [Transpile]
            public static class Ext
            {
                extension(object o)
                {
                    public bool Settable
                    {
                        get => true;
                        private set { _ = o is IShape; }
                    }

                    public bool this[int i]
                    {
                        get => i > 0;
                        private set { _ = o is IShape; }
                    }

                    public bool Readable
                    {
                        private get => o is IShape;
                        set { }
                    }
                }
            }

            [Transpile]
            public static class Use
            {
                public static string Run() => $"{new Square().Settable}";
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

        await Assert.That(await Support.BunTestRunner.Run(files, driver)).IsEqualTo("True");
    }

    /// <summary>
    /// The targets emit an extension block's members of any accessibility (#805),
    /// so unsupported reflection in a private or internal one reports
    /// <c>MS0049</c> as in the public one beside them.
    /// </summary>
    [Test]
    public async Task NonPublicExtensionBlockMember_ReportsUnsupportedReflection()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System;
            using System.Collections.Generic;

            [Transpile]
            public static class Ext
            {
                extension(object o)
                {
                    private Type Hidden => typeof(Dictionary<,>);

                    internal Type Internal => typeof(HashSet<>);

                    public Type Shown => typeof(List<>);
                }
            }
            """
        );

        var unsupported = diagnostics
            .Where(d => d.Code == DiagnosticCodes.UnsupportedReflection)
            .ToList();

        await Assert.That(unsupported).Count().IsEqualTo(3);
        await Assert.That(unsupported.Any(d => d.Message.Contains("Dictionary"))).IsTrue();
        await Assert.That(unsupported.Any(d => d.Message.Contains("HashSet"))).IsTrue();
        await Assert.That(unsupported.Any(d => d.Message.Contains("List"))).IsTrue();
    }

    /// <summary>
    /// An extension operator <c>ExtensionOperators</c> does not lower is not emitted
    /// (it reports <c>MS0001</c>), so unsupported reflection in its body reports no
    /// <c>MS0049</c>.
    /// </summary>
    [Test]
    public async Task UnloweredExtensionOperator_ReportsNoUnsupportedReflection()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System;
            using System.Collections.Generic;

            [Transpile]
            public class Box
            {
                public int Count;
            }

            [Transpile]
            public static class Ext
            {
                extension(Box b)
                {
                    public void operator +=(int i)
                    {
                        var t = typeof(List<>);
                    }
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedReflection))
            .IsEmpty();

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .Contains(d => d.Message.Contains("extension operator"));
    }

    /// <summary>
    /// The targets build no overload dispatcher for an extension block, so the
    /// overloads of its members test none of their parameters: their
    /// overlapping <c>[PlainObject]</c> shapes report no <c>MS0047</c>, while the
    /// same overloads on the static class itself, whose dispatcher tests them, still do.
    /// </summary>
    [Test]
    public async Task ExtensionBlockOverloads_ReportNoShapeOverlap()
    {
        var (_, blockDiagnostics) = TranspileHelper.TranspileWithDiagnostics(
            OverlappingOverloads(
                """
                extension(object o)
                {
                    public int Pick(PA a) => a.X;

                    public int Pick(PB b) => b.Y;
                }
                """
            )
        );

        await Assert
            .That(blockDiagnostics.Where(d => d.Code == DiagnosticCodes.PlainObjectShapeOverlap))
            .IsEmpty();

        var (_, classDiagnostics) = TranspileHelper.TranspileWithDiagnostics(
            OverlappingOverloads(
                """
                public static int Pick(PA a) => a.X;

                public static int Pick(PB b) => b.Y;
                """
            )
        );

        await Assert
            .That(classDiagnostics.Where(d => d.Code == DiagnosticCodes.PlainObjectShapeOverlap))
            .IsNotEmpty();
    }

    /// <summary>
    /// A static class whose <paramref name="members"/> take the overlapping
    /// <c>[PlainObject]</c> shapes <c>PA</c> and <c>PB</c>.
    /// </summary>
    private static string OverlappingOverloads(string members) =>
        $$"""
            [Transpile, PlainObject]
            public record PA(int X);

            [Transpile, PlainObject]
            public record PB(int X, int Y);

            [Transpile]
            public static class Ext
            {
            {{members}}
            }
            """;
}
