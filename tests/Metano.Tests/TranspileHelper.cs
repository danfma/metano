using System.Reflection;
using Metano.Annotations;
using Metano.Compiler;
using Metano.Compiler.Frontend.Roslyn;
using Metano.Compiler.IR;
using Metano.Compiler.Mappings;
using Metano.Compiler.TypeScript;
using Metano.Compiler.TypeScript.Transformation;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using ReflectionAssembly = System.Reflection.Assembly;

namespace Metano.Tests;

/// <summary>
/// Helper that compiles inline C# code and transpiles it to TypeScript using Metano.
/// <para>
/// Metadata references are built once per test run (see <see cref="BaseReferences"/>).
/// Before caching, every test re-scanned the runtime directory and created ~200
/// <see cref="MetadataReference"/>s from scratch — with 450+ tests that amounts to
/// ~100k metadata loads per run and the corresponding memory churn. Sharing a single
/// read-only list keeps the same compilation semantics while trimming both memory
/// and wall-clock time.
/// </para>
/// </summary>
public static class TranspileHelper
{
    /// <summary>The <c>using</c> directives every compiled source starts with, one per line.</summary>
    private const string Prelude = """
        using System;
        using System.Threading.Tasks;
        using Metano.Annotations;
        """;

    /// <summary>
    /// A second set of <see cref="MetadataReference"/>s over the same files. A library
    /// compiled against it binds its own base class library symbols, so a consumer built
    /// on <see cref="BaseReferences"/> has to retarget it.
    /// </summary>
    private static readonly Lazy<IReadOnlyList<MetadataReference>> RetargetingBaseReferences = new(
        BuildBaseReferences
    );

    /// <summary>The lines the compiled source has before the given one.</summary>
    internal static int PreludeLineCount { get; } = Prelude.Split('\n').Length;

    /// <summary>
    /// Shared base set of metadata references — the runtime BCL (everything under the
    /// current runtime directory) plus Metano.Annotations. Built exactly once per
    /// test process and reused across every <see cref="Transpile"/> /
    /// <see cref="CompileLibrary"/> / <see cref="TranspileWithLibrary"/> call.
    /// </summary>
    internal static IReadOnlyList<MetadataReference> BaseReferences { get; } =
        BuildBaseReferences();

    /// <summary>
    /// The shared local-regeneration switch of the golden tests
    /// (<c>METANO_UPDATE_GOLDENS=1</c> rewrites the expected files; CI never
    /// sets it). The golden files are read from the build output (copied to
    /// <c>bin/</c>), so the update mode writes back to the source tree.
    /// <see cref="AssertGolden"/> is the only reader of the golden files.
    /// </summary>
    private static bool UpdateGoldensRequested =>
        Environment.GetEnvironmentVariable("METANO_UPDATE_GOLDENS") == "1";

    private static List<MetadataReference> BuildBaseReferences()
    {
        var references = new List<MetadataReference>
        {
            MetadataReference.CreateFromFile(typeof(object).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(Console).Assembly.Location),
            MetadataReference.CreateFromFile(typeof(TranspileAttribute).Assembly.Location),
        };

        var seen = new HashSet<string>(references.Select(r => r.Display!), StringComparer.Ordinal);
        var runtimeDir = Path.GetDirectoryName(typeof(object).Assembly.Location)!;

        foreach (var dll in Directory.GetFiles(runtimeDir, "*.dll"))
        {
            if (!seen.Add(dll))
                continue;

            try
            {
                references.Add(MetadataReference.CreateFromFile(dll));
            }
            catch
            {
                // Skip assemblies that can't be loaded (design-time-only, ref-only, etc.).
            }
        }

        var netstandardPath = Path.Combine(runtimeDir, "netstandard.dll");

        if (File.Exists(netstandardPath) && seen.Add(netstandardPath))
            references.Add(MetadataReference.CreateFromFile(netstandardPath));

        return references;
    }

    /// <summary>
    /// Global invariant for every transpiled output: a deferred runtime helper
    /// name (<see cref="DeferredHelperNames"/>) must never reach the printed
    /// text — <see cref="Printer.Print"/> resolves each wrap to the file's
    /// alias or the plain name, so a marker in the output means a print path
    /// bypassed the resolution pass. Sources that spell a marker character are
    /// exempt: verbatim text keeps it.
    /// </summary>
    private static void ThrowOnDeferredHelperNameLeak(string fileName, string content)
    {
        if (
            content.IndexOf(DeferredHelperNames.Open) >= 0
            || content.IndexOf(DeferredHelperNames.Close) >= 0
        )
            throw new InvalidOperationException(
                $"{fileName} leaked an unresolved deferred runtime helper name; "
                    + "every print must go through Printer.Print."
            );
    }

    /// <summary>Whether a source spells a marker character, as itself or as an escape.</summary>
    private static bool SpellsMarker(CSharpCompilation compilation) =>
        compilation.SyntaxTrees.Any(tree =>
        {
            var text = tree.ToString();

            return text.Any(DeferredHelperNames.IsMarker)
                || text.Contains("\\uE00", StringComparison.OrdinalIgnoreCase);
        });

    private static SyntaxTree ParseSource(string csharpSource)
    {
        var source = $"""
            {Prelude}
            {csharpSource}
            """;

        return CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Preview));
    }

    private static CSharpCompilation CompileAssembly(
        string csharpSource,
        string assemblyName,
        OutputKind outputKind,
        IEnumerable<MetadataReference>? extraReferences = null,
        IReadOnlyList<MetadataReference>? baseReferences = null
    )
    {
        var compilation = CreateCompilation(
            csharpSource,
            assemblyName,
            outputKind,
            extraReferences,
            baseReferences
        );

        ThrowOnErrors(compilation.GetDiagnostics(), $"C# compilation ({assemblyName})");

        return compilation;
    }

    private static void ThrowOnErrors(IEnumerable<Diagnostic> diagnostics, string stage)
    {
        var errors = diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).ToList();

        if (errors.Count > 0)
            throw new InvalidOperationException(
                $"{stage} failed:\n" + string.Join("\n", errors.Select(e => e.ToString()))
            );
    }

    private static CSharpCompilation CreateCompilation(
        string csharpSource,
        string assemblyName,
        OutputKind outputKind,
        IEnumerable<MetadataReference>? extraReferences = null,
        IReadOnlyList<MetadataReference>? baseReferences = null
    )
    {
        var tree = ParseSource(csharpSource);

        var frameworkReferences = baseReferences ?? BaseReferences;

        var references = extraReferences is null
            ? frameworkReferences
            : frameworkReferences.Concat(extraReferences);

        return CSharpCompilation.Create(
            assemblyName,
            [tree],
            references,
            new CSharpCompilationOptions(outputKind)
        );
    }

    /// <summary>
    /// Builds a <see cref="TypeTransformer"/> wired to the IR the
    /// <see cref="CSharpSourceFrontend"/> would produce in production. Lets
    /// individual tests poke at the transformer's internal state (e.g.,
    /// <c>CrossPackageDependencies</c>) without having to recreate the IR
    /// extraction boilerplate.
    /// </summary>
    public static TypeTransformer NewTransformer(CSharpCompilation compilation) =>
        NewTransformerWithIr(compilation).Transformer;

    /// <summary>
    /// Variant of <see cref="NewTransformer"/> that also returns the
    /// <see cref="IrCompilation"/> produced by the frontend. Tests that
    /// inspect diagnostics raised during extraction (for example, cross-
    /// assembly <c>[Import]</c> collisions) merge <c>ir.Diagnostics</c>
    /// with <c>transformer.Diagnostics</c> to see what the host would
    /// ultimately report.
    /// </summary>
    public static (IrCompilation Ir, TypeTransformer Transformer) NewTransformerWithIr(
        CSharpCompilation compilation
    )
    {
        var ir = new CSharpSourceFrontend().ExtractFromCompilation(
            compilation,
            groupingPolicy: new TypeScriptTarget().GroupingPolicy
        );

        return (ir, new TypeTransformer(ir, compilation));
    }

    private static (
        Dictionary<string, string> Files,
        IReadOnlyList<Metano.Compiler.Diagnostics.MetanoDiagnostic> Diagnostics
    ) TranspileCore(
        CSharpCompilation compilation,
        bool useIrBodies = true,
        bool namespaceBarrels = false,
        bool stripInterfacePrefix = false,
        IEnumerable<SyntaxTree>? generatedTrees = null,
        UsingLowering usingLowering = UsingLowering.Native
    )
    {
        var ir = new CSharpSourceFrontend().ExtractFromCompilation(
            compilation,
            generatedTrees: generatedTrees,
            groupingPolicy: new TypeScriptTarget().GroupingPolicy
        );

        var transformer = new TypeTransformer(ir, compilation)
        {
            UseIrBodiesWhenCovered = useIrBodies,
            NamespaceBarrels = namespaceBarrels,
            StripInterfacePrefix = stripInterfacePrefix,
            UsingLowering = usingLowering,
        };

        var files = transformer.TransformAll();
        var printer = new Printer(moduleSpecifiers: transformer.ModuleSpecifiers);
        var result = new Dictionary<string, string>();

        foreach (var file in files)
        {
            var printed = printer.Print(file);

            if (!SpellsMarker(compilation))
                ThrowOnDeferredHelperNameLeak(file.FileName, printed);

            result[file.FileName] = printed;
        }

        // Mirror the production host merge — frontend-raised diagnostics
        // (extraction-time validations like MS0010) need to surface to
        // test callers alongside the transformer's own output.
        var diagnostics =
            ir.Diagnostics.Count == 0
                ? (IReadOnlyList<Metano.Compiler.Diagnostics.MetanoDiagnostic>)
                    transformer.Diagnostics
                : ir.Diagnostics.Concat(transformer.Diagnostics).ToList();

        return (result, diagnostics);
    }

    /// <summary>
    /// Compiles C# source code and transpiles all [Transpile]-annotated types.
    /// Returns a dictionary of filename → TypeScript content.
    /// </summary>
    public static Dictionary<string, string> Transpile(
        string csharpSource,
        OutputKind outputKind = OutputKind.DynamicallyLinkedLibrary
    )
    {
        var compilation = CompileAssembly(csharpSource, "TestAssembly", outputKind);
        return TranspileCore(compilation).Files;
    }

    /// <summary>
    /// Like <see cref="Transpile"/> for a compilation of several syntax trees, one per
    /// source, as a project with several files is (a partial type split across them).
    /// </summary>
    public static Dictionary<string, string> TranspileSources(params string[] csharpSources)
    {
        var compilation = CSharpCompilation.Create(
            "TestAssembly",
            csharpSources.Select(ParseSource),
            BaseReferences,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
        );

        ThrowOnErrors(compilation.GetDiagnostics(), "C# compilation (TestAssembly)");

        return TranspileCore(compilation).Files;
    }

    /// <summary>
    /// Like <see cref="Transpile"/> but uses <c>OutputKind.ConsoleApplication</c> so C# 9+
    /// top-level statements are permitted.
    /// </summary>
    public static Dictionary<string, string> TranspileConsoleApp(string csharpSource) =>
        Transpile(csharpSource, OutputKind.ConsoleApplication);

    /// <summary>
    /// The SolidJS + DOM binding assemblies, added as metadata references only
    /// for the JSX golden tests via <see cref="TranspileJsx"/>. Kept off the
    /// shared <see cref="BaseReferences"/> on purpose: the SolidJS binding
    /// carries <c>[assembly: TranspileAssembly] + [EmitPackage]</c> and
    /// <c>[Import]</c> members, so folding it into every compilation would leak
    /// cross-assembly external-import + transpilable-type discovery into
    /// unrelated frontend tests.
    /// </summary>
    private static readonly MetadataReference[] JsxBindingReferences =
    [
        MetadataReference.CreateFromFile(
            typeof(Metano.TypeScript.SolidJs.JsxComponent).Assembly.Location
        ),
        MetadataReference.CreateFromFile(typeof(Metano.TypeScript.DOM.Document).Assembly.Location),
    ];

    /// <summary>
    /// Compiles inline C# against the real SolidJS + DOM bindings and transpiles
    /// it. Used by the JSX golden tests so the emitted <c>.tsx</c> is
    /// authoritative against the shipped binding (e.g. the <c>[Name("class")]</c>
    /// override on <c>Html.Element.ClassName</c>) rather than an inline stand-in.
    /// </summary>
    public static Dictionary<string, string> TranspileJsx(string csharpSource)
    {
        var compilation = CompileAssembly(
            csharpSource,
            "TestAssembly",
            OutputKind.DynamicallyLinkedLibrary,
            extraReferences: JsxBindingReferences
        );

        return TranspileCore(compilation).Files;
    }

    /// <summary>
    /// Like <see cref="TranspileJsx"/> but also returns the merged diagnostics
    /// (frontend + transformer), so JSX validation tests can assert MS0026 when
    /// a non-renderable type lands in a JSX-renderable position.
    /// </summary>
    public static (
        Dictionary<string, string> Files,
        IReadOnlyList<Metano.Compiler.Diagnostics.MetanoDiagnostic> Diagnostics
    ) TranspileJsxWithDiagnostics(string csharpSource)
    {
        var compilation = CompileAssembly(
            csharpSource,
            "TestAssembly",
            OutputKind.DynamicallyLinkedLibrary,
            extraReferences: JsxBindingReferences
        );

        return TranspileCore(compilation);
    }

    /// <summary>
    /// Variant of <see cref="Transpile"/> that enables the
    /// <c>--namespace-barrels</c> opt-in — exercises the root
    /// <c>src/index.ts</c> emission path with nested
    /// <c>export namespace</c> blocks.
    /// </summary>
    public static Dictionary<string, string> TranspileWithNamespaceBarrels(string csharpSource)
    {
        var compilation = CompileAssembly(
            csharpSource,
            "TestAssembly",
            OutputKind.DynamicallyLinkedLibrary
        );

        return TranspileCore(compilation, namespaceBarrels: true).Files;
    }

    /// <summary>
    /// Variant of <see cref="Transpile"/> that enables the opt-in
    /// <c>--strip-interface-prefix</c> flag. Returns both the emitted
    /// files and the merged diagnostics so collision tests can
    /// assert <c>MS0017</c> when the strip cannot apply.
    /// </summary>
    public static (
        Dictionary<string, string> Files,
        IReadOnlyList<Metano.Compiler.Diagnostics.MetanoDiagnostic> Diagnostics
    ) TranspileWithStripInterfacePrefix(string csharpSource)
    {
        var compilation = CompileAssembly(
            csharpSource,
            "TestAssembly",
            OutputKind.DynamicallyLinkedLibrary
        );

        return TranspileCore(compilation, stripInterfacePrefix: true);
    }

    /// <summary>
    /// Like <see cref="Transpile"/>, with C# <c>using</c> lowered to the 3.3.0
    /// <c>try</c>/<c>finally</c> (<c>--using-lowering tryFinally</c>, FR-111).
    /// </summary>
    public static (
        Dictionary<string, string> Files,
        IReadOnlyList<Metano.Compiler.Diagnostics.MetanoDiagnostic> Diagnostics
    ) TranspileWithTryFinallyUsings(string csharpSource)
    {
        var compilation = CompileAssembly(
            csharpSource,
            "TestAssembly",
            OutputKind.DynamicallyLinkedLibrary
        );

        return TranspileCore(compilation, usingLowering: UsingLowering.TryFinally);
    }

    /// <summary>
    /// Like <see cref="Transpile"/> but enables the Phase 5.10b IR-driven body pipeline.
    /// Used by integration tests that pin the IR path's output; production samples keep
    /// the default legacy path until IR coverage is complete.
    /// </summary>
    public static Dictionary<string, string> TranspileWithIrBodies(string csharpSource)
    {
        var compilation = CompileAssembly(
            csharpSource,
            "TestAssembly",
            OutputKind.DynamicallyLinkedLibrary
        );

        return TranspileCore(compilation, useIrBodies: true).Files;
    }

    /// <summary>
    /// Compiles C# source code, transpiles it, and returns both the generated files and
    /// any diagnostics emitted by the transformer.
    /// </summary>
    public static (
        Dictionary<string, string> Files,
        IReadOnlyList<Metano.Compiler.Diagnostics.MetanoDiagnostic> Diagnostics
    ) TranspileWithDiagnostics(string csharpSource)
    {
        var compilation = CompileAssembly(
            csharpSource,
            "TestAssembly",
            OutputKind.DynamicallyLinkedLibrary
        );

        return TranspileCore(compilation);
    }

    /// <summary>
    /// Transpiles the C# files of <paramref name="directory"/> (not its
    /// subdirectories) as one assembly named after it, as they are: no
    /// <c>using</c> is prepended, so a sample project compiles here as it does
    /// under MSBuild with implicit usings disabled.
    /// </summary>
    internal static (
        Dictionary<string, string> Files,
        IReadOnlyList<Metano.Compiler.Diagnostics.MetanoDiagnostic> Diagnostics
    ) TranspileSourceDirectory(string directory, bool checkOverflow = false)
    {
        var trees = Directory
            .GetFiles(directory, "*.cs")
            .Order(StringComparer.Ordinal)
            .Select(path =>
                CSharpSyntaxTree.ParseText(
                    File.ReadAllText(path),
                    new CSharpParseOptions(LanguageVersion.Preview),
                    path
                )
            );

        var compilation = CSharpCompilation.Create(
            Path.GetFileName(directory),
            trees,
            BaseReferences,
            new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                checkOverflow: checkOverflow
            )
        );

        ThrowOnErrors(compilation.GetDiagnostics(), $"C# compilation ({directory})");

        return TranspileCore(compilation);
    }

    /// <summary>
    /// Transpiles every C# file of <paramref name="directory"/> and its
    /// subdirectories as one assembly named after it, the way MSBuild builds a
    /// sample project: with the SDK's implicit usings, the System.Text.Json
    /// source generator run over the compilation, and namespace barrels. The
    /// sample drift tests use it.
    /// </summary>
    internal static (
        Dictionary<string, string> Files,
        IReadOnlyList<Metano.Compiler.Diagnostics.MetanoDiagnostic> Diagnostics
    ) TranspileProjectDirectory(string directory, bool namespaceBarrels = true)
    {
        var trees = Directory
            .GetFiles(directory, "*.cs", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(path =>
                CSharpSyntaxTree.ParseText(
                    File.ReadAllText(path),
                    new CSharpParseOptions(LanguageVersion.Preview),
                    path
                )
            )
            .Prepend(ImplicitUsingsTree());

        var compilation = CSharpCompilation.Create(
            Path.GetFileName(directory),
            trees,
            BaseReferences,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
        );

        // The JSON context's abstract members only exist once the generator
        // ran, so the error check happens on the updated compilation.
        var (updated, generatedTrees) = RunJsonSourceGenerator(compilation);

        ThrowOnErrors(updated.GetDiagnostics(), $"C# compilation ({directory})");

        return TranspileCore(
            updated,
            namespaceBarrels: namespaceBarrels,
            generatedTrees: generatedTrees
        );
    }

    /// <summary>
    /// The SDK's implicit usings for a net10.0 library (<c>ImplicitUsings</c>
    /// enabled), which MSBuild injects and a directory transpile has to
    /// reproduce for samples whose sources rely on them.
    /// </summary>
    private static SyntaxTree ImplicitUsingsTree() =>
        CSharpSyntaxTree.ParseText(
            """
            global using System;
            global using System.Collections.Generic;
            global using System.IO;
            global using System.Linq;
            global using System.Net.Http;
            global using System.Threading;
            global using System.Threading.Tasks;
            """,
            new CSharpParseOptions(LanguageVersion.Preview)
        );

    /// <summary>
    /// Like <see cref="TranspileWithDiagnostics(string, string?)"/>
    /// for a project compiled with <c>CheckForOverflowUnderflow</c>
    /// (Roslyn's <c>CheckOverflow</c> option), so every operation outside an
    /// <c>unchecked</c> context is checked (spec 012 DECIDED-4).
    /// </summary>
    internal static (
        Dictionary<string, string> Files,
        IReadOnlyList<Metano.Compiler.Diagnostics.MetanoDiagnostic> Diagnostics
    ) TranspileWithOverflowChecks(string csharpSource)
    {
        var compilation = CompileAssembly(
            csharpSource,
            "TestAssembly",
            OutputKind.DynamicallyLinkedLibrary
        );

        var checkedCompilation = compilation.WithOptions(
            compilation.Options.WithOverflowChecks(true)
        );

        return TranspileCore(checkedCompilation);
    }

    /// <summary>
    /// Like <see cref="TranspileWithDiagnostics(string, string?)"/> but first runs the real
    /// System.Text.Json source generator over the compilation, mirroring what
    /// <c>MSBuildWorkspace</c> hands the frontend in production (the generated
    /// <c>*.g.cs</c> trees are part of the compilation). The generator's
    /// location is recorded as assembly metadata by the test project.
    /// </summary>
    public static (
        Dictionary<string, string> Files,
        IReadOnlyList<Metano.Compiler.Diagnostics.MetanoDiagnostic> Diagnostics
    ) TranspileWithJsonSourceGenerator(string csharpSource)
    {
        // The context's abstract members only exist once the generator ran,
        // so the error check happens on the updated compilation.
        var compilation = CreateCompilation(
            csharpSource,
            "TestAssembly",
            OutputKind.DynamicallyLinkedLibrary
        );

        var (updated, generatedTrees) = RunJsonSourceGenerator(compilation);

        return TranspileCore(updated, generatedTrees: generatedTrees);
    }

    private static (
        CSharpCompilation Compilation,
        IReadOnlyList<SyntaxTree> GeneratedTrees
    ) RunJsonSourceGenerator(CSharpCompilation compilation)
    {
        var driver = CSharpGeneratorDriver.Create(
            LoadJsonSourceGenerators(),
            parseOptions: (CSharpParseOptions)compilation.SyntaxTrees[0].Options
        );

        var runResult = driver
            .RunGeneratorsAndUpdateCompilation(
                compilation,
                out var updated,
                out var generatorDiagnostics
            )
            .GetRunResult();

        ThrowOnErrors(
            updated.GetDiagnostics().Concat(generatorDiagnostics),
            "C# compilation with generated sources"
        );

        if (runResult.GeneratedTrees.IsEmpty)
            throw new InvalidOperationException("The JSON source generator produced no sources.");

        return ((CSharpCompilation)updated, runResult.GeneratedTrees);
    }

    private static IEnumerable<ISourceGenerator> LoadJsonSourceGenerators()
    {
        var reference = new AnalyzerFileReference(
            JsonSourceGeneratorPath(),
            new GeneratorAssemblyLoader()
        );

        return reference.GetGenerators(LanguageNames.CSharp);
    }

    /// <summary>
    /// The analyzer path the test project records as assembly metadata. An SDK that
    /// hands the project no System.Text.Json generator leaves the value blank, which
    /// is rejected here rather than failing later with an unreadable path.
    /// </summary>
    private static string JsonSourceGeneratorPath() =>
        typeof(TranspileHelper)
            .Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a =>
                a.Key == "JsonSourceGeneratorPath" && !string.IsNullOrEmpty(a.Value)
            )
            ?.Value
        ?? throw new InvalidOperationException(
            "The test assembly does not record the System.Text.Json source generator path."
        );

    private sealed class GeneratorAssemblyLoader : IAnalyzerAssemblyLoader
    {
        public void AddDependencyLocation(string fullPath) { }

        public ReflectionAssembly LoadFromPath(string fullPath) =>
            ReflectionAssembly.LoadFrom(fullPath);
    }

    /// <summary>
    /// Compiles two C# sources as separate assemblies (a "library" and a "consumer"),
    /// where the consumer references the library, then transpiles the consumer. Used to
    /// validate cross-assembly type discovery and import resolution.
    /// </summary>
    public static Dictionary<string, string> TranspileWithLibrary(
        string librarySource,
        string consumerSource
    ) => TranspileWithLibraryCore(librarySource, consumerSource).Files;

    /// <summary>
    /// Cross-package variant of <see cref="TranspileJsx"/>: compiles a JSX-aware
    /// library (carrying its own <c>[EmitPackage]</c>) and a consumer that references
    /// it, both against the SolidJS + DOM bindings, then transpiles the consumer.
    /// Pins that a JSX component tag from a referenced package resolves through the
    /// cross-package import channel rather than a dangling intra-project import.
    /// </summary>
    public static Dictionary<string, string> TranspileJsxWithLibrary(
        string librarySource,
        string consumerSource
    )
    {
        var libCompilation = CompileAssembly(
            librarySource,
            "TestLibrary",
            OutputKind.DynamicallyLinkedLibrary,
            extraReferences: JsxBindingReferences
        );

        var consumerCompilation = CompileAssembly(
            consumerSource,
            "TestConsumer",
            OutputKind.DynamicallyLinkedLibrary,
            extraReferences: JsxBindingReferences.Append(libCompilation.ToMetadataReference())
        );

        return TranspileCore(consumerCompilation).Files;
    }

    /// <summary>
    /// Same as <see cref="TranspileWithLibrary"/> but also returns the diagnostics
    /// emitted by the consumer's transformation. Used for tests that assert MS00xx
    /// codes around cross-package resolution.
    /// </summary>
    public static (
        Dictionary<string, string> Files,
        IReadOnlyList<Metano.Compiler.Diagnostics.MetanoDiagnostic> Diagnostics
    ) TranspileWithLibraryAndDiagnostics(string librarySource, string consumerSource) =>
        TranspileWithLibraryCore(librarySource, consumerSource);

    /// <summary>
    /// <see cref="TranspileWithLibraryAndDiagnostics(string, string)"/> for a consumer
    /// of several files, each compiled under its own path and as written: no
    /// <c>using</c> is prepended.
    /// </summary>
    public static (
        Dictionary<string, string> Files,
        IReadOnlyList<Metano.Compiler.Diagnostics.MetanoDiagnostic> Diagnostics
    ) TranspileWithLibraryAndDiagnostics(
        string librarySource,
        params (string Path, string Source)[] consumerFiles
    )
    {
        var trees = consumerFiles.Select(file =>
            CSharpSyntaxTree.ParseText(
                file.Source,
                new CSharpParseOptions(LanguageVersion.Preview),
                file.Path
            )
        );

        var compilation = CSharpCompilation.Create(
            "TestConsumer",
            trees,
            BaseReferences.Append(CompileLibrary(librarySource).ToMetadataReference()),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
        );

        ThrowOnErrors(compilation.GetDiagnostics(), "C# compilation (TestConsumer)");

        return TranspileCore(compilation);
    }

    /// <summary>
    /// Cross-package variant that references the library as a compiled PE image, the way
    /// the build does (no source symbols or syntax): the full implementation assembly, or a
    /// reference assembly that strips private members (<paramref name="referenceAssembly"/>).
    /// The library assembly is named <paramref name="libraryAssemblyName"/>.
    /// </summary>
    public static Dictionary<string, string> TranspileWithLibraryImage(
        string librarySource,
        string consumerSource,
        bool referenceAssembly = false,
        string libraryAssemblyName = "TestLibrary"
    ) =>
        TranspileWithLibraryImageAndDiagnostics(
            librarySource,
            consumerSource,
            referenceAssembly,
            libraryAssemblyName
        ).Files;

    /// <summary>
    /// Same as <see cref="TranspileWithLibraryImage"/> but also returns the diagnostics of
    /// the consumer's transformation.
    /// </summary>
    public static (
        Dictionary<string, string> Files,
        IReadOnlyList<Metano.Compiler.Diagnostics.MetanoDiagnostic> Diagnostics
    ) TranspileWithLibraryImageAndDiagnostics(
        string librarySource,
        string consumerSource,
        bool referenceAssembly = false,
        string libraryAssemblyName = "TestLibrary"
    )
    {
        var libCompilation = CompileLibrary(librarySource, libraryAssemblyName);
        using var stream = new MemoryStream();

        var emitted = libCompilation.Emit(
            stream,
            options: new Microsoft.CodeAnalysis.Emit.EmitOptions(
                metadataOnly: referenceAssembly,
                includePrivateMembers: !referenceAssembly
            )
        );

        if (!emitted.Success)
            throw new InvalidOperationException(
                "Library emit failed:\n" + string.Join("\n", emitted.Diagnostics)
            );

        var consumerCompilation = CompileAssembly(
            consumerSource,
            "TestConsumer",
            OutputKind.DynamicallyLinkedLibrary,
            extraReferences: [MetadataReference.CreateFromImage(stream.ToArray())]
        );

        return TranspileCore(consumerCompilation);
    }

    /// <summary>
    /// Compiles a library source into an in-memory <see cref="CSharpCompilation"/>.
    /// Useful for tests that want to inspect the cross-package transformer state
    /// directly (e.g., <c>CrossPackageDependencies</c>) instead of just asserting on
    /// the generated TS files.
    /// </summary>
    public static CSharpCompilation CompileLibrary(string librarySource) =>
        CompileLibrary(librarySource, "TestLibrary");

    /// <summary>
    /// Compiles a library source into an in-memory <see cref="CSharpCompilation"/>
    /// using the provided assembly name. Useful for tests that need multiple distinct
    /// referenced libraries in the same consumer compilation.
    /// </summary>
    public static CSharpCompilation CompileLibrary(string librarySource, string assemblyName) =>
        CompileAssembly(librarySource, assemblyName, OutputKind.DynamicallyLinkedLibrary);

    /// <summary>
    /// Compiles and transpiles a library compilation that references existing libraries,
    /// returning both its <see cref="CSharpCompilation"/> and generated TypeScript files.
    /// </summary>
    public static (
        CSharpCompilation Compilation,
        Dictionary<string, string> Files
    ) CompileAndTranspileLibrary(
        string librarySource,
        string assemblyName,
        params CSharpCompilation[] extraReferences
    )
    {
        var compilation = CompileAssembly(
            librarySource,
            assemblyName,
            OutputKind.DynamicallyLinkedLibrary,
            extraReferences: extraReferences.Select(c => c.ToMetadataReference())
        );

        return (compilation, TranspileCore(compilation).Files);
    }

    public static Dictionary<string, string> TranspileConsumer(
        string consumerSource,
        params CSharpCompilation[] libraryCompilations
    ) => TranspileCore(CompileConsumer(consumerSource, libraryCompilations)).Files;

    /// <summary>
    /// <see cref="CompileLibrary(string)"/> for a library whose consumer sees it
    /// retargeted, never as its own source symbols: the form Roslyn hands out at random
    /// when compilations bind at once (#947), and for projects of different target
    /// frameworks.
    /// </summary>
    public static CSharpCompilation CompileLibraryToBeRetargeted(string librarySource) =>
        CompileAssembly(
            librarySource,
            "TestLibrary",
            OutputKind.DynamicallyLinkedLibrary,
            baseReferences: RetargetingBaseReferences.Value
        );

    /// <summary>Registers a consumer before tests query its retargeted library symbols.</summary>
    public static void RegisterRetargetingConsumer(CSharpCompilation consumer) =>
        ProjectReferenceSources.Register(consumer);

    /// <summary>
    /// <see cref="TranspileWithLibraryAndDiagnostics(string, string)"/> over an
    /// already compiled library.
    /// </summary>
    public static (
        Dictionary<string, string> Files,
        IReadOnlyList<Metano.Compiler.Diagnostics.MetanoDiagnostic> Diagnostics
    ) TranspileConsumerAndDiagnostics(string consumerSource, CSharpCompilation library) =>
        TranspileCore(CompileConsumer(consumerSource, library));

    /// <summary>
    /// Compiles a consumer source that references a previously built library
    /// compilation. The consumer's references include the base set plus the library
    /// as a metadata reference (in-memory).
    /// </summary>
    public static CSharpCompilation CompileConsumer(
        string consumerSource,
        CSharpCompilation libraryCompilation
    ) => CompileConsumer(consumerSource, [libraryCompilation]);

    /// <summary>
    /// Compiles a consumer source that references multiple previously built library
    /// compilations. Useful for tests that need to validate behavior across more than
    /// one referenced assembly.
    /// </summary>
    public static CSharpCompilation CompileConsumer(
        string consumerSource,
        params CSharpCompilation[] libraryCompilations
    ) =>
        CompileAssembly(
            consumerSource,
            "TestConsumer",
            OutputKind.DynamicallyLinkedLibrary,
            extraReferences: libraryCompilations.Select(c => c.ToMetadataReference())
        );

    private static (
        Dictionary<string, string> Files,
        IReadOnlyList<Metano.Compiler.Diagnostics.MetanoDiagnostic> Diagnostics
    ) TranspileWithLibraryCore(string librarySource, string consumerSource)
    {
        var libCompilation = CompileLibrary(librarySource);
        var consumerCompilation = CompileConsumer(consumerSource, libCompilation);
        return TranspileCore(consumerCompilation);
    }

    /// <summary>
    /// Asserts that <paramref name="actual"/> is the expected file
    /// <paramref name="name"/>, or rewrites that file when
    /// <see cref="UpdateGoldensRequested"/>.
    /// </summary>
    public static async Task AssertGolden(string name, string actual)
    {
        if (UpdateGoldensRequested)
        {
            WriteExpected(name, actual);

            return;
        }

        await Assert.That(actual).IsEqualTo(ReadExpected(name));
    }

    /// <summary>
    /// Reads an expected output file (.ts, .tsx or .dart) from the Expected/
    /// directory.
    /// </summary>
    private static string ReadExpected(string filename)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Expected", filename);

        if (!File.Exists(path))
            throw new FileNotFoundException($"Expected file not found: {path}");

        return File.ReadAllText(path);
    }

    /// <summary>
    /// Writes an expected output file into the source tree's
    /// <c>tests/Metano.Tests/Expected/</c> — the local regeneration path of
    /// the golden tests that expose <see cref="UpdateGoldensRequested"/>. The
    /// copy in the output directory is build output.
    /// </summary>
    private static void WriteExpected(string filename, string content)
    {
        var path = Path.Combine(SourceGoldenDirectory(), filename);

        File.WriteAllText(path, content.EndsWith('\n') ? content : content + "\n");
    }

    /// <summary>
    /// The source tree's <c>tests/Metano.Tests/Expected/</c> directory, for a
    /// check that reads every golden as a whole (the golden bundle check of
    /// spec 011 FR-043) instead of comparing one.
    /// </summary>
    public static string SourceGoldenDirectory() =>
        Path.Combine(RepositoryRoot(), "tests", "Metano.Tests", "Expected");

    /// <summary>The repository root: the first directory above the test output that holds the goldens.</summary>
    public static string RepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);

        while (
            current is not null
            && !Directory.Exists(
                Path.Combine(current.FullName, "tests", "Metano.Tests", "Expected")
            )
        )
        {
            current = current.Parent;
        }

        return current?.FullName
            ?? throw new InvalidOperationException(
                "tests/Metano.Tests/Expected not found above the test output directory"
            );
    }

    public static (
        Dictionary<string, string> Files,
        IReadOnlyList<Metano.Compiler.Diagnostics.MetanoDiagnostic> Diagnostics
    ) TranspileDart(string csharpSource, string assemblyName = "DartTestAssembly")
    {
        var syntaxTree = CSharpSyntaxTree.ParseText(
            csharpSource,
            new CSharpParseOptions(LanguageVersion.Preview)
        );

        var compilation = CSharpCompilation.Create(
            assemblyName,
            [syntaxTree],
            BaseReferences,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
        );

        var errors = compilation
            .GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToList();

        if (errors.Count > 0)
            throw new InvalidOperationException(
                "C# compilation failed:\n" + string.Join("\n", errors.Select(e => e.ToString()))
            );

        var ir = new CSharpSourceFrontend().ExtractFromCompilation(
            compilation,
            TargetLanguage.Dart
        );

        var transformer = new Metano.Compiler.Dart.Transformation.DartTransformer(ir, compilation);
        var files = transformer.TransformAll();
        var printer = new Metano.Compiler.Dart.Printer();
        var result = new Dictionary<string, string>();

        foreach (var file in files)
            result[file.FileName] = printer.Print(file);

        return (result, transformer.Diagnostics);
    }
}
