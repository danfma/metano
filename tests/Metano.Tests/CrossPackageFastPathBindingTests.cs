using Metano.Compiler.Diagnostics;
using Metano.Compiler.TypeScript;
using Metano.Compiler.TypeScript.Transformation;
using Microsoft.CodeAnalysis.CSharp;

namespace Metano.Tests;

/// <summary>
/// #961 (spec 013 FR-032): a fast path imported from another package keeps the
/// dispatcher wherever its bare name already stands for something the export
/// tables do not list — an <c>[Import]</c> or <c>[Emit]</c> of any referenced
/// assembly, or a binding of the calling file — and a cached consumer follows the
/// names its producer claims.
/// </summary>
public class CrossPackageFastPathBindingTests
{
    private const string Producer = """
        using Metano.Annotations;

        [assembly: TranspileAssembly]
        [assembly: EmitPackage("pkg-a")]

        namespace PkgA;

        [NoContainer]
        public static class Extras
        {
            public static int Twice(int x) => x * 2;

            public static int Twice(string s) => s.Length * 2;
        }

        public static class IntExtensions
        {
            public static int Pad(this int self, int v) => self + v;

            public static int Pad(this int self, string s) => self + s.Length;
        }
        """;

    /// <summary>A producer whose own <c>twiceX</c> renames the fast path to <c>twiceX$</c>.</summary>
    private const string RenamedFastPathProducer = """
        using Metano.Annotations;

        [assembly: TranspileAssembly]
        [assembly: EmitPackage("pkg-a")]

        namespace PkgA;

        [NoContainer]
        public static class Extras
        {
            public static int TwiceX(int v) => v + 1000;

            public static int Twice(int x) => x * 2;

            public static int Twice(string s) => s.Length * 2;
        }
        """;

    private static readonly IReadOnlyDictionary<string, string> ExtLib = new Dictionary<
        string,
        string
    >
    {
        ["index.ts"] = "export function twiceX(x: number): number { return x + 2000; }\n",
    };

    [Test]
    [Arguments("""[Import("twiceX", "ext-lib")]""", "public static int TwiceX(int x)", true)]
    [Arguments("""[Import("twiceX", "ext-lib")]""", "public static int TwiceX(int x)", false)]
    [Arguments(
        """[Emit("twiceX($0)"), Import("twiceX", "ext-lib")]""",
        "public static int Shifted(int x)",
        true
    )]
    public async Task ImportOfAnotherReferencedAssembly_KeepsItsModule(
        string annotation,
        string signature,
        bool declaresPackage
    )
    {
        var bindings = $$"""
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            {{(declaresPackage ? "[assembly: EmitPackage(\"pkg-b\")]" : "")}}

            namespace PkgB;

            [NoContainer]
            public static class ExtFacade
            {
                {{annotation}}
                {{signature}} => throw new System.NotSupportedException();
            }
            """;

        var facade = signature.Contains("TwiceX") ? "TwiceX" : "Shifted";

        var files = Transpile(
            Consumer(
                $$"""
                public static class Use
                {
                    public static string Run() => PkgB.ExtFacade.{{facade}}(1) + ":" + Extras.Twice(21);
                }
                """
            ),
            Producer,
            bindings
        );

        await Assert.That(files["app/use.ts"]).Contains("import { twiceX } from \"ext-lib\";");
        await Assert.That(files["app/use.ts"]).Contains("twice(21)");
        await Assert.That(await Run(files, Producer)).IsEqualTo("2001:42");
    }

    [Test]
    public async Task EmitTemplate_KeepsTheGlobalItSpells()
    {
        const string producer = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("pkg-a")]

            namespace PkgA;

            [NoContainer]
            public static class Extras
            {
                public static int Parse(int @int) => @int * 2;

                public static int Parse(string s) => 7;
            }
            """;

        var files = Transpile(
            Consumer(
                """
                public static class Js
                {
                    [Emit("parseInt($0)")]
                    public static int Number(string text) => throw new NotSupportedException();
                }

                public static class Use
                {
                    public static string Run() => Js.Number("21") + ":" + Extras.Parse(1);
                }
                """
            ),
            producer
        );

        await Assert.That(files["app/use.ts"]).Contains("import { parse } from \"pkg-a/pkg-a\";");
        await Assert.That(await Run(files, producer)).IsEqualTo("21:2");
    }

    [Test]
    [Arguments("local", "var twiceX = Extras.Twice(21); return twiceX;")]
    [Arguments(
        "lambda parameter",
        "Func<Func<int, int>, int> f = twiceX => Extras.Twice(twiceX(1)); return f(x => 21);"
    )]
    [Arguments(
        "pattern variable",
        "object o = 21; return o is int twiceX ? Extras.Twice(twiceX) : 0;"
    )]
    [Arguments(
        "foreach variable",
        "var r = 0; foreach (var twiceX in new[] { 21 }) r += Extras.Twice(twiceX); return r;"
    )]
    [Arguments("local of an extension call", "var padV = 20.Pad(22); return padV;")]
    [Arguments(
        "local function",
        "int TwiceX(int v) { return Extras.Twice(v); } return TwiceX(21);"
    )]
    [Arguments(
        "local function parameter",
        "int Go(Func<int, int> twiceX) { return Extras.Twice(twiceX(1)); } return Go(x => 21);"
    )]
    public async Task BindingOfTheCallingBody_NeverTakesTheCall(string binding, string body)
    {
        var files = Transpile(
            Consumer($$"""public static class Use { public static int Run() { {{body}} } }"""),
            Producer
        );

        await Assert.That(await Run(files, Producer)).IsEqualTo("42").Because(binding);
    }

    [Test]
    [Arguments(
        "public static int Go(Func<int, int> twiceX) => Extras.Twice(twiceX(1));",
        "x => 21"
    )]
    [Arguments("public static int Go(int padV) => padV.Pad(21);", "21")]
    [Arguments("[ObjectArgs] public static int Go(int twiceX) => Extras.Twice(twiceX);", "21")]
    public async Task ParameterOfTheCallingMethod_NeverTakesTheCall(string method, string argument)
    {
        var files = Transpile(
            Consumer(
                $$"""
                public static class Use
                {
                    {{method}}

                    public static int Run() => Go({{argument}});
                }
                """
            ),
            Producer
        );

        await Assert.That(await Run(files, Producer)).IsEqualTo("42");
    }

    [Test]
    [Arguments(
        "public static class Blocks { extension(int twiceX) { public int Go() => Extras.Twice(twiceX); } }",
        "21.Go()"
    )]
    [Arguments(
        "public static class Blocks { extension(int q) { public int Go(int twiceX) => Extras.Twice(twiceX); } }",
        "1.Go(21)"
    )]
    [Arguments(
        "public class Box { public int V = 21; public static int operator +(Box twiceX, int o) => Extras.Twice(twiceX.V); }",
        "new Box() + 1"
    )]
    [Arguments(
        "public class Box { public int V; public Box(Func<int, int> twiceX) { V = Extras.Twice(twiceX(1)); } }",
        "new Box(x => 21).V"
    )]
    public async Task ParameterOfAnotherCallable_NeverTakesTheCall(string type, string call)
    {
        var files = Transpile(
            Consumer(
                $$"""
                {{type}}

                public static class Use
                {
                    public static int Run() => {{call}};
                }
                """
            ),
            Producer
        );

        await Assert.That(await Run(files, Producer)).IsEqualTo("42");
    }

    [Test]
    public async Task ParameterRenamedLikeARenamedFastPath_NeverTakesTheCall()
    {
        var files = Transpile(
            Consumer(
                """
                public static class Use
                {
                    public static int Go(Func<int, int> twiceX) => Extras.Twice(twiceX(1));

                    public static int Run() => Go(x => 21);
                }
                """
            ),
            RenamedFastPathProducer
        );

        await Assert.That(await Run(files, RenamedFastPathProducer)).IsEqualTo("42");
    }

    [Test]
    public async Task BindingOfAnotherFile_LeavesTheFastPathAlone()
    {
        var files = Transpile(
            Consumer(
                """
                public static class Other
                {
                    public static int Echo(int twiceX) => twiceX;
                }

                public static class Use
                {
                    public static int Run() => Extras.Twice(Other.Echo(21));
                }
                """
            ),
            Producer
        );

        await Assert.That(files["app/use.ts"]).Contains("twiceX(Other.echo(21))");
        await Assert.That(await Run(files, Producer)).IsEqualTo("42");
    }

    /// <summary>
    /// A consumer's cached group is transformed again when its producer renames the
    /// parameter a fast path is named after: the group's closure covers the
    /// consumer's own types, so the key folds in the referenced fast paths.
    /// </summary>
    [Test]
    [Arguments("int count", "string s", "twiceCount(21)")]
    [Arguments("int s", "string x", "twiceS(21)")]
    public async Task GroupCache_FollowsTheFastPathsOfTheProducer(
        string first,
        string second,
        string expected
    )
    {
        var cacheDir = Directory.CreateTempSubdirectory("metano-961-").FullName;

        try
        {
            TransformWithCache(cacheDir, CachedProducer("int x", "string s"));

            await Assert
                .That(TransformWithCache(cacheDir, CachedProducer(first, second)))
                .Contains(expected);
        }
        finally
        {
            Directory.Delete(cacheDir, recursive: true);
        }
    }

    private static string CachedProducer(string first, string second) =>
        $$"""
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("pkg-a")]

            namespace PkgA;

            [NoContainer]
            public static class Extras
            {
                public static int Twice({{first}}) => 1;

                public static int Twice({{second}}) => 2;
            }
            """;

    private static string Consumer(string types) =>
        $$"""
            using System;
            using Metano.Annotations;
            using PkgA;

            [assembly: TranspileAssembly]

            namespace App;

            {{types}}
            """;

    private static CSharpCompilation CompileConsumer(string consumer, params string[] libraries) =>
        TranspileHelper.CompileConsumer(
            consumer,
            libraries
                .Select((source, index) => TranspileHelper.CompileLibrary(source, $"Lib{index}"))
                .ToArray()
        );

    private static Dictionary<string, string> Transpile(string consumer, params string[] libraries)
    {
        var compilation = CompileConsumer(consumer, libraries);
        var (ir, transformer) = TranspileHelper.NewTransformerWithIr(compilation);
        var printer = new Printer(moduleSpecifiers: transformer.ModuleSpecifiers);

        var files = transformer
            .TransformAll()
            .ToDictionary(file => file.FileName, file => printer.Print(file));

        var errors = ir
            .Diagnostics.Concat(transformer.Diagnostics)
            .Where(diagnostic => diagnostic.Severity == MetanoDiagnosticSeverity.Error)
            .ToList();

        return errors.Count == 0
            ? files
            : throw new InvalidOperationException(string.Join("\n", errors));
    }

    private static Task<string> Run(IReadOnlyDictionary<string, string> files, string producer)
    {
        const string driver = """
            import { Use } from './app/use.ts';

            console.log(String(Use.run()));
            """;

        return Support.BunTestRunner.Run(
            files,
            driver,
            ("pkg-a", TranspileHelper.Transpile(producer)),
            ("ext-lib", ExtLib)
        );
    }

    /// <summary>
    /// Transforms a consumer of <paramref name="producer"/> with the per-group cache in
    /// <paramref name="cacheDir"/>, writes the files there the way the host would, and
    /// returns <c>app/use.ts</c> as written.
    /// </summary>
    private static string TransformWithCache(string cacheDir, string producer)
    {
        var compilation = CompileConsumer(
            Consumer("public static class Use { public static int Run() => Extras.Twice(21); }"),
            producer
        );

        var (ir, _) = TranspileHelper.NewTransformerWithIr(compilation);
        var printer = new Printer();

        var transformer = new TypeTransformer(ir, compilation)
        {
            CacheOutputDir = cacheDir,
            CacheConfigurationFingerprint = "fp",
        };

        foreach (var file in transformer.TransformAll())
        {
            var path = Path.Combine(cacheDir, file.FileName);

            var content = transformer.CachedFileContents.TryGetValue(file.FileName, out var cached)
                ? cached
                : printer.Print(file);

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
        }

        return File.ReadAllText(Path.Combine(cacheDir, "app", "use.ts"));
    }
}
