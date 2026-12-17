using System.Runtime.CompilerServices;

namespace Conformance;

/// <summary><c>async</c> iterators and <c>await foreach</c> (#625).</summary>
public class AsyncStreamSource
{
    public string Trace = "";

    public async IAsyncEnumerable<int> Numbers(int count)
    {
        try
        {
            for (var i = 0; i < count; i++)
            {
                Trace += "[" + i + "]";
                yield return await Task.FromResult(i);
            }
        }
        finally
        {
            Trace += " closed;";
        }
    }

    public static async IAsyncEnumerable<int> Get(int value)
    {
        await Task.CompletedTask;
        yield return value;
    }

    public static async Task<int> Get(string text) => await Task.FromResult(text.Length);

    public static int Get(bool flag) => flag ? 1 : 0;
}

public class AsyncStreamTicks : IAsyncEnumerable<int>
{
    public async IAsyncEnumerator<int> GetAsyncEnumerator(
        CancellationToken cancellationToken = default
    )
    {
        await Task.CompletedTask;
        yield return 7;
        yield return 8;
    }
}

public interface IAsyncStreamConv<T>
{
    IAsyncEnumerable<T> Flow(T seed);

    Task<string> Flow(T seed, int times);
}

/// <summary>One generic interface implemented twice: its dispatchers own the bodies.</summary>
public class AsyncStreamFountain : IAsyncStreamConv<int>, IAsyncStreamConv<string>
{
    public async IAsyncEnumerable<int> Flow(int seed)
    {
        await Task.CompletedTask;
        yield return seed;
    }

    public async Task<string> Flow(int seed, int times) =>
        await Task.FromResult("int " + seed * times);

    public async IAsyncEnumerable<string> Flow(string seed)
    {
        await Task.CompletedTask;
        yield return seed;
    }

    public async Task<string> Flow(string seed, int times) =>
        await Task.FromResult("text " + seed + times);
}

public static class AsyncStreamExtensions
{
    public static async IAsyncEnumerable<long> Widened(this IAsyncEnumerable<int> source)
    {
        await foreach (long value in source.ConfigureAwait(false))
            yield return value * 1000000000L;
    }
}

public static class AsyncStreamProbes
{
    public static async Task<string> EarlyExit()
    {
        var source = new AsyncStreamSource();
        var seen = "";

        await foreach (var x in source.Numbers(5))
        {
            if (x == 2)
                break;

            seen += x;
        }

        await foreach (var x in source.Numbers(0))
            seen += x;

        return seen + " " + source.Trace;
    }

    public static async Task<string> LazyAndOneStepAtATime()
    {
        var source = new AsyncStreamSource();
        var numbers = source.Numbers(2);
        var before = "'" + source.Trace + "'";

        await foreach (var x in numbers)
            source.Trace += "(" + x + ")";

        return before + " " + source.Trace;
    }

    public static async Task<string> Overloads()
    {
        var text = "";

        await foreach (var x in AsyncStreamSource.Get(4))
            text += x;

        text += "|" + await AsyncStreamSource.Get("four!");

        return text + "|" + (AsyncStreamSource.Get(true) + 1);
    }

    public static async Task<string> ProtocolClassAndExtension()
    {
        var text = "";

        await foreach (var x in new AsyncStreamTicks())
            text += x + ";";

        await foreach (var x in new AsyncStreamTicks().Widened())
            text += x + ";";

        return text;
    }

    public static async Task<string> MultiplyConstructed()
    {
        IAsyncStreamConv<int> numbers = new AsyncStreamFountain();
        IAsyncStreamConv<string> texts = new AsyncStreamFountain();
        var text = "";

        await foreach (var x in numbers.Flow(3))
            text += x + ";";

        await foreach (var x in texts.Flow("s"))
            text += x + ";";

        return text + await numbers.Flow(3, 4) + ";" + await texts.Flow("u", 2);
    }

    public static async Task<string> LocalIterator()
    {
        var total = 0;

        await foreach (var (left, right) in Pairs())
            total = total * 100 + left * 10 + right;

        return total.ToString();

        static async IAsyncEnumerable<(int, int)> Pairs()
        {
            await Task.CompletedTask;
            yield return (1, 2);
            yield return (3, 4);
        }
    }
}
