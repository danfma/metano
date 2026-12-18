using System.Text.Json;
using Metano.Packaging.Dependencies;

namespace Metano.Compiler.TypeScript.Caching;

/// <summary>
/// Per-target persistence for the per-group skip cache (ADR-0023).
/// Lives next to <see cref="Metano.Compiler.Caching.TranspilationCache"/>'s
/// <c>.metano-cache.json</c> at
/// <c>&lt;outputDir&gt;/.metano-cache-groups-typescript.json</c>;
/// shape is keyed by the group key the
/// <see cref="Transformation.TypeTransformer"/> uses for grouping
/// (<c>namespace + fileName</c>).
///
/// <para>
/// A group entry is valid for re-use only when ALL of the following
/// hold: (a) the cached <c>ConfigurationFingerprint</c> matches the
/// active run's, (b) the cached closure hash matches the closure
/// currently computed from the dep graph, and (c) the disk content's
/// SHA-256 matches the cached
/// <see cref="CachedFileMetadata.ContentHash"/>. The host-level
/// cache verifies disk content on its short-circuit path, but on a
/// normal transform run it does not — so this layer re-hashes the
/// disk content itself before trusting the cached metadata.
/// </para>
/// </summary>
public sealed record GroupCacheFile(
    int FormatVersion,
    string ConfigurationFingerprint,
    IReadOnlyDictionary<string, GroupCacheEntry> Groups
)
{
    // v3 introduced CachedExportKind (#220): the v2 shape persisted a
    // bool `typeOnly` per export which silently misclassified type-only
    // shapes on rehydration when deserialised by v3 code (the missing
    // `kind` field would default to 0 = Class). Bumping the version
    // invalidates every stale v2 file so the next run rebuilds the
    // group cache from scratch. v4 added the per-group cross-package
    // Dependencies (#299) so a reused group still reports them. v6 added
    // the per-group CheckedCasts (#669, #685) so a reused group on an import
    // cycle is not transformed again only to read them. v7 dropped the
    // `Enum` export kind: a numeric enum is a const object since spec 011
    // FR-044, and a v6 file naming it would not deserialize. v8 records
    // whether an import names a generated file (`fromLocalFile`, #573):
    // a v7 import read without it would lose its local-graph edge. v9 records
    // whether a file holds only reached internal types (`isPackageInternal`, #770):
    // a v8 file read without it would be re-exported from its barrel. v10
    // stores each dependency's declared and built-in versions (#867).
    public const int CurrentFormatVersion = 10;
    public const string FileName = BuildStateFiles.Prefix + "cache-groups-typescript.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        // Persist CachedExportKind as its name so the on-disk schema
        // stays debuggable AND survives reordering of the enum.
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    public static GroupCacheFile? TryRead(string outputDir)
    {
        var path = Path.Combine(outputDir, FileName);
        if (!File.Exists(path))
            return null;
        try
        {
            var json = File.ReadAllText(path);
            var cache = JsonSerializer.Deserialize<GroupCacheFile>(json, JsonOptions);
            if (cache is null)
                return null;
            if (cache.FormatVersion != CurrentFormatVersion)
                return null;
            if (cache.Groups is null || cache.ConfigurationFingerprint is null)
                return null;
            if (!HasCompleteEntries(cache))
                return null;
            return cache;
        }
        catch
        {
            return null;
        }
    }

    private static bool HasCompleteEntries(GroupCacheFile cache) =>
        cache.Groups.Values.All(entry =>
            entry is { Files: not null, Dependencies: not null, CheckedCasts: not null }
            && entry.Dependencies.Values.All(requirement => requirement is not null)
        );

    public void Write(string outputDir)
    {
        Directory.CreateDirectory(outputDir);
        var path = Path.Combine(outputDir, FileName);
        File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions));
    }
}

/// <param name="ClosureHash">The group's type-signature closure hash.</param>
/// <param name="Files">Metadata of the file the group emitted.</param>
/// <param name="Dependencies">The cross-package npm dependencies (package name → versions
/// required) of the group's emitted code, restored into the run's
/// <c>package.json#dependencies</c> when the group is reused (#299).</param>
public sealed record GroupCacheEntry(
    string ClosureHash,
    IReadOnlyList<CachedFileMetadata> Files,
    IReadOnlyDictionary<string, PackageRequirement> Dependencies
)
{
    /// <summary>
    /// The local classes the group's reference casts check with <c>castTo</c>,
    /// by emitted name and in ordinal order, which the import-graph pass of the
    /// casts reads when the group is reused (#669). Always written; an entry
    /// read without it is incomplete and discards the cache file.
    /// </summary>
    public IReadOnlyList<string>? CheckedCasts { get; init; }
}
