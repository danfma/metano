using Metano.Compiler.Caching;
using Metano.Packaging;

namespace Metano.Tests;

/// <summary>
/// #789: which ignore files of the output directory receive the <c>.metano-*</c> rule.
/// </summary>
public class OutputIgnoreFileTests
{
    private const string RuleLine = ".metano-*\n";

    private readonly string _output = Directory.CreateTempSubdirectory("metano-ignore-").FullName;

    private string GitIgnore => Path.Combine(_output, ".gitignore");

    private string NpmIgnore => Path.Combine(_output, ".npmignore");

    [After(Test)]
    public void DeleteTempDir()
    {
        if (Directory.Exists(_output))
            Directory.Delete(_output, recursive: true);
    }

    [Test]
    public async Task WithoutIgnoreFiles_CreatesAGitIgnore()
    {
        WriteBuildState();

        BuildStateExclusion.AddToOutputIgnoreFiles(_output);

        await Assert.That(File.ReadAllText(GitIgnore)).IsEqualTo(RuleLine);
        await Assert.That(File.Exists(NpmIgnore)).IsFalse();
    }

    [Test]
    public async Task ExistingGitIgnore_KeepsItsRulesAndGainsOneLine()
    {
        WriteBuildState();
        File.WriteAllText(GitIgnore, "*.log");

        BuildStateExclusion.AddToOutputIgnoreFiles(_output);

        await Assert.That(File.ReadAllText(GitIgnore)).IsEqualTo("*.log\n" + RuleLine);
    }

    /// <summary>npm reads the <c>.npmignore</c> instead; git reads only the <c>.gitignore</c>.</summary>
    [Test]
    public async Task ExistingNpmIgnore_ReceivesTheRuleBesideTheGitIgnore()
    {
        WriteBuildState();
        File.WriteAllText(NpmIgnore, "*.map\n");
        File.WriteAllText(GitIgnore, "*.log\n");

        BuildStateExclusion.AddToOutputIgnoreFiles(_output);

        await Assert.That(File.ReadAllText(NpmIgnore)).IsEqualTo("*.map\n" + RuleLine);
        await Assert.That(File.ReadAllText(GitIgnore)).IsEqualTo("*.log\n" + RuleLine);
    }

    [Test]
    public async Task CrlfFile_GainsACrlfRule()
    {
        WriteBuildState();
        File.WriteAllText(GitIgnore, "*.log\r\n");

        BuildStateExclusion.AddToOutputIgnoreFiles(_output);

        await Assert.That(File.ReadAllText(GitIgnore)).IsEqualTo("*.log\r\n.metano-*\r\n");
    }

    [Test]
    public async Task RuleAlreadyPresentWithCrlf_LeavesFileUnchanged()
    {
        WriteBuildState();
        File.WriteAllText(GitIgnore, "*.log\r\n.metano-*\r\n");

        BuildStateExclusion.AddToOutputIgnoreFiles(_output);

        await Assert.That(File.ReadAllText(GitIgnore)).IsEqualTo("*.log\r\n.metano-*\r\n");
    }

    [Test]
    public async Task DirectoryWithoutBuildState_WritesNothing()
    {
        BuildStateExclusion.AddToOutputIgnoreFiles(_output);

        await Assert.That(Directory.EnumerateFileSystemEntries(_output)).IsEmpty();
    }

    [Test]
    public async Task MissingDirectory_IsNotCreated()
    {
        var missing = Path.Combine(_output, "missing");

        BuildStateExclusion.AddToOutputIgnoreFiles(missing);

        await Assert.That(Directory.Exists(missing)).IsFalse();
    }

    private void WriteBuildState() =>
        File.WriteAllText(Path.Combine(_output, TranspilationCache.FileName), "{}");
}
