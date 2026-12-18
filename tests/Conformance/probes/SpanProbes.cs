namespace Conformance;

// Span<T> and ReadOnlySpan<T> in every type position, and params spans (#730): a span is the
// value it views, so it sees and makes the writes to its array, and a ReadOnlySpan<char> is
// the string it views.
public static class SpanProbes
{
    static int Sum(params ReadOnlySpan<int> xs)
    {
        var s = 0;

        foreach (var x in xs)
            s += x;

        return s;
    }

    static void Scale(params Span<int> xs)
    {
        for (var i = 0; i < xs.Length; i++)
            xs[i] *= 10;
    }

    static string Text(params ReadOnlySpan<char> cs) => cs.ToString();

    static ReadOnlySpan<int> View(int[] array) => array;

    public static string ParamsSum()
    {
        var array = new[] { 4, 5, 6 };

        return Sum(1, 2, 3)
            + ","
            + Sum(array)
            + ","
            + Sum([7, 8])
            + ","
            + Sum()
            + ","
            + Sum(View(array));
    }

    public static string WriteThrough()
    {
        var array = new[] { 1, 2, 3 };
        Span<int> view = array;
        ReadOnlySpan<int> readOnly = array;

        view[0] = 9;
        Scale(array);
        array[2] = 7;
        view.Fill(view[1] + 1);

        return string.Join(",", array)
            + "|"
            + readOnly[0]
            + "|"
            + view.Length
            + "|"
            + view.IsEmpty
            + "|"
            + Span<int>.Empty.IsEmpty;
    }

    public static string CopyIsDetached()
    {
        var array = new[] { 1, 2 };
        Span<int> view = array.AsSpan();
        var copy = view.ToArray();

        view[0] = 5;

        return copy[0] + "," + array[0] + "," + new Span<int>(array)[0];
    }

    public static string StackBuffer()
    {
        Span<int> zeros = stackalloc int[3];
        Span<int> values = stackalloc int[] { 1, 2, 3 };
        Span<char> chars = stackalloc char[2];

        zeros[1] = 4;
        chars[0] = 'o';
        chars[1] = 'k';

        return Sum(zeros) + "," + Sum(values) + "," + chars.ToString();
    }

    public static string Slice()
    {
        ReadOnlySpan<char> text = "metano";

        return text.Slice(2).ToString()
            + ","
            + text.Slice(1, 3).ToString()
            + ","
            + text[1..^1].ToString()
            + ","
            + "transpiler".AsSpan(5).ToString()
            + ","
            + "transpiler".AsSpan(0, 5).ToString();
    }

    public static string CharSpanStrings()
    {
        ReadOnlySpan<char> text = "  Hello, World  ";
        var trimmed = text.Trim();

        return trimmed.Length
            + "|"
            + trimmed[0]
            + "|"
            + trimmed.ToString()
            + "|"
            + trimmed.StartsWith("Hello")
            + "|"
            + trimmed.EndsWith('d')
            + "|"
            + trimmed.IndexOf(',')
            + "|"
            + trimmed.IndexOf("World")
            + "|"
            + trimmed.LastIndexOf('o')
            + "|"
            + trimmed.Contains('W')
            + "|"
            + trimmed.SequenceEqual("Hello, World")
            + "|"
            + trimmed.SequenceEqual("hello, world")
            + "|"
            + trimmed.Equals("HELLO, WORLD", StringComparison.OrdinalIgnoreCase)
            + "|"
            + trimmed.StartsWith("hello", StringComparison.OrdinalIgnoreCase)
            + "|"
            + trimmed.Trim('H').ToString()
            + "|"
            + text.TrimStart().ToString()
            + "|"
            + text.IsEmpty
            + "|"
            + ReadOnlySpan<char>.Empty.IsEmpty
            + "|"
            + new string(trimmed)
            + "|"
            + trimmed.ToArray().Length;
    }

    public static string ParamsChars()
    {
        var c = 'x';

        return Text('a', 'b') + "," + Text("cd") + "," + Text(c, 'y') + "," + Text().Length;
    }
}
