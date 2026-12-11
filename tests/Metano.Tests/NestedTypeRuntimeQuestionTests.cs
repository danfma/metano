using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// The runtime-question scan covers the code of every nested type the targets emit
/// (#914). Before the fix, a type test in such code failed the compile with the
/// internal error that the scan and the bridge disagree (spec 011 D29).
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
    /// The targets emit only an extension block's public members, so reflection no
    /// descriptor answers in a private or internal one reports nothing.
    /// </summary>
    [Test]
    public async Task NonPublicExtensionBlockMember_IsNotScanned()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System;
            using System.Collections.Generic;

            [Transpile]
            public static class Ext
            {
                extension(object o)
                {
                    private Type Hidden => typeof(List<>);

                    internal Type Internal => typeof(Dictionary<,>);

                    public bool IsText => o is string;
                }
            }

            [Transpile]
            public static class Use
            {
                public static string Run() => $"{"x".IsText}|{1.IsText}";
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedReflection))
            .IsEmpty();

        var driver = """
            import { Use } from './use.ts';

            console.log(Use.run());
            """;

        await Assert.That(await Support.BunTestRunner.Run(files, driver)).IsEqualTo("True|False");
    }
}
