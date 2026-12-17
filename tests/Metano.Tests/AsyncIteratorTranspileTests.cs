using Metano.Compiler.Diagnostics;
using Metano.Tests.Support;

namespace Metano.Tests;

/// <summary>
/// <c>async</c> iterators (<c>async IAsyncEnumerable&lt;T&gt;</c> /
/// <c>IAsyncEnumerator&lt;T&gt;</c> with <c>yield</c>) are emitted as
/// <c>async *</c> and consumed with <c>for await</c> (#625). Each program
/// type-checks under <c>tsgo --strict</c> and runs under Bun.
/// </summary>
public class AsyncIteratorTranspileTests
{
    private const string Prelude = """
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using System.Runtime.CompilerServices;
        using System.Threading;
        using System.Threading.Tasks;
        using Metano.Annotations;

        [assembly: TranspileAssembly]

        """;

    [Test]
    public async Task StaticAsyncIterators_AreAsyncGenerators()
    {
        var files = Transpile(
            """
            public static class Streams
            {
                public static async IAsyncEnumerable<int> Numbers(int count)
                {
                    for (var i = 0; i < count; i++)
                        yield return await Task.FromResult(i);

                    if (count > 2)
                        yield break;

                    yield return 99;
                }

                public static async IAsyncEnumerator<string> Cursor()
                {
                    await Task.CompletedTask;
                    yield return "a";
                }

                public static async IAsyncEnumerable<int> Nothing()
                {
                    await Task.CompletedTask;
                    yield break;
                }

                public static IAsyncEnumerable<int> Forwarded() => Numbers(3);
            }

            public static class Demo
            {
                public static async Task<string> Run()
                {
                    var seen = new List<int>();

                    await foreach (var x in Streams.Numbers(3))
                        seen.Add(x);

                    await foreach (var x in Streams.Numbers(1))
                        seen.Add(x);

                    await foreach (var x in Streams.Nothing())
                        seen.Add(x);

                    await foreach (var x in Streams.Forwarded())
                        seen.Add(x);

                    return string.Join(",", seen);
                }
            }
            """
        );

        await Assert.That(files["streams.ts"]).Contains("static async *numbers(");
        await Assert.That(files["streams.ts"]).Contains("AsyncGenerator<number>");
        await Assert.That(files["streams.ts"]).Contains("static async *cursor(");

        await Assert
            .That(files["streams.ts"])
            .Contains("static forwarded(): AsyncIterable<number>");

        await Assert.That(files["demo.ts"]).Contains("for await (const x of Streams.numbers(3))");

        await AssertRuns(
            files,
            """
            import { Demo } from "./demo.ts";
            import { Streams } from "./streams.ts";

            console.log(await Demo.run());
            const cursor = Streams.cursor();
            console.log((await cursor.next()).value);
            """,
            "0,1,2,0,99,0,1,2\na"
        );
    }

    [Test]
    public async Task AwaitForeach_ConvertsDeconstructsAndJumps()
    {
        var files = Transpile(
            """
            public record Pair(int Left, int Right);

            public static class Demo
            {
                private static async IAsyncEnumerable<int> Count()
                {
                    await Task.CompletedTask;
                    yield return 1;
                    yield return 2;
                    yield return 3;
                    yield return 4;
                }

                private static async IAsyncEnumerable<Pair> Pairs()
                {
                    await Task.CompletedTask;
                    yield return new Pair(1, 2);
                    yield return new Pair(3, 4);
                }

                public static async Task<string> Run()
                {
                    long wide = 0;

                    await foreach (long x in Count())
                        wide += x;

                    var pairs = "";

                    await foreach (var (left, right) in Pairs())
                        pairs += left + "-" + right + ";";

                    var picked = "";

                    outer:
                    await foreach (var x in Count())
                    {
                        await foreach (var y in Count())
                        {
                            if (y == 2)
                                continue outer;

                            if (x == 3)
                                break outer;

                            picked += x + "" + y + " ";
                        }
                    }

                    return wide + " " + pairs + " " + picked;
                }
            }
            """
        );

        await Assert.That(files["demo.ts"]).Contains("outer: for await (const x of Demo.count())");

        await AssertRuns(
            files,
            """
            import { Demo } from "./demo.ts";

            console.log((await Demo.run()).trim());
            """,
            "10 1-2;3-4; 11 21"
        );
    }

    [Test]
    public async Task EarlyExit_RunsTheFinallyBlocksOfTheIterator()
    {
        var files = Transpile(
            """
            public class Log
            {
                public string Text = "";

                public async IAsyncEnumerable<int> Items()
                {
                    try
                    {
                        for (var i = 0; i < 5; i++)
                        {
                            Text += "[" + i + "]";
                            yield return await Task.FromResult(i);
                        }
                    }
                    finally
                    {
                        Text += " closed";
                    }
                }
            }

            public static class Demo
            {
                public static async Task<string> Run()
                {
                    var log = new Log();

                    await foreach (var x in log.Items())
                    {
                        if (x == 1)
                            break;
                    }

                    return log.Text;
                }
            }
            """
        );

        await Assert.That(files["log.ts"]).Contains("async *items()");

        await AssertRuns(
            files,
            """
            import { Demo } from "./demo.ts";

            console.log(await Demo.run());
            """,
            "[0][1] closed"
        );
    }

    [Test]
    public async Task InstanceGenericAndVirtualIterators_AreAsyncGenerators()
    {
        var files = Transpile(
            """
            public abstract class Source
            {
                public abstract IAsyncEnumerable<int> Read();

                public virtual async IAsyncEnumerable<T> Echo<T>(T value)
                {
                    await Task.CompletedTask;
                    yield return value;
                }
            }

            public class Twice : Source
            {
                public override async IAsyncEnumerable<int> Read()
                {
                    await foreach (var x in Echo(7))
                        yield return x * 2;
                }

                public override async IAsyncEnumerable<T> Echo<T>(T value)
                {
                    await foreach (var x in base.Echo(value))
                        yield return x;

                    yield return value;
                }
            }

            public static class Demo
            {
                public static async Task<string> Run()
                {
                    Source source = new Twice();
                    var text = "";

                    await foreach (var x in source.Read())
                        text += x + ";";

                    return text;
                }
            }
            """
        );

        await Assert.That(files["twice.ts"]).Contains("override async *read()");
        await Assert.That(files["source.ts"]).Contains("abstract read(): AsyncIterable<number>");

        await AssertRuns(
            files,
            """
            import { Demo } from "./demo.ts";

            console.log(await Demo.run());
            """,
            "14;14;"
        );
    }

    [Test]
    public async Task LocalFunctionsExtensionsAndModuleFunctions_AreAsyncGenerators()
    {
        var files = Transpile(
            """
            public static class Extensions
            {
                public static async IAsyncEnumerable<int> Doubled(this IAsyncEnumerable<int> source)
                {
                    await foreach (var x in source)
                        yield return x * 2;
                }

                extension(int seed)
                {
                    public async IAsyncEnumerable<int> Upward()
                    {
                        await Task.CompletedTask;
                        yield return seed;
                        yield return seed + 1;
                    }
                }
            }

            [NoContainer]
            public static class Loose
            {
                public static async IAsyncEnumerable<string> Words()
                {
                    await Task.CompletedTask;
                    yield return "w";
                }
            }

            public static class Demo
            {
                public static async Task<string> Run()
                {
                    var text = "";

                    await foreach (var x in Early().Doubled())
                        text += x + ";";

                    async IAsyncEnumerable<int> Early()
                    {
                        await Task.CompletedTask;
                        yield return 5;
                    }

                    async IAsyncEnumerable<int> Late()
                    {
                        await foreach (var x in 3.Upward())
                            yield return x;
                    }

                    await foreach (var x in Late())
                        text += x + ";";

                    await foreach (var word in Loose.Words())
                        text += word;

                    return text;
                }
            }
            """
        );

        await Assert.That(files["extensions.ts"]).Contains("export async function* doubled(");
        await Assert.That(files["extensions.ts"]).Contains("export async function* upward(");
        await Assert.That(files["loose.ts"]).Contains("export async function* words(");
        await Assert.That(files["demo.ts"]).Contains("async function* early()");
        await Assert.That(files["demo.ts"]).Contains("async function* late()");

        await AssertRuns(
            files,
            """
            import { Demo } from "./demo.ts";

            console.log(await Demo.run());
            """,
            "10;3;4;w"
        );
    }

    [Test]
    public async Task PlainObjectAndBrandedIterators_AreAsyncGenerators()
    {
        var files = Transpile(
            """
            [PlainObject]
            public record Parcel(int Size)
            {
                public async IAsyncEnumerable<int> Items()
                {
                    await Task.CompletedTask;
                    yield return Size;
                }
            }

            [Branded]
            public readonly record struct Count(int Value)
            {
                public static async IAsyncEnumerable<int> Upto(int n)
                {
                    await Task.CompletedTask;

                    for (var i = 0; i < n; i++)
                        yield return i;
                }
            }

            public static class Demo
            {
                public static async Task<string> Run()
                {
                    var text = "";

                    await foreach (var x in new Parcel(6).Items())
                        text += x + ";";

                    await foreach (var x in Count.Upto(2))
                        text += x + ";";

                    return text;
                }
            }
            """
        );

        await Assert.That(files["parcel.ts"]).Contains("export async function* items(");
        await Assert.That(files["count.ts"]).Contains("async function* Count$upto(");

        await AssertRuns(
            files,
            """
            import { Demo } from "./demo.ts";

            console.log(await Demo.run());
            """,
            "6;0;1;"
        );
    }

    [Test]
    public async Task OverloadedAsyncIterators_DispatchWithoutWrappingThemInAPromise()
    {
        var files = Transpile(
            """
            public class Walker
            {
                public async IAsyncEnumerable<int> Walk(int n)
                {
                    await Task.CompletedTask;
                    yield return n;
                }

                public async IAsyncEnumerable<string> Walk(string s)
                {
                    await Task.CompletedTask;
                    yield return s;
                }

                public static async IAsyncEnumerable<int> Get(int n)
                {
                    await Task.CompletedTask;
                    yield return n;
                }

                public static async Task<int> Get(string s) => await Task.FromResult(s.Length);
            }

            [NoContainer]
            public static class Spans
            {
                public static async IAsyncEnumerable<int> Span(int n)
                {
                    await Task.CompletedTask;
                    yield return n;
                }

                public static async IAsyncEnumerable<string> Span(string s)
                {
                    await Task.CompletedTask;
                    yield return s;
                }
            }

            public static class Demo
            {
                public static async Task<string> Run()
                {
                    var text = "";
                    var walker = new Walker();

                    await foreach (var x in walker.Walk(1))
                        text += x + ";";

                    await foreach (var x in walker.Walk("a"))
                        text += x + ";";

                    await foreach (var x in Walker.Get(2))
                        text += x + ";";

                    text += await Walker.Get("four") + ";";

                    await foreach (var x in Spans.Span(3))
                        text += x + ";";

                    await foreach (var x in Spans.Span("s"))
                        text += x + ";";

                    return text;
                }
            }
            """
        );

        await Assert.That(files["walker.ts"]).Contains("async *walkN(n: number)");
        await Assert.That(files["walker.ts"]).Contains("async *walkS(s: string)");
        await Assert.That(files["walker.ts"]).DoesNotContain("async walk(");
        await Assert.That(files["walker.ts"]).DoesNotContain("async *walk(");
        await Assert.That(files["walker.ts"]).DoesNotContain("static async get(");
        await Assert.That(files["walker.ts"]).Contains("static get(...args: unknown[])");
        await Assert.That(files["spans.ts"]).Contains("export async function* spanN(");
        await Assert.That(files["spans.ts"]).DoesNotContain("async function span(");

        await AssertRuns(
            files,
            """
            import { Demo } from "./demo.ts";

            console.log(await Demo.run());
            """,
            "1;a;2;4;3;s;"
        );
    }

    [Test]
    public async Task ConstructedRootDispatcher_DelegatesAsyncBodiesToMembers()
    {
        var files = Transpile(
            """
            public interface IConv<T>
            {
                IAsyncEnumerable<T> Conv(T x);

                Task<int> Conv(T x, int times);
            }

            public class Converter : IConv<int>, IConv<string>
            {
                public async IAsyncEnumerable<int> Conv(int x)
                {
                    await Task.CompletedTask;
                    yield return x + 1;
                }

                public async Task<int> Conv(int x, int times) => await Task.FromResult(x * times);

                public async IAsyncEnumerable<string> Conv(string x)
                {
                    await Task.CompletedTask;
                    yield return x;
                }

                public async Task<int> Conv(string x, int times) =>
                    await Task.FromResult(x.Length * times);
            }

            public interface IEcho<T>
            {
                T Echo(T value);

                int Echo(T value, int times);
            }

            public class Echoer : IEcho<Task<int>>, IEcho<int>
            {
                public async Task<int> Echo(Task<int> value) => await value + 1;

                public int Echo(int value) => value;

                public int Echo(Task<int> value, int times) => times;

                public int Echo(int value, int times) => value * times;
            }

            public static class Demo
            {
                public static async Task<string> Run()
                {
                    IConv<int> numbers = new Converter();
                    IConv<string> texts = new Converter();
                    var text = "";

                    await foreach (var x in numbers.Conv(1))
                        text += x + ";";

                    await foreach (var x in texts.Conv("t"))
                        text += x + ";";

                    text += await numbers.Conv(3, 2) + ";";
                    text += await texts.Conv("ab", 3) + ";";

                    IEcho<Task<int>> later = new Echoer();
                    IEcho<int> now = new Echoer();
                    text += await later.Echo(Task.FromResult(4)) + ";" + now.Echo(3);

                    return text;
                }
            }
            """
        );

        await Assert.That(files["converter.ts"]).Contains("private async *convX$iterator");
        await Assert.That(files["echoer.ts"]).Contains("private async echoValue$async");

        await AssertRuns(
            files,
            """
            import { Demo } from "./demo.ts";

            console.log(await Demo.run());
            """,
            "2;t;6;6;5;3"
        );
    }

    [Test]
    public async Task AsyncEnumerableClass_GetsTheAsyncIteratorProtocol()
    {
        var files = Transpile(
            """
            public interface ITicks : IAsyncEnumerable<int> { }

            public class Ticks : ITicks
            {
                public async IAsyncEnumerator<int> GetAsyncEnumerator(
                    CancellationToken cancellationToken = default
                )
                {
                    await Task.CompletedTask;
                    yield return 1;
                    yield return 2;
                }
            }

            public class Wrapper : IAsyncEnumerable<int>
            {
                private readonly IAsyncEnumerable<int> _inner = new Ticks();

                public IAsyncEnumerator<int> GetAsyncEnumerator(
                    CancellationToken cancellationToken = default
                ) => _inner.GetAsyncEnumerator(cancellationToken);
            }

            public static class Demo
            {
                private static async IAsyncEnumerable<int> Cancellable(
                    [EnumeratorCancellation] CancellationToken cancellationToken = default
                )
                {
                    await Task.CompletedTask;
                    yield return 3;
                }

                public static async Task<string> Run()
                {
                    ITicks ticks = new Ticks();
                    var text = "";

                    await foreach (var x in ticks)
                        text += x + ";";

                    await foreach (var x in new Wrapper().ConfigureAwait(false))
                        text += x + ";";

                    await foreach (var x in Cancellable())
                        text += x + ";";

                    await foreach (var x in Cancellable(CancellationToken.None))
                        text += x + ";";

                    await foreach (var x in Cancellable(default(CancellationToken)))
                        text += x + ";";

                    await foreach (var x in Cancellable(new CancellationToken()))
                        text += x + ";";

                    await foreach (
                        var x in TaskAsyncEnumerableExtensions.ConfigureAwait(new Wrapper(), false)
                    )
                        text += x + ";";

                    return text;
                }
            }
            """
        );

        await Assert
            .That(files["ticks.ts"])
            .Contains("[Symbol.asyncIterator](): AsyncIterator<number>");

        await Assert.That(files["ticks.ts"]).Contains("async *getAsyncEnumerator(");
        await Assert.That(files["i-ticks.ts"]).Contains("extends AsyncIterable<number>");
        await Assert.That(files["demo.ts"]).DoesNotContain("configureAwait");
        await Assert.That(files["demo.ts"]).DoesNotContain("TaskAsyncEnumerableExtensions");

        await AssertRuns(
            files,
            """
            import { Demo } from "./demo.ts";

            console.log(await Demo.run());
            """,
            "1;2;1;2;3;3;3;3;1;2;"
        );
    }

    [Test]
    [Arguments("await foreach (var x in source.WithCancellation(default)) { }", "WithCancellation")]
    [Arguments(
        "var e = source.GetAsyncEnumerator(); while (await e.MoveNextAsync()) { }",
        "MoveNextAsync"
    )]
    [Arguments("var e = source.GetAsyncEnumerator(); var x = e.Current;", "Current")]
    [Arguments("await foreach (var x in new Duck()) { }", "GetAsyncEnumerator")]
    [Arguments(
        "default(CancellationToken).ThrowIfCancellationRequested();",
        "ThrowIfCancellationRequested"
    )]
    [Arguments("foreach (var x in source.ToBlockingEnumerable()) { }", "ToBlockingEnumerable")]
    [Arguments(
        "await foreach (var x in source.ConfigureAwait(false).WithCancellation(default)) { }",
        "ConfiguredCancelableAsyncEnumerable.WithCancellation"
    )]
    [Arguments(
        "var e = source.ConfigureAwait(false).GetAsyncEnumerator();",
        "ConfiguredCancelableAsyncEnumerable.GetAsyncEnumerator"
    )]
    [Arguments(
        "var e = source.GetAsyncEnumerator(); await e.DisposeAsync();",
        "IAsyncEnumerator.DisposeAsync"
    )]
    [Arguments("var token = new CancellationToken(true);", "new CancellationToken(canceled)")]
    [Arguments("var cancellation = new CancellationTokenSource();", "new CancellationTokenSource")]
    [Arguments(
        "await foreach (var x in source.ConfigureAwait(DateTime.Now.Second > 0)) { }",
        "'ConfigureAwait' with a computed argument"
    )]
    [Arguments("var total = await source.CountAsync();", "AsyncEnumerable")]
    public async Task UnsupportedAsyncStreamUse_IsReported(string statement, string expected)
    {
        var diagnostics = DiagnosticsOf(
            $$"""
            public class Duck
            {
                public IAsyncEnumerator<int> GetAsyncEnumerator() => null!;
            }

            public static class Demo
            {
                public static async Task Run(IAsyncEnumerable<int> source)
                {
                    {{statement}}
                }
            }
            """
        );

        await Assert
            .That(
                diagnostics.Any(diagnostic =>
                    diagnostic.Code == DiagnosticCodes.UnsupportedFeature
                    && diagnostic.Message.Contains(expected)
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task HandWrittenAsyncEnumerator_IsReportedAndNotDeclaredAnAsyncIterator()
    {
        var source =
            Prelude
            + """
                public interface ICursor : IAsyncEnumerator<int> { }

                public class Cursor : ICursor
                {
                    public int Current => 1;

                    public async ValueTask<bool> MoveNextAsync() => await Task.FromResult(false);

                    public async ValueTask DisposeAsync() => await Task.CompletedTask;
                }
                """;

        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(source);

        await Assert.That(files["cursor.ts"]).Contains("export class Cursor implements ICursor {");
        await Assert.That(files["cursor.ts"]).DoesNotContain("AsyncIterator<");
        await Assert.That(files["i-cursor.ts"]).DoesNotContain("AsyncIterator<");

        await AssertTypeChecks(files);

        await Assert
            .That(
                diagnostics.Count(diagnostic =>
                    diagnostic.Code == DiagnosticCodes.UnsupportedFeature
                    && diagnostic.Message.Contains("'Cursor' implements IAsyncEnumerator")
                )
            )
            .IsEqualTo(1);
    }

    [Test]
    public async Task SupportedAsyncStreams_ReportNothing()
    {
        var diagnostics = DiagnosticsOf(
            """
            public static class Demo
            {
                public static async IAsyncEnumerable<int> Twice(
                    IAsyncEnumerable<int> source,
                    [EnumeratorCancellation] CancellationToken cancellationToken = default
                )
                {
                    await foreach (var x in source.ConfigureAwait(false))
                        yield return x * 2;
                }

                public static IAsyncEnumerable<int> Again(IAsyncEnumerable<int> source) =>
                    Twice(source, CancellationToken.None);
            }
            """
        );

        await Assert.That(diagnostics).IsEmpty();
    }

    [Test]
    public async Task SyncAndAsyncSequenceOverloads_DispatchByTheIterationProtocol()
    {
        var files = Transpile(
            """
            public static class Kinds
            {
                public static string Of(IEnumerable<int> source) => "sync";

                public static string Of(IAsyncEnumerable<int> source) => "async";

                public static string Of(int n) => "number";
            }

            public static class Demo
            {
                private static async IAsyncEnumerable<int> Numbers()
                {
                    await Task.CompletedTask;
                    yield return 1;
                }

                public static string Run() =>
                    Kinds.Of(new List<int>()) + ";" + Kinds.Of(Numbers()) + ";" + Kinds.Of(1);
            }
            """
        );

        await AssertRuns(
            files,
            """
            import { Demo } from "./demo.ts";

            console.log(Demo.run());
            """,
            "sync;async;number"
        );
    }

    private static Dictionary<string, string> Transpile(string source) =>
        TranspileHelper.Transpile(Prelude + source);

    private static IReadOnlyList<MetanoDiagnostic> DiagnosticsOf(string source) =>
        [.. TranspileHelper.TranspileWithDiagnostics(Prelude + source).Diagnostics];

    private static async Task AssertRuns(
        IReadOnlyDictionary<string, string> files,
        string driver,
        string expected
    )
    {
        await AssertTypeChecks(files);

        var output = await BunTestRunner.Run(files, driver);

        await Assert.That(output).IsEqualTo(expected);
    }

    private static async Task AssertTypeChecks(IReadOnlyDictionary<string, string> files)
    {
        var check = await StrictTypeCheck.Run(new Dictionary<string, string>(), files);

        await Assert.That(check.Output).IsEmpty();
        await Assert.That(check.ExitCode).IsEqualTo(0);
    }
}
