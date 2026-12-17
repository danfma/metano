using ConsoleAppFramework;
using Metano.Compiler;
using Metano.Compiler.Diagnostics;
using Metano.Compiler.TypeScript;
using Metano.Compiler.Watch;
using Metano.Packaging;

namespace Metano;

public class Commands
{
    /// <summary>
    /// Transpile C# types to TypeScript.
    /// </summary>
    /// <param name="project">-p, Path to the C# project file (.csproj)</param>
    /// <param name="output">-o, Output directory for generated TypeScript files</param>
    /// <param name="time">-t, Show compilation and transpilation timings</param>
    /// <param name="clean">-c, Clean output directory before generating</param>
    /// <param name="packageRoot">Root directory of the consumer package. Default: the nearest directory with a package.json, searching up from --output but never past the workspace boundary (see docs/cross-package.md); without a match, the parent of --output. When that parent lies outside the workspace, the run fails with MS0044: pass this flag or --skip-package-json.</param>
    /// <param name="dist">Path (relative to packageRoot) where the JS build output lives (default: ./dist)</param>
    /// <param name="srcRoot">TypeScript source root relative to packageRoot (default: inferred from first segment of output path). Used to compute the dist prefix when output targets a subdirectory (e.g., src/domain/).</param>
    /// <param name="importAlias">Writes a package.json `imports` map for hand-written code: `#&lt;alias&gt;/*` (and `#&lt;alias&gt;` when a root barrel exists) pointing into the generated files, with a `bun` condition before `import` (e.g. `contracts` → `#contracts/...`). Generated code always imports its files by relative `.js` specifiers and never needs the map. A leading `#` is optional; use a simple identifier (letters, digits, `-`, `_`); blank means unset (no `imports` entries). Does not affect cross-package imports, which use the referenced package's npm name.</param>
    /// <param name="sourceCondition">Name of the package.json export condition that resolves the package's `exports` and `imports` to the generated `.ts` sources (default: `source`). Use a package-specific name such as `metano-source` so a consumer can enable it for this package alone (Vite `resolve.conditions`, TypeScript `customConditions`) without also opting third-party packages that export `source` into raw-source resolution. Letters, digits, `-`, `_`, `.` and `:`; all-digit names, Node built-in conditions (`import`, `require`, `default`, `types`, `node`, `browser`, ...) and bundler defaults (`module`, `development`, `production`) are rejected with MS0059. Switching from the default replaces the `source` entry an earlier run wrote; after renaming between custom names, delete the old key.</param>
    /// <param name="skipPackageJson">Skip generating/updating package.json</param>
    /// <param name="namespaceBarrels">Emit an additional src/index.ts root barrel mirroring the C# namespace hierarchy via `export namespace` blocks (opt-in; see ADR-0006).</param>
    /// <param name="stripInterfacePrefix">Drop the C# `I` prefix from generated interface names when it is followed by another uppercase letter (opt-in). Collisions with sibling types in the same namespace keep the prefix and emit MS0017.</param>
    /// <param name="usingLowering">How a C# `using` is emitted: `native` (default) emits a TypeScript `using` declaration, which needs `ESNext.Disposable` in the consumer's tsconfig `lib` (below target `ESNext`, TypeScript downlevels it to its disposal helpers); `tryFinally` keeps the 3.3.0 `try`/`finally` lowering that calls `dispose()`. Wired from MSBuild's `MetanoUsingLowering`.</param>
    /// <param name="filePrefix">Opaque text written verbatim at the top of every generated file, followed by a single newline. Use to inject formatter / lint directives (e.g., a Biome `biome-ignore-all` block, a Prettier `// @prettier-ignore`, a `// @generated` provenance marker).</param>
    /// <param name="dryRun">Run the full pipeline but do NOT write any files. Print a preflight summary (file count + total line count + per-file paths) instead. Useful for CI preflight checks and exploratory runs. Skips the package.json update too.</param>
    /// <param name="noCache">Disable the incremental cache. Forces a full transpilation even when sources, references, and outputs are byte-identical to the previous run. Note: orphan pruning reconciles against the cache manifest, so with --noCache there is no prior manifest and stale files are NOT pruned — pair it with --clean for a guaranteed clean output tree.</param>
    /// <param name="watch">Stay running and re-transpile every time a .cs / .csproj / .props / .targets file under the project directory changes. Combine with the incremental cache (default) for instant re-runs when nothing actually changed.</param>
    /// <param name="asset">Static asset to copy into the output directory alongside generated files. Repeat the flag for multiple assets. Each value is either an absolute path or an `absolutePath=relativeDestination` pair where the destination is interpreted relative to --output (no rooted paths, no `..` segments). When the destination is omitted, the asset's path relative to the project directory is mirrored under the output tree. Wired from `&lt;MetanoAsset Include="..." OutputPath="..." /&gt;` by the MSBuild target.</param>
    /// <param name="warnAsError">Treat every Metano warning as an error, except the codes in --warnings-not-as-errors. Wired from MSBuild's `TreatWarningsAsErrors` by the build target. A run that reports an error writes no up-to-date stamp, so the next build runs the transpile again.</param>
    /// <param name="warningsAsErrors">Metano codes treated as errors even without --warn-as-error, separated by commas, semicolons or white space (e.g. `MS0001,MS0003`); other codes are ignored. Wired from MSBuild's `WarningsAsErrors`.</param>
    /// <param name="warningsNotAsErrors">Metano codes that stay warnings under --warn-as-error; wins over --warnings-as-errors. Wired from MSBuild's `WarningsNotAsErrors`.</param>
    /// <param name="noWarn">Metano codes whose warnings are suppressed; wins over every escalation. Wired from MSBuild's `NoWarn`.</param>
    /// <param name="property">MSBuild global property as Name=Value. Repeat for multiple properties; otherwise project defaults apply.</param>
    [Command("")]
    public async Task Transpile(
        string project,
        string output,
        bool time = false,
        bool clean = false,
        string? packageRoot = null,
        string dist = "./dist",
        string? srcRoot = null,
        string? importAlias = null,
        string? sourceCondition = null,
        bool skipPackageJson = false,
        bool namespaceBarrels = false,
        bool stripInterfacePrefix = false,
        UsingLowering usingLowering = UsingLowering.Native,
        string? filePrefix = null,
        bool dryRun = false,
        bool noCache = false,
        bool watch = false,
        bool warnAsError = false,
        string? warningsAsErrors = null,
        string? warningsNotAsErrors = null,
        string? noWarn = null,
        string[]? asset = null,
        string[]? property = null
    )
    {
        if (!SourceCondition.TryFrom(sourceCondition, out var sourceConditionName, out var invalid))
        {
            ReportDiagnostics([invalid!]);
            Environment.Exit(1);

            return;
        }

        var target = new TypeScriptTarget
        {
            NamespaceBarrels = namespaceBarrels,
            StripInterfacePrefix = stripInterfacePrefix,
            ImportAlias = importAlias,
            UsingLowering = usingLowering,
        };

        var policy = DiagnosticPolicy.FromCommandLine(
            warnAsError,
            warningsAsErrors,
            warningsNotAsErrors,
            noWarn
        );

        var options = new TranspileOptions(
            ProjectPath: project,
            OutputDir: output,
            ShowTimings: time,
            Clean: clean,
            FilePrefix: filePrefix,
            DryRun: dryRun,
            NoCache: noCache,
            Assets: AssetFlagParser.Parse(asset),
            DiagnosticPolicy: policy,
            Properties: MsBuildPropertyParser.Parse(property)
        );

        async Task RunOnce()
        {
            var result = await TranspilerHost.RunAsync(options, target);

            var outputDir = Path.GetFullPath(output);

            // #789: before the success check, since a failed run can leave caches behind.
            if (!dryRun && !TryIgnoreBuildState(outputDir))
            {
                ExitUnlessWatching();

                return;
            }

            if (!result.Success)
            {
                ExitUnlessWatching();

                return;
            }

            // Target-specific post-emit: write/merge the consumer's package.json so the
            // generated barrels are exposed via subpath imports/exports.
            // Dry-run skips the disk write to keep "no files modified" honest.
            if (!skipPackageJson && !dryRun)
                UpdatePackageJson(outputDir);
        }

        // Fails the run rather than leave absolute paths publishable. Without the stamp,
        // the next incremental MSBuild build re-runs the target and tries again.
        bool TryIgnoreBuildState(string outputDir)
        {
            try
            {
                BuildStateExclusion.AddToOutputIgnoreFiles(outputDir);

                return true;
            }
            catch (Exception exception)
                when (exception is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine(
                    $"Metano : error : could not ignore the build state in '{outputDir}': {exception.Message}"
                );

                TranspilerHost.DeleteStamp(outputDir);

                return false;
            }
        }

        void UpdatePackageJson(string outputDir)
        {
            var packageRootResolution = PackageRootResolver.Resolve(
                outputDir,
                project,
                packageRoot,
                target.LastPackageManifestInputs.PackageName
            );

            var reconciliation = PackageJsonReconciler.Reconcile(
                target.LastPackageManifestInputs,
                packageRootResolution,
                outputDir,
                dist,
                srcRoot,
                importAlias,
                sourceConditionName
            );

            var reconciliationDiagnostics = policy.Apply(reconciliation.Diagnostics);

            ReportDiagnostics(reconciliationDiagnostics);

            if (
                reconciliationDiagnostics.Any(diagnostic =>
                    diagnostic.Severity == MetanoDiagnosticSeverity.Error
                )
            )
            {
                // Without the stamp, the next incremental MSBuild build re-runs the
                // target and reports the error again instead of skipping it.
                TranspilerHost.DeleteStamp(outputDir);
                ExitUnlessWatching();

                return;
            }

            TranspilerHost.AppendReplayLines(outputDir, reconciliationDiagnostics);

            if (reconciliation.WasWritten)
                Console.WriteLine($"  Updated: {reconciliation.PackageJsonPath}");
        }

        void ExitUnlessWatching()
        {
            if (!watch)
                Environment.Exit(1);
        }

        if (watch)
        {
            using var cts = new CancellationTokenSource();
            ConsoleCancelEventHandler handler = (_, e) =>
            {
                e.Cancel = true;
                cts.Cancel();
            };
            Console.CancelKeyPress += handler;
            try
            {
                await WatchHost.RunAsync(project, RunOnce, cts.Token);
            }
            finally
            {
                Console.CancelKeyPress -= handler;
            }
            return;
        }

        await RunOnce();
    }

    private static void ReportDiagnostics(IEnumerable<MetanoDiagnostic> diagnostics)
    {
        foreach (var diagnostic in diagnostics)
        {
            var writer =
                diagnostic.Severity == MetanoDiagnosticSeverity.Error ? Console.Error : Console.Out;

            writer.WriteLine(diagnostic.Format());
        }
    }
}
