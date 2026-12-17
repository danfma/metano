using System.Text.Json.Nodes;
using Metano.Compiler.TypeScript.AST;
using Metano.Packaging;

namespace Metano.Tests;

/// <summary>
/// #789: the writer keeps Metano's build state out of a hand-written
/// <c>package.json#files</c> list and never creates one, since a new list would change what
/// the package publishes.
/// </summary>
public class PublishedFilesExclusionTests
{
    private const string Exclusion = "!**/.metano-*";

    private readonly string _root = Directory.CreateTempSubdirectory("metano-files-").FullName;

    private string PackageJsonPath => Path.Combine(_root, "package.json");

    [After(Test)]
    public void DeleteTempDir()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Test]
    public async Task HandWrittenFiles_GetTheExclusionLast()
    {
        var files = FilesListAfterUpdate("""{ "name": "app", "files": ["dist", "src/**/*"] }""");

        await Assert.That(files).IsEquivalentTo(["dist", "src/**/*", Exclusion]);
        await Assert.That(files![^1]).IsEqualTo(Exclusion);
    }

    /// <summary>npm applies the entries in order, so a later inclusion would win back.</summary>
    [Test]
    public async Task ExclusionFollowedByAnInclusion_MovesToTheEnd()
    {
        var files = FilesListAfterUpdate(
            """{ "name": "app", "files": ["!**/.metano-*", "src"] }"""
        );

        await Assert.That(files).IsEquivalentTo(["src", Exclusion]);
        await Assert.That(files![^1]).IsEqualTo(Exclusion);
    }

    [Test]
    public async Task Regeneration_KeepsTheBytes()
    {
        File.WriteAllText(PackageJsonPath, """{ "name": "app", "files": ["dist"] }""");
        RunPackageJsonWriter();
        var first = File.ReadAllText(PackageJsonPath);

        RunPackageJsonWriter();

        await Assert.That(File.ReadAllText(PackageJsonPath)).IsEqualTo(first);
    }

    [Test]
    public async Task WithoutFiles_NoneIsCreated()
    {
        var files = FilesListAfterUpdate("""{ "name": "app" }""");

        await Assert.That(files).IsNull();
    }

    [Test]
    public async Task EmptyFiles_StaysAsWritten()
    {
        var files = FilesListAfterUpdate("""{ "name": "app", "files": [] }""");

        await Assert.That(files).IsEmpty();
    }

    private IReadOnlyList<string>? FilesListAfterUpdate(string manifest)
    {
        File.WriteAllText(PackageJsonPath, manifest);
        RunPackageJsonWriter();

        var written = JsonNode.Parse(File.ReadAllText(PackageJsonPath))!["files"];

        return written?.AsArray().Select(entry => entry!.GetValue<string>()).ToList();
    }

    private void RunPackageJsonWriter() =>
        PackageJsonWriter.UpdateOrCreate(
            _root,
            Path.Combine(_root, "src"),
            [new TsSourceFile("index.ts", [], "")]
        );
}
