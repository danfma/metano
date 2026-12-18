using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// An enum nested in a type is declared before the code that reads it while the
/// module loads — a static initializer, a module variable — whatever the shape
/// its container lowers to (#783).
/// </summary>
public class NestedEnumLoadOrderTests
{
    private const string Source = """
        [assembly: TranspileAssembly]

        // Emitted as a class, but a [PlainObject] sibling keeps its companion namespace.
        public static class Palette
        {
            public enum Color
            {
                Red,
                Green,
            }

            [Flags]
            public enum Channels
            {
                None = 0,
                Hue = 1,
                Alpha = 2,
            }

            [StringEnum]
            public enum Finish
            {
                Matte,
                Gloss,
            }

            [PlainObject]
            public record Swatch(Color Color, int Size);

            public static readonly Color Default = Color.Green;
            public static readonly Channels All = Channels.Hue | Channels.Alpha;
            public static readonly Finish Surface = Finish.Gloss;

            public static Color Pick() => Color.Green;
        }

        // Emits module functions: an extension class.
        public static class Modular
        {
            public enum Kind
            {
                A,
                B,
            }

            public static Kind Current = Kind.B;

            public static int Twice(this int value) => value * 2;
        }

        [ExportedAsModule]
        public static class Levels
        {
            public class Holder
            {
                public static Level Value = Level.High;
            }

            public enum Level
            {
                Low,
                High,
            }

            public static Level Initial = Level.High;

            public static int Held() => (int)Holder.Value;
        }

        // A class nested in a companion namespace, with an enum of its own.
        public static class Outer
        {
            [PlainObject]
            public record Point(int X);

            public static class Inner
            {
                public enum Shade
                {
                    Dark,
                    Light,
                }

                public static readonly Shade Default = Shade.Light;
            }

            public static Inner.Shade Read() => Inner.Default;
        }

        public static class Reader
        {
            public static readonly Palette.Color Copied = Palette.Color.Green;

            public static string Run() =>
                string.Join(
                    ";",
                    $"field={(int)Palette.Default}",
                    $"method={(int)Palette.Pick()}",
                    $"flags={(int)Palette.All}",
                    $"stringEnum={Palette.Surface == Palette.Finish.Gloss}",
                    $"otherModule={(int)Copied}",
                    $"moduleFunctions={(int)Modular.Current}",
                    $"exportedAsModule={(int)Levels.Initial}",
                    $"nestedClass={Levels.Held()}",
                    $"companionMember={(int)Outer.Read()}",
                    $"companionEnum={(int)Outer.Inner.Shade.Light}",
                    $"extension={3.Twice()}"
                );
        }
        """;

    [Test]
    public async Task NestedEnums_PassTsgo()
    {
        var (exitCode, output) = await Support.StrictTypeCheck.Run(
            TranspileHelper.Transpile(Source),
            new Dictionary<string, string>()
        );

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    [Test]
    public async Task NestedEnums_AreReadableWhileTheModulesLoad()
    {
        var output = await Support.BunTestRunner.Run(
            TranspileHelper.Transpile(Source),
            """
            import { Reader } from "./reader.ts";

            console.log(Reader.run());
            """
        );

        await Assert
            .That(output.Split(';'))
            .IsEquivalentTo(
                [
                    "field=1",
                    "method=1",
                    "flags=3",
                    "stringEnum=True",
                    "otherModule=1",
                    "moduleFunctions=1",
                    "exportedAsModule=1",
                    "nestedClass=1",
                    "companionMember=1",
                    "companionEnum=1",
                    "extension=6",
                ],
                TUnit.Assertions.Enums.CollectionOrdering.Matching
            );
    }

    [Test]
    public async Task TypeNestedInABrandedType_IsReported()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [assembly: TranspileAssembly]

            [Branded]
            public readonly record struct UserId(string Value)
            {
                public enum Kind
                {
                    Member,
                    Admin,
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Select(d => (d.Code, d.Message)))
            .IsEquivalentTo([
                (
                    DiagnosticCodes.UnsupportedFeature,
                    "'UserId.Kind' is not supported: the const of a [Branded] type cannot merge "
                        + "with the namespace of its nested types. Declare it beside the type."
                ),
            ]);
    }

    [Test]
    public async Task EnumBelowATypeOnlyChildOfABrandedType_IsReported()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [assembly: TranspileAssembly]

            [Branded]
            public readonly record struct UserId(string Value)
            {
                public interface ITagged
                {
                    public enum Mode
                    {
                        Manual,
                    }
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Select(d => (d.Code, d.Message)))
            .IsEquivalentTo([
                (
                    DiagnosticCodes.UnsupportedFeature,
                    "'UserId.ITagged' is not supported: the const of a [Branded] type cannot "
                        + "merge with the namespace of its nested types. Declare it beside the type."
                ),
            ]);
    }

    [Test]
    public async Task TypeNestedInABrandedType_ThatCollidesWithNothing_IsNotReported()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [assembly: TranspileAssembly]

            [Branded]
            public readonly record struct UserId(string Value)
            {
                public interface ITagged
                {
                    string Tag { get; }
                }

                [PlainObject]
                public record Audit(int Count);

                private enum Kind
                {
                    Member,
                    Admin,
                }

                public static int Rank() => (int)Kind.Admin;
            }
            """
        );

        await Assert.That(diagnostics).IsEmpty();

        var (exitCode, typeCheck) = await Support.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        await Assert.That(typeCheck).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    [Test]
    public async Task EnumBesideAPlainObject_IsDeclaredAtModuleLevel()
    {
        var output = TranspileHelper.Transpile(Source)["palette.ts"];

        await Assert.That(output).Contains("const Palette$Color = {");
        await Assert.That(output).Contains("static get Color()");
        await Assert.That(output).Contains("type Color = Palette$Color;");
    }

    [Test]
    public async Task EnumOfAModuleShapedClass_IsDeclaredAheadOfItsVariables()
    {
        var output = TranspileHelper.Transpile(Source)["modular.ts"];

        var declaration = output.IndexOf("export const Kind = {", StringComparison.Ordinal);
        var variable = output.IndexOf("let current", StringComparison.Ordinal);

        await Assert.That(declaration).IsNotEqualTo(-1);
        await Assert.That(declaration).IsLessThan(variable);
    }
}
