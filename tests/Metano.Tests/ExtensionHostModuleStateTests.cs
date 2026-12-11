using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// Static fields and auto-properties of an extension container, a static class
/// TypeScript emits as a module of functions (FR-032), become module variables
/// the same way a containerless class's do: the module declares and exports
/// them, and other files import and read them as bare identifiers. Whatever a
/// module cannot keep reports MS0001, as for a containerless class (#859).
/// </summary>
public class ExtensionHostModuleStateTests
{
    private const string Host = """
        [Transpile]
        public static class Host
        {
            public const int Base = 3;
            public static readonly string Label = "h";
            public static int Hits = 7;
            public static int Step { get; set; } = 2;

            public static int Twice(this int x) => x * 2;

            public static void Hit() => Hits += Step;
        }
        """;

    private const string Reader = """

        [Transpile]
        public class Reader
        {
            public static int Read() =>
                Host.Hits + Host.Step + Host.Base + 1.Twice() + Host.Label.Length;
        }
        """;

    [Test]
    public async Task StaticFieldsAndAutoProperties_EmitModuleVariables()
    {
        var files = TranspileHelper.Transpile(Host);

        var host = files["host.ts"];
        await Assert.That(host).Contains("export const Base: number = 3;");
        await Assert.That(host).Contains("export const label: string = \"h\";");
        await Assert.That(host).Contains("export let hits: number = 7;");
        await Assert.That(host).Contains("export let step: number = 2;");
        await Assert.That(host).Contains("hits = (hits + step) | 0;");
        await Assert.That(host).DoesNotContain("export class Host");
    }

    [Test]
    public async Task ReadFromAnotherFile_ImportsAndFlattens()
    {
        var files = TranspileHelper.Transpile(Host + Reader);

        var reader = files["reader.ts"];

        await Assert
            .That(reader)
            .Contains("import { Base, hits, label, step, twice } from \"./host.js\";");

        await Assert
            .That(reader)
            .Contains("return (hits + step + Base + twice(1) + label.length) | 0;");

        await Assert.That(reader).DoesNotContain("Host.hits");

        await Assert
            .That(files["index.ts"])
            .Contains("export { Base, hit, hits, label, step, twice } from \"./host.js\";");
    }

    [Test]
    public async Task UsingStaticRead_ImportsAndFlattens()
    {
        var files = TranspileHelper.Transpile(
            "using static Host;\n"
                + Host
                + """

                [Transpile]
                public class Reader
                {
                    public static int Read() => Hits + Step;
                }
                """
        );

        var reader = files["reader.ts"];
        await Assert.That(reader).Contains("import { hits, step } from \"./host.js\";");
        await Assert.That(reader).Contains("return (hits + step) | 0;");
    }

    [Test]
    public async Task Output_TypeChecksUnderStrict()
    {
        var files = TranspileHelper.Transpile(Host + Reader);

        var (exitCode, errors) = await Support.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        await Assert.That(errors).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    [Test]
    public async Task ModuleState_KeepsTheCSharpValues()
    {
        var files = TranspileHelper.Transpile(Host + Reader);

        var driver = """
            import { Reader } from './reader.ts';
            import { hit } from './host.ts';

            const before = Reader.read();
            hit();
            console.log(`${before}:${Reader.read()}`);
            """;

        // 7 + 2 + 3 + 2 + 1 = 15, then Hits becomes 9.
        await Assert.That(await Support.BunTestRunner.Run(files, driver)).IsEqualTo("15:17");
    }

    [Test]
    public async Task PrivateField_StaysModuleLocal()
    {
        var files = TranspileHelper.Transpile(
            """
            [Transpile]
            public static class Host
            {
                private static int Seed = 3;

                public static int Scale(this int x) => x * Seed;
            }
            """
        );

        await Assert.That(files["host.ts"]).Contains("let seed: number = 3;");
        await Assert.That(files["host.ts"]).DoesNotContain("export let seed");
        await Assert.That(files["index.ts"]).DoesNotContain("seed");
    }

    [Test]
    public async Task ReservedWordField_IsEscapedAtBothSites()
    {
        var files = TranspileHelper.Transpile(
            """
            [Transpile]
            public static class Host
            {
                public static int Default = 1;

                public static int Twice(this int x) => x * 2;
            }

            [Transpile]
            public class Reader
            {
                public static int Read() => Host.Default;
            }
            """
        );

        await Assert.That(files["host.ts"]).Contains("export let default_: number = 1;");
        await Assert.That(files["reader.ts"]).Contains("return default_;");
    }

    [Test]
    public async Task ImportedHolder_KeepsQualifiedRead()
    {
        var files = TranspileHelper.Transpile(
            """
            [Transpile, Import("Host", "acme-host")]
            public static class Host
            {
                public static int Hits = 7;

                public static int Twice(this int x) => x * 2;
            }

            [Transpile]
            public class Reader
            {
                public static int Read() => Host.Hits;
            }
            """
        );

        await Assert.That(files["reader.ts"]).Contains("return Host.hits;");
        await Assert.That(files.Keys).DoesNotContain("host.ts");
    }

    [Test]
    public async Task Dart_KeepsTheHostClass()
    {
        var (files, _) = DartTranspileHelper.Transpile(Host + Reader);

        var dart = string.Join("\n", files.Values);
        await Assert.That(dart).Contains("class Host");
        await Assert.That(dart).Contains("Host.hits");
    }

    [Test]
    public async Task CrossPackageRead_ImportsFromPackage()
    {
        var library = """
            [assembly: TranspileAssembly]
            [assembly: EmitPackage("@scope/lib")]

            namespace MyLib.Text;

            public static class Strings
            {
                public static readonly string Separator = ", ";

                public static string Join(this string a, string b) => a + Separator + b;
            }
            """;

        var consumer = """
            [assembly: TranspileAssembly]

            namespace App;

            public class Joiner
            {
                public string Read() => MyLib.Text.Strings.Separator;
            }
            """;

        var output = TranspileHelper.TranspileWithLibrary(library, consumer)["app/joiner.ts"];

        await Assert.That(output).Contains("import { separator } from \"@scope/lib/my-lib/text\";");

        await Assert.That(output).Contains("return separator;");
    }

    [Test]
    public async Task WriteFromAnotherFile_ReportsUnsupported()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Host
                + """

                [Transpile]
                public class Clicker
                {
                    public void Click() => Host.Hits++;
                }
                """
        );

        var rejected = UnsupportedFeatures(diagnostics);
        await Assert.That(rejected.Count).IsEqualTo(1);
        await Assert.That(rejected[0].Message).Contains("assigned outside the file");
    }

    [Test]
    public async Task ParameterShadowingModuleVariable_ReportsUnsupported()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile]
            public static class Host
            {
                public static int Hits = 7;

                public static int Add(this int hits) => hits + Hits;
            }
            """
        );

        var rejected = UnsupportedFeatures(diagnostics);
        await Assert.That(rejected.Count).IsEqualTo(1);
        await Assert.That(rejected[0].Message).Contains("'hits'");
    }

    [Test]
    public async Task StaticConstructor_ReportsUnsupported()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile]
            public static class Host
            {
                public static readonly int Computed;

                static Host()
                {
                    Computed = 42;
                }

                public static int Twice(this int x) => x * 2;
            }
            """
        );

        var rejected = UnsupportedFeatures(diagnostics);
        await Assert.That(rejected.Count).IsEqualTo(1);
        await Assert.That(rejected[0].Message).Contains("static constructor");
    }

    [Test]
    public async Task ComputedStaticProperty_ReportsUnsupported()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile]
            public static class Host
            {
                public static int Hits = 7;
                public static int Doubled => Hits * 2;

                public static int Twice(this int x) => x * 2;
            }
            """
        );

        var rejected = UnsupportedFeatures(diagnostics);
        await Assert.That(rejected.Count).IsEqualTo(1);
        await Assert.That(rejected[0].Message).Contains("'Host.Doubled'");
        await Assert.That(files["host.ts"]).DoesNotContain("let doubled");
    }

    [Test]
    public async Task VariableClashingWithContainerlessExport_ReportsNameClash()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Host
                + """

                [Transpile, NoContainer]
                public static class Limits
                {
                    public static int Hits;
                }
                """
        );

        await Assert
            .That(
                diagnostics.Any(d =>
                    d.Code == DiagnosticCodes.NoContainerFactoryNameClash
                    && d.Message.Contains("'hits'")
                )
            )
            .IsTrue();
    }

    private static List<MetanoDiagnostic> UnsupportedFeatures(
        IEnumerable<MetanoDiagnostic> diagnostics
    ) => diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature).ToList();
}
