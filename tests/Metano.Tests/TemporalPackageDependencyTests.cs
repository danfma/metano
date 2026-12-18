using System.Text.Json.Nodes;
using Metano.Compiler;
using Metano.Compiler.Diagnostics;
using Metano.Compiler.IR;
using Metano.Packaging;

namespace Metano.Tests;

public class TemporalPackageDependencyTests
{
    [Test]
    [Arguments("^0.5.1", "^0.6.0", "^0.6.0")]
    [Arguments("^0.5.0", "^0.4.0", "^0.5.0")]
    [Arguments("^0.5.0", "~0.6.0", "^0.5.0")]
    [Arguments("^0.5.0", "0.6.0", "^0.5.0")]
    public async Task Refresh_UsesActualRequiredSpecifier(
        string existing,
        string required,
        string expected
    )
    {
        var root = Path.Combine(Path.GetTempPath(), $"metano-temporal-required-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);

        var manifest = new JsonObject
        {
            ["dependencies"] = new JsonObject
            {
                [TemporalPackageDependency.PackageName] = existing,
            },
        };

        File.WriteAllText(Path.Combine(root, "package.json"), manifest.ToJsonString());

        try
        {
            PackageJsonWriter.UpdateOrCreate(
                root,
                Path.Combine(root, "src"),
                [],
                crossPackageDependencies: new Dictionary<string, string>
                {
                    [TemporalPackageDependency.PackageName] = required,
                }
            );

            var updated = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "package.json")))!;

            await Assert
                .That(
                    updated["dependencies"]
                        ?[TemporalPackageDependency.PackageName]?.GetValue<string>()
                )
                .IsEqualTo(expected);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    [Arguments("dependencies", "0.5.0")]
    [Arguments("dependencies", "~0.5.0")]
    [Arguments("dependencies", "*")]
    [Arguments("dependencies", "^0.5.2")]
    [Arguments("dependencies", "^0.6.0")]
    [Arguments("dependencies", "^1.0.0")]
    [Arguments("dependencies", "^0.5.1")]
    [Arguments("devDependencies", "0.5.0")]
    [Arguments("peerDependencies", "^0.5.0")]
    [Arguments("optionalDependencies", "0.5.0")]
    public async Task ConsumerDeclaration_Wins(string section, string version)
    {
        var root = Path.Combine(Path.GetTempPath(), $"metano-temporal-pin-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        var manifest = new JsonObject
        {
            [section] = new JsonObject { [TemporalPackageDependency.PackageName] = version },
        };
        File.WriteAllText(Path.Combine(root, "package.json"), manifest.ToJsonString());

        try
        {
            PackageJsonWriter.UpdateOrCreate(
                root,
                Path.Combine(root, "src"),
                [],
                crossPackageDependencies: new Dictionary<string, string>
                {
                    [TemporalPackageDependency.PackageName] =
                        TemporalPackageDependency.VersionSpecifier,
                }
            );

            var updated = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "package.json")))!;

            await Assert
                .That(updated[section]?[TemporalPackageDependency.PackageName]?.GetValue<string>())
                .IsEqualTo(version);

            if (section != "dependencies")
                await Assert
                    .That(updated["dependencies"]?[TemporalPackageDependency.PackageName])
                    .IsNull();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    [Arguments("^0.4.0")]
    [Arguments("^0.5.0")]
    public async Task WriterCaretRange_IsRefreshed(string version)
    {
        var root = Path.Combine(Path.GetTempPath(), $"metano-temporal-range-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);

        File.WriteAllText(
            Path.Combine(root, "package.json"),
            new JsonObject
            {
                ["dependencies"] = new JsonObject
                {
                    [TemporalPackageDependency.PackageName] = version,
                },
            }.ToJsonString()
        );

        try
        {
            PackageJsonWriter.UpdateOrCreate(
                root,
                Path.Combine(root, "src"),
                [],
                crossPackageDependencies: new Dictionary<string, string>
                {
                    [TemporalPackageDependency.PackageName] =
                        TemporalPackageDependency.VersionSpecifier,
                }
            );

            var updated = JsonNode.Parse(File.ReadAllText(Path.Combine(root, "package.json")))!;

            await Assert
                .That(
                    updated["dependencies"]
                        ?[TemporalPackageDependency.PackageName]?.GetValue<string>()
                )
                .IsEqualTo(TemporalPackageDependency.VersionSpecifier);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task DeclaredVersion_WinsOverTheBuiltInOne()
    {
        var (dependencies, diagnostics) = TransformDependencies(
            """
            using System;
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            [Import("Instant", from: "@js-temporal/polyfill", Version = "^0.4.4")]
            public class Instant { }

            public class Schedule
            {
                public DateTime Start { get; set; }
                public Instant? Stamp { get; set; }
            }
            """
        );

        await Assert.That(dependencies[TemporalPackageDependency.PackageName]).IsEqualTo("^0.4.4");

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.CrossPackageResolution))
            .IsEmpty();
    }

    [Test]
    public async Task ConflictingDeclaredVersions_WriteTheHighestAndWarn()
    {
        var (dependencies, diagnostics) = TransformDependencies(
            """
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            [Import("Instant", from: "@js-temporal/polyfill", Version = "^0.10.0")]
            public class Instant { }

            [Import("Duration", from: "@js-temporal/polyfill", Version = "^0.9.0")]
            public class Span { }

            public class Schedule
            {
                public Instant? Stamp { get; set; }
                public Span? Length { get; set; }
            }
            """
        );

        await Assert.That(dependencies[TemporalPackageDependency.PackageName]).IsEqualTo("^0.10.0");

        var warning = diagnostics.Single(d => d.Code == DiagnosticCodes.CrossPackageResolution);

        await Assert.That(warning.Severity).IsEqualTo(MetanoDiagnosticSeverity.Warning);
        await Assert.That(warning.Message).Contains("'^0.10.0', '^0.9.0'");
    }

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

    private static (
        IReadOnlyDictionary<string, string> Dependencies,
        IReadOnlyList<MetanoDiagnostic> Diagnostics
    ) TransformDependencies(string source)
    {
        var compilation = TranspileHelper.CompileLibrary(source);
        var target = new TypeScriptTarget();

        var output = target.Transform(
            new CSharpSourceFrontend().ExtractFromCompilation(compilation),
            compilation
        );

        return (target.LastPackageManifestInputs.CrossPackageDependencies, output.Diagnostics);
    }
}
