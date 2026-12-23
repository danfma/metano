using Metano.Compiler.Diagnostics;
using Metano.Compiler.TypeScript;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Metano.Tests.Support;

/// <summary>
/// Transpiles a consumer against referenced projects, as project references or as
/// metadata-only images, and runs what it emits.
/// </summary>
public static class ReferencedProjects
{
    /// <summary>
    /// Transpiles <paramref name="consumer"/> against <paramref name="libraries"/> and
    /// prints what <c>Use.run()</c> returns when the output runs. A library without a
    /// package name is not installed: the output must not import from it. With
    /// <paramref name="aliases"/>, each library is referenced under the
    /// <c>extern alias</c> at its index.
    /// </summary>
    public static async Task<string> RunUse(
        string consumer,
        bool images,
        (string Package, string Source)[] libraries,
        string[]? aliases = null
    )
    {
        var (files, diagnostics) = TranspileAgainst(consumer, images, libraries, aliases: aliases);

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        var packages = libraries
            .Where(library => library.Package.Length > 0)
            .Select(library =>
                (
                    library.Package,
                    (IReadOnlyDictionary<string, string>)TranspileHelper.Transpile(library.Source)
                )
            )
            .ToArray();

        const string driver = """
            import { Use } from './app/use.ts';

            console.log(Use.run());
            """;

        return await BunTestRunner.Run(files, driver, packages);
    }

    public static (
        Dictionary<string, string> Files,
        IReadOnlyList<MetanoDiagnostic> Diagnostics
    ) TranspileAgainst(
        string consumer,
        bool images,
        (string Package, string Source)[] libraries,
        string? libraryAssemblyName = null,
        string[]? aliases = null
    )
    {
        var references = libraries.Select(
            (library, index) =>
            {
                var reference = ReferenceTo(
                    library.Source,
                    libraryAssemblyName ?? "Library" + index,
                    images
                );

                return aliases is null ? reference : reference.WithAliases([aliases[index]]);
            }
        );

        var compilation = CSharpCompilation.Create(
            "TestConsumer",
            [CSharpSyntaxTree.ParseText(consumer, new CSharpParseOptions(LanguageVersion.Preview))],
            TranspileHelper.BaseReferences.Concat(references),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
        );

        var errors = compilation
            .GetDiagnostics()
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ToList();

        if (errors.Count > 0)
            throw new InvalidOperationException(string.Join("\n", errors));

        var (ir, transformer) = TranspileHelper.NewTransformerWithIr(compilation);
        var printer = new Printer(moduleSpecifiers: transformer.ModuleSpecifiers);

        var files = transformer
            .TransformAll()
            .ToDictionary(file => file.FileName, file => printer.Print(file));

        return (files, ir.Diagnostics.Concat(transformer.Diagnostics).ToList());
    }

    private static MetadataReference ReferenceTo(string source, string assemblyName, bool image)
    {
        var library = TranspileHelper.CompileLibrary(source, assemblyName);

        if (!image)
            return library.ToMetadataReference();

        using var stream = new MemoryStream();
        var emitted = library.Emit(stream);

        if (!emitted.Success)
            throw new InvalidOperationException(string.Join("\n", emitted.Diagnostics));

        return MetadataReference.CreateFromImage(stream.ToArray());
    }
}
