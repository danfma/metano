using System.Text.Json.Nodes;
using Metano.Compiler.TypeScript.AST;
using Metano.Packaging;

namespace Metano.Tests;

public class ImportAliasLifecycleTests
{
    private readonly List<string> _roots = [];

    [Test]
    [Arguments("source", "dev")]
    [Arguments("dev", "dev2")]
    [Arguments("dev", "source")]
    public async Task OwnedAlias_LayoutAndConditionRename_RetainsCurrentOwnedTargets(
        string previousCondition,
        string nextCondition
    )
    {
        var root = CreateRoot();
        var files = new[] { new TsSourceFile("index.ts", []) };

        await Assert
            .That(SourceCondition.TryFrom(previousCondition, out var previous, out _))
            .IsTrue();

        await Assert.That(SourceCondition.TryFrom(nextCondition, out var next, out _)).IsTrue();

        PackageJsonWriter.UpdateOrCreate(
            root,
            Path.Combine(root, "src"),
            files,
            importAlias: "app",
            sourceCondition: previous
        );

        PackageJsonWriter.UpdateOrCreate(
            root,
            Path.Combine(root, "generated"),
            files,
            importAlias: "app",
            sourceCondition: next
        );

        var manifest = ReadManifest(root);

        foreach (var key in new[] { "#app/*", "#app" })
        {
            var mapping = manifest["imports"]![key]!.AsObject();

            await Assert
                .That(mapping.Any(entry => entry.Value!.GetValue<string>().StartsWith("./src/")))
                .IsFalse();

            await Assert
                .That(JsonNode.DeepEquals(mapping, manifest["metanoGeneratedImports"]?[key]))
                .IsTrue();

            if (previousCondition == "source")
                await Assert.That(mapping.ContainsKey(previousCondition)).IsFalse();
            else
                await Assert
                    .That(mapping[previousCondition]!.GetValue<string>())
                    .IsEqualTo(mapping[nextCondition]!.GetValue<string>());
        }

        PackageJsonWriter.UpdateOrCreate(root, Path.Combine(root, "generated"), files);

        await Assert.That(ReadManifest(root).ContainsKey("imports")).IsFalse();
        await Assert.That(ReadManifest(root).ContainsKey("metanoGeneratedImports")).IsFalse();
    }

    [Test]
    public async Task SameOwnedAlias_IsUpdatedAfterOutputLayoutChanges()
    {
        var root = CreateRoot();
        var files = new[] { new TsSourceFile("index.ts", []) };

        PackageJsonWriter.UpdateOrCreate(
            root,
            Path.Combine(root, "src"),
            files,
            importAlias: "app"
        );

        PackageJsonWriter.UpdateOrCreate(
            root,
            Path.Combine(root, "generated"),
            files,
            importAlias: "app"
        );

        var manifest = ReadManifest(root);

        await Assert
            .That(manifest["imports"]?["#app/*"]?["source"]?.GetValue<string>())
            .IsEqualTo("./generated/*.ts");

        await Assert
            .That(manifest["imports"]?["#app"]?["source"]?.GetValue<string>())
            .IsEqualTo("./generated/index.ts");

        await Assert
            .That(JsonNode.DeepEquals(manifest["imports"], manifest["metanoGeneratedImports"]))
            .IsTrue();

        PackageJsonWriter.UpdateOrCreate(root, Path.Combine(root, "generated"), files);

        await Assert.That(ReadManifest(root).ContainsKey("imports")).IsFalse();
        await Assert.That(ReadManifest(root).ContainsKey("metanoGeneratedImports")).IsFalse();
    }

    [Test]
    public async Task OwnedAlias_RemapRetainsOnlyObsoleteSourceConditions()
    {
        var root = CreateRoot();
        var files = new[] { new TsSourceFile("index.ts", []) };

        PackageJsonWriter.UpdateOrCreate(
            root,
            Path.Combine(root, "src"),
            files,
            importAlias: "app"
        );

        var manifest = ReadManifest(root);

        // Simulate intact provenance from an older writer with obsolete conditions.
        foreach (var key in new[] { "#app/*", "#app" })
        {
            var mapping = manifest["imports"]![key]!.AsObject();
            mapping["old-source"] = mapping["default"]!.DeepClone();
            mapping["old-import"] = mapping["import"]!.DeepClone();
            mapping["old-types"] = mapping["types"]!.DeepClone();
            mapping["old-disabled"] = null;
            manifest["metanoGeneratedImports"]![key] = mapping.DeepClone();
        }

        File.WriteAllText(Path.Combine(root, "package.json"), manifest.ToJsonString());

        PackageJsonWriter.UpdateOrCreate(
            root,
            Path.Combine(root, "generated"),
            files,
            importAlias: "app"
        );

        var updated = ReadManifest(root);

        foreach (var key in new[] { "#app/*", "#app" })
        {
            var mapping = updated["imports"]![key]!.AsObject();

            await Assert
                .That(JsonNode.DeepEquals(mapping["old-source"], mapping["source"]))
                .IsTrue();

            await Assert.That(mapping.ContainsKey("old-import")).IsFalse();
            await Assert.That(mapping.ContainsKey("old-types")).IsFalse();
            await Assert.That(mapping.ContainsKey("old-disabled")).IsFalse();

            await Assert
                .That(JsonNode.DeepEquals(mapping, updated["metanoGeneratedImports"]![key]))
                .IsTrue();
        }

        PackageJsonWriter.UpdateOrCreate(root, Path.Combine(root, "generated"), files);

        await Assert.That(ReadManifest(root).ContainsKey("imports")).IsFalse();
        await Assert.That(ReadManifest(root).ContainsKey("metanoGeneratedImports")).IsFalse();
    }

    [Test]
    public async Task ConsumerMappingEqualToNewLayout_ReleasesOwnershipAndIsNeverReadopted()
    {
        var root = CreateRoot();
        var files = new[] { new TsSourceFile("index.ts", []) };

        PackageJsonWriter.UpdateOrCreate(
            root,
            Path.Combine(root, "src"),
            files,
            importAlias: "app"
        );

        var manifest = ReadManifest(root);

        foreach (var key in new[] { "#app/*", "#app" })
        {
            var mapping = manifest["imports"]![key]!.AsObject();

            foreach (var condition in new[] { "source", "bun", "default" })
                mapping[condition] = mapping[condition]!
                    .GetValue<string>()
                    .Replace("./src/", "./generated/");
        }

        var consumerImports = manifest["imports"]!.DeepClone();
        File.WriteAllText(Path.Combine(root, "package.json"), manifest.ToJsonString());

        PackageJsonWriter.UpdateOrCreate(
            root,
            Path.Combine(root, "generated"),
            files,
            importAlias: "app"
        );

        await Assert.That(ReadManifest(root).ContainsKey("metanoGeneratedImports")).IsFalse();

        await Assert
            .That(JsonNode.DeepEquals(ReadManifest(root)["imports"], consumerImports))
            .IsTrue();

        PackageJsonWriter.UpdateOrCreate(
            root,
            Path.Combine(root, "generated"),
            files,
            importAlias: "app"
        );

        await Assert.That(ReadManifest(root).ContainsKey("metanoGeneratedImports")).IsFalse();

        PackageJsonWriter.UpdateOrCreate(root, Path.Combine(root, "generated"), files);

        await Assert
            .That(JsonNode.DeepEquals(ReadManifest(root)["imports"], consumerImports))
            .IsTrue();
    }

    [Test]
    public async Task MissingImports_ClearsOrphanOwnershipLedger()
    {
        var root = CreateRoot();
        var source = Path.Combine(root, "src");

        PackageJsonWriter.UpdateOrCreate(root, source, [], importAlias: "app");

        var manifest = ReadManifest(root);
        manifest.Remove("imports");
        File.WriteAllText(Path.Combine(root, "package.json"), manifest.ToJsonString());

        PackageJsonWriter.UpdateOrCreate(root, source, []);

        await Assert.That(ReadManifest(root).ContainsKey("metanoGeneratedImports")).IsFalse();
    }

    [Test]
    [Arguments("browser", "./browser/*.js")]
    [Arguments("import", "./custom/*.js")]
    public async Task CustomizedOwnedAlias_IsPreservedAndOwnershipReleased(
        string condition,
        string target
    )
    {
        var root = CreateRoot();
        var source = Path.Combine(root, "src");

        PackageJsonWriter.UpdateOrCreate(root, source, [], importAlias: "app");

        var manifest = ReadManifest(root);
        manifest["imports"]!["#app/*"]![condition] = target;
        File.WriteAllText(Path.Combine(root, "package.json"), manifest.ToJsonString());

        PackageJsonWriter.UpdateOrCreate(
            root,
            Path.Combine(root, "generated"),
            [],
            importAlias: "app"
        );

        PackageJsonWriter.UpdateOrCreate(root, source, []);

        var updated = ReadManifest(root);

        await Assert
            .That(updated["imports"]?["#app/*"]?[condition]?.GetValue<string>())
            .IsEqualTo(target);

        await Assert.That(updated.ContainsKey("metanoGeneratedImports")).IsFalse();
    }

    [Test]
    public async Task HandAuthoredSameTreeAlias_SurvivesReconfiguration()
    {
        var root = CreateRoot();
        var source = Path.Combine(root, "src");

        PackageJsonWriter.UpdateOrCreate(
            root,
            source,
            [new TsSourceFile("index.ts", [])],
            importAlias: "app"
        );

        var manifest = ReadManifest(root);
        manifest["imports"]!["#lib/*"] = manifest["imports"]!["#app/*"]!.DeepClone();
        manifest["imports"]!["#lib"] = manifest["imports"]!["#app"]!.DeepClone();
        File.WriteAllText(Path.Combine(root, "package.json"), manifest.ToJsonString());

        PackageJsonWriter.UpdateOrCreate(
            root,
            source,
            [new TsSourceFile("index.ts", [])],
            importAlias: "next"
        );

        var imports = (JsonObject)ReadManifest(root)["imports"]!;

        await Assert.That(imports.ContainsKey("#app/*")).IsFalse();
        await Assert.That(imports.ContainsKey("#lib/*")).IsTrue();
        await Assert.That(imports.ContainsKey("#lib")).IsTrue();
    }

    [Test]
    public async Task PreexistingAlias_IsNotClaimedEvenWhenConfigured()
    {
        var root = CreateRoot();
        var source = Path.Combine(root, "src");

        PackageJsonWriter.UpdateOrCreate(root, source, [], importAlias: "app");

        var manifest = ReadManifest(root);
        manifest.Remove("metanoGeneratedImports");
        File.WriteAllText(Path.Combine(root, "package.json"), manifest.ToJsonString());

        PackageJsonWriter.UpdateOrCreate(root, source, [], importAlias: "app");
        PackageJsonWriter.UpdateOrCreate(root, source, []);

        await Assert.That(ReadManifest(root)["imports"]?["#app/*"]).IsNotNull();
    }

    [Test]
    public async Task OwnedAlias_IsPrunedAfterOutputLayoutChanges()
    {
        var root = CreateRoot();

        PackageJsonWriter.UpdateOrCreate(root, Path.Combine(root, "src"), [], importAlias: "old");

        PackageJsonWriter.UpdateOrCreate(
            root,
            Path.Combine(root, "generated"),
            [],
            importAlias: "next"
        );

        var imports = (JsonObject)ReadManifest(root)["imports"]!;

        await Assert.That(imports.ContainsKey("#old/*")).IsFalse();
        await Assert.That(imports.ContainsKey("#next/*")).IsTrue();
    }

    [After(Test)]
    public void Cleanup()
    {
        foreach (var root in _roots.Where(Directory.Exists))
            Directory.Delete(root, recursive: true);
    }

    [Test]
    [Arguments(null)]
    [Arguments("next")]
    public async Task ReconfigureAlias_PrunesOnlyObsoleteWriterMappings(string? nextAlias)
    {
        var root = CreateRoot();
        var source = Path.Combine(root, "src", "contracts");
        var files = new[] { new TsSourceFile("index.ts", []) };

        PackageJsonWriter.UpdateOrCreate(
            root,
            source,
            files,
            importAlias: "contracts",
            srcRoot: "src"
        );

        var manifest = ReadManifest(root);
        var imports = (JsonObject)manifest["imports"]!;
        imports["#custom/*"] = new JsonObject { ["default"] = "./custom/*.ts" };
        imports["#retargeted/*"] = imports["#contracts/*"]!.DeepClone();
        imports["#retargeted/*"]!["import"] = "./other/*.js";
        imports["#extended/*"] = imports["#contracts/*"]!.DeepClone();
        imports["#extended/*"]!["browser"] = "./browser/*.js";
        File.WriteAllText(Path.Combine(root, "package.json"), manifest.ToJsonString());

        PackageJsonWriter.UpdateOrCreate(
            root,
            source,
            files,
            importAlias: nextAlias,
            srcRoot: "src"
        );

        var updated = (JsonObject)ReadManifest(root)["imports"]!;

        await Assert.That(updated.ContainsKey("#contracts/*")).IsFalse();
        await Assert.That(updated.ContainsKey("#contracts")).IsFalse();
        await Assert.That(updated.ContainsKey("#custom/*")).IsTrue();
        await Assert.That(updated.ContainsKey("#retargeted/*")).IsTrue();
        await Assert.That(updated.ContainsKey("#extended/*")).IsTrue();
        await Assert.That(updated.ContainsKey("#next/*")).IsEqualTo(nextAlias is not null);

        var first = File.ReadAllText(Path.Combine(root, "package.json"));

        PackageJsonWriter.UpdateOrCreate(
            root,
            source,
            files,
            importAlias: nextAlias,
            srcRoot: "src"
        );

        await Assert.That(File.ReadAllText(Path.Combine(root, "package.json"))).IsEqualTo(first);
    }

    [Test]
    public async Task RemoveAlias_RemovesEmptyImportsObject()
    {
        var root = CreateRoot();
        var source = Path.Combine(root, "src");

        PackageJsonWriter.UpdateOrCreate(root, source, [], importAlias: "old");
        PackageJsonWriter.UpdateOrCreate(root, source, []);

        await Assert.That(ReadManifest(root).ContainsKey("imports")).IsFalse();
    }

    [Test]
    public async Task RemoveRootBarrel_PrunesObsoleteBareAlias()
    {
        var root = CreateRoot();
        var source = Path.Combine(root, "src");

        PackageJsonWriter.UpdateOrCreate(
            root,
            source,
            [new TsSourceFile("index.ts", [])],
            importAlias: "app"
        );

        PackageJsonWriter.UpdateOrCreate(
            root,
            source,
            [new TsSourceFile("item.ts", [])],
            importAlias: "app"
        );

        var imports = (JsonObject)ReadManifest(root)["imports"]!;

        await Assert.That(imports.ContainsKey("#app")).IsFalse();
        await Assert.That(imports.ContainsKey("#app/*")).IsTrue();
    }

    private string CreateRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), $"metano-alias-lifecycle-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        _roots.Add(root);

        return root;
    }

    private static JsonObject ReadManifest(string root) =>
        (JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(root, "package.json")))!;
}
