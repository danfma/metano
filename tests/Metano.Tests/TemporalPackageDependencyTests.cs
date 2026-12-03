using System.Text.Json.Nodes;
using Metano.Compiler;
using Metano.Compiler.IR;
using Metano.Packaging;

namespace Metano.Tests;

public class TemporalPackageDependencyTests
{
    [Test]
    [Arguments("System.DateOnly")]
    [Arguments("System.TimeOnly")]
    [Arguments("System.DateTime")]
    [Arguments("System.DateTimeOffset")]
    [Arguments("System.TimeSpan")]
    public async Task TemporalTypes_DeclareRuntimePolyfillVersion(string type)
    {
        var compilation = TranspileHelper.CompileLibrary(
            $$"""
            [assembly: TranspileAssembly]
            public class Schedule { public {{type}} Value { get; set; } }
            """
        );

        var ir = new CSharpSourceFrontend().ExtractFromCompilation(compilation);
        var target = new TypeScriptTarget();
        var output = target.Transform(ir, compilation);
        var inputs = target.LastPackageManifestInputs;

        var runtime = JsonNode.Parse(
            File.ReadAllText(
                Path.Combine(
                    TranspileHelper.RepositoryRoot(),
                    "targets/js/metano-runtime/package.json"
                )
            )
        )!;

        var version = runtime["dependencies"]?["@js-temporal/polyfill"]?.GetValue<string>();
        var root = Path.Combine(Path.GetTempPath(), $"metano-temporal-package-{Guid.NewGuid():N}");

        try
        {
            PackageJsonWriter.UpdateOrCreate(
                root,
                Path.Combine(root, "src"),
                inputs.SourceFiles,
                crossPackageDependencies: inputs.CrossPackageDependencies
            );

            var package = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "package.json")))!;

            await Assert
                .That(package["dependencies"]?["@js-temporal/polyfill"]?.GetValue<string>())
                .IsEqualTo(version);

            var cachedTarget = new TypeScriptTarget();

            cachedTarget.AdoptCachedOutput(
                ir,
                compilation,
                new CachedTargetOutput(
                    output.Files,
                    output.PackageDependencies,
                    output.ModuleSideEffectFiles,
                    output.Diagnostics
                )
            );

            await Assert
                .That(
                    cachedTarget.LastPackageManifestInputs.CrossPackageDependencies.GetValueOrDefault(
                        "@js-temporal/polyfill"
                    )
                )
                .IsEqualTo(version);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task NoTemporalImport_DoesNotDeclarePolyfill()
    {
        var compilation = TranspileHelper.CompileLibrary(
            """
            [assembly: TranspileAssembly]
            public class Counter { public int Value { get; set; } }
            """
        );

        var target = new TypeScriptTarget();

        target.Transform(
            new CSharpSourceFrontend().ExtractFromCompilation(compilation),
            compilation
        );

        await Assert
            .That(
                target.LastPackageManifestInputs.CrossPackageDependencies.ContainsKey(
                    "@js-temporal/polyfill"
                )
            )
            .IsFalse();
    }
}
