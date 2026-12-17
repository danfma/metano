using System.Diagnostics;

namespace Metano.Tests.Build;

/// <summary>
/// #789: what <c>bun pm pack</c> publishes after a real CLI run. Metano's build state
/// (<c>.metano-*</c>, which holds absolute developer paths) stays out, everything else the
/// package shipped before still goes in, and the files the project git-ignores stay ignored.
/// The repository uses Bun only; npm's order-sensitive <c>files</c> negation, which
/// <see cref="PublishedFilesExclusionTests"/> pins, was measured by hand.
/// </summary>
public class PackedPackageContentsTests
{
    private const string GitIgnoredSecret = ".env";

    private readonly string _root = Directory.CreateTempSubdirectory("metano-pack-").FullName;

    [After(Test)]
    public void DeleteTempDir()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Test]
    public async Task Library_PublishesTheGeneratedSourcesAndNoBuildState()
    {
        WriteProject(manifest: """{ "name": "app", "version": "1.0.0" }""");

        await Transpile("src");

        var packed = await PackedFiles();

        await Assert.That(BuildStateOnDisk("src")).IsNotEmpty();

        await Assert
            .That(packed)
            .IsEquivalentTo([
                "dist/compiled.js",
                "package.json",
                "src/acme/note.ts",
                "src/acme/index.ts",
                "src/notes/seed.json",
            ]);
    }

    /// <summary>
    /// The glob matches the output directory's entries, so Bun skips its <c>.gitignore</c>
    /// (and publishes it): only the negation in <c>files</c> keeps the build state out.
    /// </summary>
    [Test]
    public async Task ExecutableWithNestedOutputAndGlobFiles_PublishesNoBuildState()
    {
        WriteProject(
            manifest: """{ "name": "app", "version": "1.0.0", "files": ["dist", "src/domain/**"] }"""
        );

        await Transpile("src/domain", executable: true);

        var packed = await PackedFiles();

        await Assert.That(BuildStateOnDisk("src/domain")).IsNotEmpty();

        await Assert
            .That(packed)
            .IsEquivalentTo([
                "dist/compiled.js",
                "package.json",
                "src/domain/.gitignore",
                "src/domain/acme/note.ts",
                "src/domain/acme/index.ts",
                "src/domain/program.ts",
                "src/domain/notes/seed.json",
            ]);
    }

    [Test]
    public async Task OutputAtThePackageRoot_PublishesNoBuildStateAndKeepsGitIgnoredFilesOut()
    {
        WriteProject(manifest: """{ "name": "app", "version": "1.0.0" }""");

        await TranspileAtThePackageRoot();

        var packed = await PackedFiles();

        await Assert.That(BuildStateOnDisk(".")).IsNotEmpty();
        await Assert.That(packed.Where(IsBuildState)).IsEmpty();
        await Assert.That(packed).Contains("acme/note.ts");
        await Assert.That(packed).DoesNotContain(GitIgnoredSecret);
    }

    /// <summary>
    /// A <c>files</c> list overrides the root ignore file, in npm as in Bun.
    /// </summary>
    [Test]
    public async Task OutputAtThePackageRootWithAStarFilesList_PublishesNoBuildState()
    {
        WriteProject(manifest: """{ "name": "app", "version": "1.0.0", "files": ["*"] }""");

        await TranspileAtThePackageRoot();

        var packed = await PackedFiles();

        await Assert.That(BuildStateOnDisk(".")).IsNotEmpty();
        await Assert.That(packed.Where(IsBuildState)).IsEmpty();
        await Assert.That(packed).Contains("acme/note.ts");
    }

    [Test]
    public async Task SkipPackageJson_LeavesTheManifestAndStillPublishesNoBuildState()
    {
        const string manifest = """{ "name": "app", "version": "1.0.0" }""";

        WriteProject(manifest);

        await Transpile("src", extraFlag: "--skip-package-json");

        await Assert
            .That(File.ReadAllText(Path.Combine(_root, "package.json")))
            .IsEqualTo(manifest);

        var packed = await PackedFiles();

        await Assert.That(packed.Where(IsBuildState)).IsEmpty();
    }

    /// <summary>A failed run still covers the caches an earlier compiler left behind.</summary>
    [Test]
    public async Task FailedRun_StillIgnoresTheBuildStateLeftBehind()
    {
        WriteProject(manifest: """{ "name": "app", "version": "1.0.0" }""");
        Directory.CreateDirectory(Path.Combine(_root, "src"));
        Write("src/.metano-cache.json", "{}");
        Write("Broken.cs", "public class Broken {");

        await Transpile("src", clean: false, expectedExitCode: 1);

        var ignoreRules = File.ReadAllText(Path.Combine(_root, "src/.gitignore"));

        await Assert.That(ignoreRules).Contains(".metano-*");
    }

    [Test]
    public async Task IgnoreFileThatCannotBeWritten_FailsTheRunAndDropsTheStamp()
    {
        WriteProject(manifest: """{ "name": "app", "version": "1.0.0" }""");

        // A directory at the ignore file's path makes the append fail, even as root.
        Directory.CreateDirectory(Path.Combine(_root, "src/.gitignore"));

        var output = await Transpile("src", clean: false, expectedExitCode: 1);

        await Assert.That(output).Contains("could not ignore the build state");
        await Assert.That(File.Exists(Path.Combine(_root, "src/.metano-stamp"))).IsFalse();
    }

    private IEnumerable<string> BuildStateOnDisk(string outputDir) =>
        Directory.GetFiles(Path.Combine(_root, outputDir), ".metano-*");

    /// <summary>
    /// A package whose root is also the C# project directory, with a compiled file, a
    /// git-ignored secret and one asset, as a consumer would lay it out.
    /// </summary>
    private void WriteProject(string manifest)
    {
        Directory.CreateDirectory(Path.Combine(_root, "dist"));
        Write("dist/compiled.js", "export {};");
        Write("package.json", manifest);
        Write(GitIgnoredSecret, "TOKEN=1");

        // The asset source is ignored; its copy under the output, notes/, is not.
        Write(
            ".gitignore",
            $"{GitIgnoredSecret}\nbin/\nobj/\n*.cs\n*.csproj\nseed.json\n!**/notes/seed.json\n"
        );

        Write("seed.json", "{}");
        Write("Note.cs", "namespace Acme; public record Note(string Title);");
    }

    private void Write(string relativePath, string content) =>
        File.WriteAllText(Path.Combine(_root, relativePath), content);

    /// <summary><c>--clean</c> on the package root would delete the whole fixture.</summary>
    private Task<string> TranspileAtThePackageRoot() => Transpile(".", clean: false);

    private async Task<string> Transpile(
        string outputDir,
        bool executable = false,
        bool clean = true,
        string? extraFlag = null,
        int expectedExitCode = 0
    )
    {
        var project = Path.Combine(_root, "App.csproj");
        var metano = typeof(Annotations.TranspileAttribute).Assembly.Location;

        var outputType = executable ? "Exe" : "Library";

        Write(
            "App.csproj",
            $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
                <OutputType>{outputType}</OutputType>
              </PropertyGroup>
              <ItemGroup>
                <Reference Include="Metano"><HintPath>{metano}</HintPath></Reference>
              </ItemGroup>
            </Project>
            """
        );

        Write("Attributes.cs", "[assembly: Metano.Annotations.TranspileAssembly]");

        if (executable)
            Write("Program.cs", "System.Console.WriteLine();");

        await Run("dotnet", ["restore", project]);

        var arguments = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Metano.Compiler.TypeScript.dll"),
            "-p",
            project,
            "-o",
            Path.Combine(_root, outputDir),
            "--package-root",
            _root,
            "--asset",
            $"{Path.Combine(_root, "seed.json")}=notes/seed.json",
        };

        var flags = new[] { clean ? "--clean" : null, extraFlag };

        return await Run("dotnet", [.. arguments, .. flags.OfType<string>()], expectedExitCode);
    }

    private async Task<IReadOnlyList<string>> PackedFiles()
    {
        var output = await Run("bun", ["pm", "pack", "--dry-run"]);

        return output
            .Split('\n')
            .Where(line => line.StartsWith("packed ", StringComparison.Ordinal))
            .Select(PackedPath)
            .ToList();
    }

    private async Task<string> Run(string tool, string[] arguments, int expectedExitCode = 0)
    {
        var start = new ProcessStartInfo(tool, arguments)
        {
            WorkingDirectory = _root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        using var process = Process.Start(start)!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));

        var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var error = process.StandardError.ReadToEndAsync(timeout.Token);

        await process.WaitForExitAsync(timeout.Token);

        var combined = await output + await error;

        await Assert.That(process.ExitCode).IsEqualTo(expectedExitCode).Because(combined);

        return combined;
    }

    /// <summary>The path of a Bun pack line: <c>packed 1.2KB src/acme/note.ts</c>.</summary>
    private static string PackedPath(string packLine) => packLine.Split(' ', 3)[2].Trim();

    private static bool IsBuildState(string path) =>
        Path.GetFileName(path).StartsWith(".metano-", StringComparison.Ordinal);
}
