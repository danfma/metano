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

    public static string ImplicitInstanceReceivers() => new LocalFunctionBag().Run();

    public static string SwitchSectionHoisting() => SwitchSectionHoistingCore(1);

    private static string SwitchSectionHoistingCore(int key)
    {
        switch (key)
        {
            case 1:
                return Read().ToString();
            case 2:
                static int Read() => 7;
                return "unused";
            default:
                return "missing";
        }
    }

    public static string SwitchSectionLexicalThis() =>
        new LocalFunctionCounter().SwitchRun(1).ToString();

    public static string ForeignInstanceReceivers()
    {
        string? text = "abc";
        int Read() => (text?.Length ?? 0) + (text is { Length: > 0 } ? 1 : 0);
        var result = Read();

        return result.ToString();
    }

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

    public int SwitchRun(int key)
    {
        switch (key)
        {
            case 1:
                int Read() => Count;
                return Read();
            case 2:
                return -1;
            default:
                return -1;
        }
    }
}

public class LocalFunctionBag
{
    private List<int> _items = new();
    public int Count = 12;

    public string Prop => "abcd";

    public string Run()
    {
        void Add(int value) => _items.Add(value);
        int Read() => Prop.Length + Count.ToString().Length;
        int Outer() => Read();
        Add(3);

        return _items.Count + ":" + Outer();
    }
}
