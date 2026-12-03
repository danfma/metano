using System.Collections.Generic;

public static class ReifiedReferenceDefaultProbes
{
    public static string ReifiedReferenceDefault() =>
        new ReifiedReferenceDefaultRepo<string>().Run("hello");
}

public class ReifiedReferenceDefaultRepo<T>
    where T : class
{
    public bool Is(object o) => o is T;

    public string Run(object o)
    {
        var matched = Is(o);
        var direct = Make() is null ? "null" : "wrong";

        var iterated = "empty";

        foreach (var item in Stream())
        {
            iterated = item is null ? "null" : "wrong";
        }

        return $"{matched}:{direct}:{iterated}";

        T? Make() => default(T);

        IEnumerable<T?> Stream()
        {
            yield return default(T);
        }
    }
}
