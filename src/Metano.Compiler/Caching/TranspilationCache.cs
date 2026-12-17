using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace Metano.Compiler.Caching;

/// <summary>
/// Host-level on-disk cache the transpiler writes after every
/// successful run and inspects at the start of the next run to decide
/// whether the entire pipeline can short-circuit (ADR-0021). The
/// per-group cache (<see cref="GroupCacheFile"/>) layers on top of
/// this one to skip individual file groups when their type-signature
/// closure is unchanged but the broader fingerprint differs.
///
/// <para>
/// Cache invariants:
/// </para>
/// <list type="bullet">
///   <item><b>Configuration fingerprint</b>: a stable string mixing the
///   compiler release (<see cref="CompilerRelease.Version"/>), the
///   shared <c>--file-prefix</c> and each target's per-run flags
///   (e.g., the TypeScript target's <c>NamespaceBarrels</c>,
///   <c>StripInterfacePrefix</c>). A Metano upgrade or a flag flip
///   invalidates the cache even when sources and references are
///   byte-identical (#433).</item>
///   <item><b>Source hashes</b>: SHA-256 of every C# syntax tree the
///   compilation parsed. Catches body edits the type-level dependency
///   graph alone would miss (ADR-0018 leaves bodies out of the
///   signature surface).</item>
///   <item><b>Reference fingerprints</b>: <c>length:lastWriteTimeUtc</c>
///   per metadata reference. Picks up assembly swaps without reading
///   the .dll bytes.</item>
///   <item><b>Asset source hashes</b> (FR-048): SHA-256 of every
///   <c>&lt;MetanoAsset&gt;</c> source file declared on the run.
///   Editing an asset (or changing its destination) invalidates the
///   short-circuit so the file gets re-copied to the output.</item>
///   <item><b>Output hashes</b>: SHA-256 of every file the previous
///   run emitted into the output directory. If a user (or
///   <c>--clean</c> on a sibling target, or a manual <c>rm</c>) deletes
///   a file we treat the cache as stale and regenerate.</item>
///   <item><b>Package dependencies</b>: the previous run's
///   <see cref="TargetOutput.PackageDependencies"/>, not part of the key
///   but restored on a hit so the target's package manifest stage sees
///   them without transforming (#299).</item>
///   <item><b>Diagnostics</b>: the previous run's non-error diagnostics from the
///   target and the emit stage, restored on a hit and reported again through the run's
///   <see cref="Metano.Compiler.Diagnostics.DiagnosticPolicy"/> so a warning is never shown only once
///   (#785). The frontend's diagnostics are not stored: the frontend runs on every build.</item>
///   <item><b>Module side-effect files</b>: the previous run's
///   <see cref="TargetOutput.ModuleSideEffectFiles"/>, restored the same way (#368).</item>
/// </list>
///
/// <para>
/// The cache file is stored at <c>&lt;outputDir&gt;/.metano-cache.json</c>
/// so it lives next to the artifacts it describes; <c>--clean</c>
/// wipes it alongside the outputs it pinned.
/// </para>
/// </summary>
public sealed record TranspilationCache(
    int FormatVersion,
    string Target,
    string ConfigurationFingerprint,
    IReadOnlyDictionary<string, string> SourceHashes,
    IReadOnlyDictionary<string, string> ReferenceFingerprints,
    IReadOnlyDictionary<string, string> AssetSourceHashes,
    IReadOnlyDictionary<string, string> OutputHashes,
    IReadOnlyDictionary<string, string> PackageDependencies,
    IReadOnlyList<string>? ModuleSideEffectFiles = null,
    IReadOnlyList<CachedDiagnostic>? Diagnostics = null
)
{
    public const int CurrentFormatVersion = 6;
    public const string FileName = BuildStateFiles.Prefix + "cache.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <summary>
    /// Reads <c>.metano-cache.json</c> from <paramref name="outputDir"/>.
    /// Returns <see langword="null"/> on missing file, format-version
    /// mismatch, JSON parse failure, or any partially populated section
    /// (defense against a hand-edited cache with required dictionaries
    /// stripped to <c>null</c>).
    /// </summary>
    public static TranspilationCache? TryRead(string outputDir)
    {
        var path = Path.Combine(outputDir, FileName);
        if (!File.Exists(path))
            return null;

        try
        {
            var json = File.ReadAllText(path);
            var cache = JsonSerializer.Deserialize<TranspilationCache>(json, JsonOptions);
            return IsStructurallyValid(cache) ? cache : null;
        }
        catch
        {
            // A corrupt cache file is treated as a miss — the next
            // run rebuilds from scratch and overwrites the bad file.
            return null;
        }
    }

    /// <summary>
    /// Predicate guarding <see cref="TryRead"/>'s success path against
    /// hand-edited / partially-deserialised cache files. Every
    /// required section must be non-null and the schema version must
    /// match the current format.
    /// </summary>
    private static bool IsStructurallyValid([NotNullWhen(true)] TranspilationCache? cache) =>
        cache is not null
        && cache.FormatVersion == CurrentFormatVersion
        && cache.Target is not null
        && cache.ConfigurationFingerprint is not null
        && cache.SourceHashes is not null
        && cache.ReferenceFingerprints is not null
        && cache.AssetSourceHashes is not null
        && cache.OutputHashes is not null
        && cache.PackageDependencies is not null;

    public void Write(string outputDir)
    {
        Directory.CreateDirectory(outputDir);
        var path = Path.Combine(outputDir, FileName);
        File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions));
    }
}
