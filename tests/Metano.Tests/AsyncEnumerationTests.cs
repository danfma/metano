using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// The Dart target keeps <c>await foreach</c> asynchronous (<c>await for</c>
/// over a <c>Stream</c>) and reports what it does not lower: the
/// <c>yield</c>s of an iterator and a class that implements
/// <c>IAsyncEnumerable</c> (#625). The TypeScript lowering is covered by
/// <see cref="AsyncIteratorTranspileTests"/>.
/// </summary>
public class AsyncEnumerationTests
{
    private const string Source = """
        using System.Collections.Generic;
        using System.Threading.Tasks;

        [assembly: TranspileAssembly]

        public static class Streams
        {
            public static async IAsyncEnumerable<int> Numbers()
            {
                await Task.CompletedTask;
                yield return 1;
                yield break;
            }

            public static async Task<int> Sum(IAsyncEnumerable<int> source)
            {
                var total = 0;
                await foreach (var x in source)
                    total += x;
                return total;
            }
        }
        """;

    [Test]
    public async Task Dart_AwaitForeach_LowersToAwaitForOverAStream()
    {
        var (files, _) = DartTranspileHelper.Transpile(Source);
        var output = string.Concat(files.Values);

        await Assert.That(output).Contains("await for (var x in source) {");
        await Assert.That(output).Contains("Stream<int> source");
    }

    [Test]
    public async Task Dart_AsyncIterator_ReportsItsYieldsAsUnsupported()
    {
        var (_, diagnostics) = DartTranspileHelper.Transpile(Source);

        await Assert
            .That(
                diagnostics.Count(diagnostic =>
                    diagnostic.Code == DiagnosticCodes.UnsupportedFeature
                    && diagnostic.Message.Contains("yield")
                )
            )
            .IsEqualTo(2);
    }

    [Test]
    public async Task Dart_ConfiguredStream_IsAwaitedWithoutTheConfiguration()
    {
        var (files, _) = DartTranspileHelper.Transpile(
            """
            using System.Collections.Generic;
            using System.Threading.Tasks;

            [assembly: TranspileAssembly]

            public static class Streams
            {
                public static async Task Drain(IAsyncEnumerable<int> source)
                {
                    await foreach (var x in source.ConfigureAwait(false)) { }

                    await foreach (
                        var y in TaskAsyncEnumerableExtensions.ConfigureAwait(source, false)
                    ) { }
                }
            }
            """
        );

        var output = string.Concat(files.Values);

        await Assert.That(output).Contains("await for (var x in source) {");
        await Assert.That(output).Contains("await for (var y in source) {");
        await Assert.That(output).DoesNotContain("configureAwait");
    }

    [Test]
    public async Task Dart_DefaultCancellationToken_IsStillReported()
    {
        var (_, diagnostics) = DartTranspileHelper.Transpile(
            """
            using System.Threading;

            [assembly: TranspileAssembly]

            public static class Streams
            {
                public static void Start(CancellationToken token = default) { }
            }
            """
        );

        await Assert
            .That(
                diagnostics.Any(diagnostic =>
                    diagnostic.Code == DiagnosticCodes.UnsupportedFeature
                    && diagnostic.Message.Contains("default(System.Threading.CancellationToken)")
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task Dart_AsyncEnumerableImplementation_IsReported()
    {
        var (_, diagnostics) = DartTranspileHelper.Transpile(
            """
            using System.Collections.Generic;
            using System.Threading;

            [assembly: TranspileAssembly]

            public class Ticks : IAsyncEnumerable<int>
            {
                public IAsyncEnumerator<int> GetAsyncEnumerator(CancellationToken token = default) =>
                    null!;
            }
            """
        );

        await Assert
            .That(
                diagnostics.Count(diagnostic =>
                    diagnostic.Code == DiagnosticCodes.UnsupportedFeature
                    && diagnostic.Message.Contains("'Ticks' implements IAsyncEnumerable")
                )
            )
            .IsEqualTo(1);
    }
}
