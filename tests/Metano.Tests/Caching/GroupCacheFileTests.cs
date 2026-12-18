using System.Text.Json.Nodes;
using Metano.Compiler.TypeScript.Caching;
using Metano.Packaging.Dependencies;

namespace Metano.Tests.Caching;

/// <summary>
/// Pin the on-disk format-version guard on
/// <see cref="GroupCacheFile"/>. The v2 → v3 bump (#220) added
/// <see cref="CachedExportKind"/>; a stale v2 cache silently
/// deserialising under v3 code would default every <c>kind</c> to
/// <c>Class</c> and misclassify every type-only export.
/// </summary>
public class GroupCacheFileTests
{
    private readonly List<string> _tempDirs = new();

    [After(Test)]
    public void DeleteTempDirs()
    {
        foreach (var dir in _tempDirs)
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    public async Task TryRead_RejectsStaleV2File()
    {
        var dir = MakeTempDir();
        await File.WriteAllTextAsync(
            Path.Combine(dir, GroupCacheFile.FileName),
            """
            {
              "formatVersion": 2,
              "configurationFingerprint": "fp",
              "groups": {}
            }
            """
        );

        var cache = GroupCacheFile.TryRead(dir);
        await Assert.That(cache).IsNull();
    }

    [Test]
    public async Task RoundTrip_PersistsCachedExportKindByName()
    {
        var dir = MakeTempDir();
        var original = new GroupCacheFile(
            FormatVersion: GroupCacheFile.CurrentFormatVersion,
            ConfigurationFingerprint: "fp",
            Groups: new Dictionary<string, GroupCacheEntry>(StringComparer.Ordinal)
            {
                ["g"] = new GroupCacheEntry(
                    "closure-hash",
                    [
                        new CachedFileMetadata(
                            "foo.ts",
                            "deadbeef",
                            [],
                            [new CachedExport("Foo", CachedExportKind.TypeAlias)]
                        ),
                    ],
                    new Dictionary<string, PackageRequirement>(StringComparer.Ordinal)
                    {
                        ["@acme/shared"] = PackageRequirement.Declared("^1.2.3"),
                    }
                )
                {
                    CheckedCasts = ["Leaf"],
                },
            }
        );

        original.Write(dir);
        var raw = await File.ReadAllTextAsync(Path.Combine(dir, GroupCacheFile.FileName));

        // String-enum serialisation: caches survive enum-value reordering.
        await Assert.That(raw).Contains("\"TypeAlias\"");

        var roundTripped = GroupCacheFile.TryRead(dir);
        await Assert.That(roundTripped).IsNotNull();
        await Assert
            .That(roundTripped!.Groups["g"].Files[0].Exports[0].Kind)
            .IsEqualTo(CachedExportKind.TypeAlias);

        await Assert
            .That(roundTripped.Groups["g"].Dependencies["@acme/shared"].WrittenVersion.Value)
            .IsEqualTo("^1.2.3");

        await Assert.That(roundTripped.Groups["g"].CheckedCasts).IsEquivalentTo(["Leaf"]);
    }

    /// <summary>
    /// The cache serializes the domain value objects, so their JSON shape is part of the
    /// cache schema: changing it needs a new <see cref="GroupCacheFile.CurrentFormatVersion"/>.
    /// </summary>
    [Test]
    public async Task Write_PinsTheShapeOfACachedRequirement()
    {
        var dir = MakeTempDir();
        var requirement = PackageRequirement
            .BuiltIn("^0.5.1")
            .Merge(PackageRequirement.Declared("^1.2.3"))
            .Merge(PackageRequirement.Declared("^2.0.0"));

        CacheOf(requirement).Write(dir);

        var written = JsonNode.Parse(
            await File.ReadAllTextAsync(Path.Combine(dir, GroupCacheFile.FileName))
        )!;
        var cached = written["groups"]!["g"]!["dependencies"]!["@acme/shared"]!;

        await Assert.That(written["formatVersion"]!.GetValue<int>()).IsEqualTo(10);
        await Assert
            .That(cached.ToJsonString())
            .IsEqualTo("""{"declaredVersions":["^2.0.0","^1.2.3"],"builtInVersion":"^0.5.1"}""");
    }

    [Test]
    public async Task TryRead_OrdersAndDeduplicatesDeclaredVersions()
    {
        var dir = MakeTempDir();

        CacheOf(PackageRequirement.Declared("^1.2.3")).Write(dir);

        var path = Path.Combine(dir, GroupCacheFile.FileName);
        var edited = JsonNode.Parse(await File.ReadAllTextAsync(path))!;
        edited["groups"]!["g"]!["dependencies"]!["@acme/shared"]!["declaredVersions"] =
            new JsonArray("^1.2.3", "^2.0.0", "^1.2.3");
        await File.WriteAllTextAsync(path, edited.ToJsonString());

        var requirement = GroupCacheFile.TryRead(dir)!.Groups["g"].Dependencies["@acme/shared"];

        await Assert
            .That(string.Join(",", requirement.DeclaredVersions))
            .IsEqualTo("^2.0.0,^1.2.3");
        await Assert.That(requirement.WrittenVersion.Value).IsEqualTo("^2.0.0");
    }

    private static GroupCacheFile CacheOf(PackageRequirement requirement) =>
        new(
            FormatVersion: GroupCacheFile.CurrentFormatVersion,
            ConfigurationFingerprint: "fp",
            Groups: new Dictionary<string, GroupCacheEntry>(StringComparer.Ordinal)
            {
                ["g"] = new GroupCacheEntry(
                    "closure-hash",
                    [],
                    new Dictionary<string, PackageRequirement>(StringComparer.Ordinal)
                    {
                        ["@acme/shared"] = requirement,
                    }
                )
                {
                    CheckedCasts = [],
                },
            }
        );

    [Test]
    public async Task TryRead_RejectsEntryWithoutCheckedCasts()
    {
        var dir = MakeTempDir();

        await File.WriteAllTextAsync(
            Path.Combine(dir, GroupCacheFile.FileName),
            $$"""
            {
              "formatVersion": {{GroupCacheFile.CurrentFormatVersion}},
              "configurationFingerprint": "fp",
              "groups": {
                "g": { "closureHash": "closure-hash", "files": [], "dependencies": {} }
              }
            }
            """
        );

        var cache = GroupCacheFile.TryRead(dir);

        await Assert.That(cache).IsNull();
    }

    [Test]
    public async Task TryRead_RejectsEntryWithoutDependencies()
    {
        var dir = MakeTempDir();

        await File.WriteAllTextAsync(
            Path.Combine(dir, GroupCacheFile.FileName),
            $$"""
            {
              "formatVersion": {{GroupCacheFile.CurrentFormatVersion}},
              "configurationFingerprint": "fp",
              "groups": { "g": { "closureHash": "closure-hash", "files": [] } }
            }
            """
        );

        var cache = GroupCacheFile.TryRead(dir);

        await Assert.That(cache).IsNull();
    }

    private string MakeTempDir()
    {
        var dir = Path.Combine(
            Path.GetTempPath(),
            "metano-group-cache-test-" + Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(dir);
        _tempDirs.Add(dir);
        return dir;
    }
}
