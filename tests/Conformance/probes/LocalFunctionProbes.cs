namespace Conformance;

public static class LocalFunctionProbes
{
    public static string HoistedRecursiveGeneric()
    {
        var answer = Sum(4);

        T Id<T>(T value) => value;
        static int Double(int value) => value * 2;
        int Sum(int value) => value == 0 ? 0 : Double(Id<int>(value)) + Sum(value - 1);

        return answer.ToString();
    }

    public static string CapturedMutableLocal()
    {
        var count = 1;
        int Next() => ++count;
        Func<int> next = Next;
        var first = next();
        count = 10;

        return first + ":" + next() + ":" + count;
    }

    public static string LocalIterator()
    {
        var offset = 2;
        IEnumerable<int> Values()
        {
            yield return offset;
            yield return offset + 1;
        }

        var values = Values();
        offset = 5;
        var total = 0;

        foreach (var value in values)
            total += value;

        return total.ToString();
    }

    public static async Task<string> LocalAsync()
    {
        var count = 1;
        async Task<int> Read()
        {
            await Task.CompletedTask;
            return ++count;
        }

        return (await Read()) + ":" + count;
    }

    public static string LexicalThis() => new LocalFunctionCounter().Run();

    public static string OutAndDefaults()
    {
        static bool Read(out int value, int input = 4)
        {
            value = input * 2;
            return true;
        }

        return Read(out var result) + ":" + result;
    }
}

public class LocalFunctionCounter
{
    public int Count = 2;

    public string Run()
    {
        int Read(int offset) => this.Count + offset;
        var first = Read(3);
        Count = 8;

        return first + ":" + Read(3);
    }
}
