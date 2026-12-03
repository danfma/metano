using System.Diagnostics;

namespace Metano.Tests.Support;

/// <summary>Runs generated TypeScript and a driver against the runtime sources,
/// with a bounded process lifetime and scratch-directory cleanup.</summary>
internal static class BunTestRunner
{
    public static Task<string> Run(string probes, string driver) =>
        Run(new Dictionary<string, string> { ["probes.ts"] = probes }, driver);

    public static async Task<string> Run(IReadOnlyDictionary<string, string> files, string driver)
    {
        var root = Directory.CreateTempSubdirectory("metano-bun-").FullName;

        try
        {
            TreeShaking.StrictTypeCheck.WriteFiles(root, files);
            File.WriteAllText(Path.Combine(root, "driver.ts"), driver);
            Directory.CreateDirectory(Path.Combine(root, "node_modules"));

            Directory.CreateSymbolicLink(
                Path.Combine(root, "node_modules", "metano-runtime"),
                Path.Combine(TranspileHelper.RepositoryRoot(), "targets", "js", "metano-runtime")
            );

            var start = new ProcessStartInfo("bun", ["--conditions", "source", "driver.ts"])
            {
                WorkingDirectory = root,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            using var process = Process.Start(start)
                ?? throw new InvalidOperationException("bun did not start");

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

                throw new TimeoutException("Bun did not exit within 60 seconds.");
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
