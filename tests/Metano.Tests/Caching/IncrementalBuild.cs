using Metano.Compiler;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Metano.Tests.Caching;

/// <summary>One C# file of a consumer project.</summary>
internal sealed record SourceFile(string Name, string Source);

/// <summary>A consumer project and, when it has one, the project it references.</summary>
internal sealed record Sources(SourceFile[] Consumer, string? Producer = null)
{
    public string[] Symbols { get; init; } = [];

    public bool Checked { get; init; }
}

/// <summary>What a host run left behind for the calling file.</summary>
internal sealed record BuiltCaller(string CallerText, bool ServedFromCache);

/// <summary>
/// An output directory the host transpiles into run after run, so the second run sees
/// the caches of the first. The referenced project arrives the way MSBuildWorkspace
/// hands it over, as a compilation reference.
/// </summary>
internal sealed class IncrementalBuild : IDisposable
{
    private readonly string _root = Directory
        .CreateTempSubdirectory("metano-fast-path-cache-")
        .FullName;

    private string OutputDir => Path.Combine(_root, "src");

    public async Task<BuiltCaller> Run(Sources sources)
    {
        var target = new CacheAdoptionRecorder(new TypeScriptTarget());

        var result = await TranspilerHost.RunAsync(
            new TranspileOptions(Path.Combine(_root, "App.csproj"), OutputDir),
            target,
            new InMemorySourceFrontend(Compile(sources))
        );

        if (!result.Success)
            throw new InvalidOperationException(
                $"Transpilation failed: {result.ErrorCount} error(s)."
            );

        var caller = Directory
            .EnumerateFiles(OutputDir, "use.ts", SearchOption.AllDirectories)
            .Single();

        return new BuiltCaller(File.ReadAllText(caller), target.AdoptedCachedOutput);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private CSharpCompilation Compile(Sources sources)
    {
        var references = sources.Producer is null
            ? TranspileHelper.BaseReferences
            : TranspileHelper.BaseReferences.Append(
                TranspileHelper.CompileLibrary(sources.Producer, "Producer").ToMetadataReference()
            );

        var compilation = CSharpCompilation.Create(
            "App",
            sources.Consumer.Select(file =>
                CSharpSyntaxTree.ParseText(
                    file.Source,
                    new CSharpParseOptions(
                        LanguageVersion.Preview,
                        preprocessorSymbols: sources.Symbols
                    ),
                    path: Path.Combine(_root, file.Name)
                )
            ),
            references,
            new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                checkOverflow: sources.Checked
            )
        );

        var errors = compilation
            .GetDiagnostics()
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ToList();

        return errors.Count == 0
            ? compilation
            : throw new InvalidOperationException(string.Join("\n", errors));
    }
}
