using System.Text.Json.Nodes;
using Metano.Compiler;

namespace Metano.Packaging;

/// <summary>
/// Keeps Metano's build state out of a published package (#789): the <c>.metano-*</c>
/// files written next to the output (incremental caches, stamp, replayed warnings) hold
/// absolute developer paths.
/// <para>
/// Two mechanisms, because neither npm nor Bun applies one in every layout. An ignore file
/// in the output directory covers a package without <c>package.json#files</c>. As observed
/// in Bun 1.4.5, that file is skipped when a <c>files</c> glob directly matches the output
/// directory's entries (<c>src/domain/**</c>, or <c>*</c> at the root; not
/// <c>src/**/*</c> for an output in <c>src/domain</c>, reached only by recursion). At the
/// root, a <c>files</c> list overrides it in npm too. So the list carries its own negation.
/// A list is never created, nor a root <c>.npmignore</c> beside a <c>.gitignore</c>: the
/// first would change what the package publishes, the second would publish what git
/// ignores, secrets included.
/// </para>
/// </summary>
public static class BuildStateExclusion
{
    private const string FilesExclusion = "!**/" + BuildStateFiles.Pattern;

    /// <summary>
    /// Adds the ignore rule to <paramref name="outputDir"/> once it holds build state: to
    /// its <c>.gitignore</c>, created if missing, and to its <c>.npmignore</c> when it has
    /// one, since npm and Bun then skip the <c>.gitignore</c> beside it. A <c>.npmignore</c>
    /// is never created, so this never hides rules the consumer already wrote.
    /// </summary>
    internal static void AddToOutputIgnoreFiles(string outputDir)
    {
        if (!HoldsBuildState(outputDir))
            return;

        AddIgnoreRule(Path.Combine(outputDir, ".gitignore"));

        var npmIgnore = Path.Combine(outputDir, ".npmignore");

        if (File.Exists(npmIgnore))
            AddIgnoreRule(npmIgnore);
    }

    /// <summary>
    /// Appends the negation to a non-empty <c>files</c> list. It goes last, moving there if
    /// needed: npm applies the entries in order, so a later inclusion would win back.
    /// </summary>
    internal static void ExcludeFromPublishedFiles(JsonObject manifest)
    {
        if (manifest["files"] is not JsonArray { Count: > 0 } files)
            return;

        foreach (var exclusion in files.Where(IsFilesExclusion).ToList())
            files.Remove(exclusion);

        files.Add((JsonNode?)JsonValue.Create(FilesExclusion));
    }

    private static bool HoldsBuildState(string outputDir) =>
        Directory.Exists(outputDir)
        && Directory.EnumerateFiles(outputDir, BuildStateFiles.Pattern).Any();

    /// <summary>Appends the rule once, in the line ending the file already uses.</summary>
    private static void AddIgnoreRule(string ignoreFile)
    {
        var content = File.Exists(ignoreFile) ? File.ReadAllText(ignoreFile) : string.Empty;

        if (HasIgnoreRule(content))
            return;

        var lineBreak = content.Contains("\r\n") ? "\r\n" : "\n";
        var separator = content.Length == 0 || content.EndsWith('\n') ? string.Empty : lineBreak;

        File.AppendAllText(ignoreFile, $"{separator}{BuildStateFiles.Pattern}{lineBreak}");
    }

    private static bool HasIgnoreRule(string content) =>
        content.Split('\n').Any(line => line.Trim() == BuildStateFiles.Pattern);

    private static bool IsFilesExclusion(JsonNode? entry) =>
        entry is JsonValue value
        && value.TryGetValue<string>(out var text)
        && text == FilesExclusion;
}
