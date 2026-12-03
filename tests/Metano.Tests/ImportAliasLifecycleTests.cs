using System.Text.Json.Nodes;
using Metano.Compiler.TypeScript.AST;
using Metano.Packaging;

namespace Metano.Tests;

public class ImportAliasLifecycleTests
{
    private readonly List<string> _roots = [];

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
