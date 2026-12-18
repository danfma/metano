using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// <c>Task.Delay</c> over an <c>int</c> or a <c>TimeSpan</c> lowers to the
/// runtime's delay, which accepts and rejects the values .NET does (#783).
/// The overloads that take a <c>CancellationToken</c> or a <c>TimeProvider</c>
/// stay unmapped (FR-120).
/// </summary>
public class TaskDelayTests
{
    private const string Source = """
        using System.Threading;

        [Transpile]
        public class Waiter
        {
            public async Task<string> Run()
            {
                await Task.Delay(0);
                await Task.Delay(1);
                await Task.Delay(TimeSpan.FromMilliseconds(1));

                return "done";
            }

            public Task Never() => Task.Delay(Timeout.Infinite);

            public Task NeverSpan() => Task.Delay(Timeout.InfiniteTimeSpan);

            public Task Wait(int milliseconds) => Task.Delay(milliseconds);

            public Task WaitSpan(double milliseconds) =>
                Task.Delay(TimeSpan.FromMilliseconds(milliseconds));
        }
        """;

    [Test]
    public async Task Delay_LowersToTheRuntimeDelay()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(Source);
        var output = files["waiter.ts"];

        await Assert.That(diagnostics).IsEmpty();
        await Assert.That(output).Contains("await taskDelay(0);");

        await Assert
            .That(output)
            .Contains("await taskDelayTimeSpan(timeSpanFromMilliseconds(1n));");

        await Assert.That(output).Contains("return taskDelay(-1);");
        await Assert.That(output).DoesNotContain("Task.");
        await Assert.That(output).DoesNotContain("Timeout.");
    }

    [Test]
    public async Task Delay_PassesTsgo()
    {
        var (exitCode, output) = await Support.StrictTypeCheck.Run(
            TranspileHelper.Transpile(Source),
            new Dictionary<string, string>()
        );

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    [Test]
    public async Task Delay_SettlesAndThrowsAsDotNet()
    {
        var output = await Support.BunTestRunner.Run(
            TranspileHelper.Transpile(Source),
            """
            import { Waiter } from "./waiter.ts";

            const waiter = new Waiter();

            const settles = (delayed: Promise<void>) =>
              Promise.race([
                delayed.then(() => "settled"),
                new Promise<string>((resolve) => setTimeout(() => resolve("pending"), 20)),
              ]);

            const failure = (run: () => unknown) => {
              try {
                run();

                return "none";
              } catch (error) {
                return `${(error as Error).name}: ${(error as Error).message}`;
              }
            };

            console.log(
              [
                `run=${await waiter.run()}`,
                `never=${await settles(waiter.never())}`,
                `neverSpan=${await settles(waiter.neverSpan())}`,
                `zero=${await settles(waiter.wait(0))}`,
                `negative=${failure(() => waiter.wait(-2))}`,
                `negativeSpan=${failure(() => waiter.waitSpan(-2))}`,
              ].join("\n"),
            );
            """
        );

        await Assert
            .That(output)
            .IsEqualTo(
                """
                run=done
                never=pending
                neverSpan=pending
                zero=settled
                negative=ArgumentOutOfRangeException: The value needs to be either -1 (signifying an infinite timeout), 0 or a positive integer. (Parameter 'millisecondsDelay')
                negativeSpan=ArgumentOutOfRangeException: The value needs to translate in milliseconds to -1 (signifying an infinite timeout), 0, or a positive integer less than or equal to the maximum allowed timer duration. (Parameter 'delay')
                """
            );
    }

    [Test]
    [Arguments("Task.Delay(1, token)")]
    [Arguments("Task.Delay(TimeSpan.Zero, token)")]
    [Arguments("Task.Delay(TimeSpan.Zero, TimeProvider.System)")]
    public async Task Delay_WithATokenOrATimeProvider_IsReported(string call)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            using System.Threading;

            [Transpile]
            public class Waiter
            {
                public Task Wait(CancellationToken token) => {{call}};
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .Contains(diagnostic => diagnostic.Message.Contains("Task.Delay"));
    }
}
