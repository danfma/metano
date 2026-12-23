using System.Diagnostics;

namespace Metano.Tests.Support;

/// <summary>Runs generated TypeScript and a driver against the runtime sources,
/// with a bounded process lifetime and scratch-directory cleanup.</summary>
internal static class BunTestRunner
{
    private const string NodeRegister = """
        import { register } from "node:module";
        register("./hooks.mjs", import.meta.url);
        """;

    // Generated code imports "./x.js"; the scratch directory holds "./x.ts".
    private const string NodeHooks = """
        import { existsSync } from "node:fs";
        import { fileURLToPath } from "node:url";
        export async function resolve(specifier, context, next) {
          if (specifier.startsWith(".") && specifier.endsWith(".js") && context.parentURL) {
            const source = new URL(specifier.replace(/\.js$/, ".ts"), context.parentURL);
            if (existsSync(fileURLToPath(source))) return next(source.href, context);
          }
          return next(specifier, context);
        }
        """;

    public static Task<string> Run(string probes, string driver) =>
        Run(new Dictionary<string, string> { ["probes.ts"] = probes }, driver);

    public static Task<string> Run(IReadOnlyDictionary<string, string> files, string driver) =>
        Run(files, driver, libraryPackage: null, library: null);

    /// <summary>
    /// Runs <paramref name="files"/> and <paramref name="driver"/> with the files of a
    /// referenced <c>[EmitPackage]</c> library resolvable as the package
    /// <paramref name="libraryPackage"/> (<c>acme-lib/lib</c> is the library's <c>lib/index.ts</c>).
    /// </summary>
    public static Task<string> Run(
        IReadOnlyDictionary<string, string> files,
        string driver,
        string? libraryPackage,
        IReadOnlyDictionary<string, string>? library
    ) =>
        libraryPackage is not null && library is not null
            ? Run(files, driver, [(libraryPackage, library)])
            : Run(files, driver, []);

    /// <summary>
    /// Runs <paramref name="files"/> and <paramref name="driver"/> with each package in
    /// <paramref name="libraries"/> resolvable under <c>node_modules/&lt;Package&gt;</c>.
    /// </summary>
    public static Task<string> Run(
        IReadOnlyDictionary<string, string> files,
        string driver,
        params (string Package, IReadOnlyDictionary<string, string> Files)[] libraries
    ) => Execute("bun", ["--conditions", "source", "driver.ts"], files, driver, libraries);

    /// <summary>
    /// Runs <paramref name="files"/> and <paramref name="driver"/> under Node, which, unlike
    /// Bun, throws where a module reads a class before its definition ran.
    /// </summary>
    public static Task<string> RunUnderNode(
        IReadOnlyDictionary<string, string> files,
        string driver
    ) =>
        Execute(
            "node",
            [
                "--no-warnings",
                "--experimental-transform-types",
                "--conditions=source",
                "--import",
                "./node-loader/register.mjs",
                "driver.ts",
            ],
            new Dictionary<string, string>(files)
            {
                ["node-loader/register.mjs"] = NodeRegister,
                ["node-loader/hooks.mjs"] = NodeHooks,
            },
            driver,
            []
        );

    private static async Task<string> Execute(
        string runtime,
        string[] arguments,
        IReadOnlyDictionary<string, string> files,
        string driver,
        (string Package, IReadOnlyDictionary<string, string> Files)[] libraries
    )
    {
        var root = Directory.CreateTempSubdirectory("metano-bun-").FullName;

        try
        {
            StrictTypeCheck.WriteFiles(root, files);
            File.WriteAllText(Path.Combine(root, "driver.ts"), driver);
            Directory.CreateDirectory(Path.Combine(root, "node_modules"));

            foreach (var (packageName, packageFiles) in libraries)
            {
                StrictTypeCheck.WriteFiles(
                    Path.Combine(root, "node_modules", packageName),
                    packageFiles
                );
            }

            Directory.CreateSymbolicLink(
                Path.Combine(root, "node_modules", "metano-runtime"),
                Path.Combine(TranspileHelper.RepositoryRoot(), "targets", "js", "metano-runtime")
            );

            var start = new ProcessStartInfo(runtime, arguments)
            {
                WorkingDirectory = root,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            using var process = Process.Start(start)
                ?? throw new InvalidOperationException($"{runtime} did not start");

            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));

            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();

                throw new TimeoutException($"{runtime} did not exit within 60 seconds.");
            }

            await Assert.That(await error).IsEmpty();
            await Assert.That(process.ExitCode).IsEqualTo(0);

            return (await output).Trim();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
