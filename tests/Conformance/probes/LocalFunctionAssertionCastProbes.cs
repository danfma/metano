public static class LocalFunctionAssertionCastProbes
{
    public static string AssertionCast() => new AssertionCastRepo<string>().Run("ok");

    public static string IteratorAssertionCast() =>
        string.Join(",", new AssertionCastRepo<string>().Iterate("ok"));
}

public class AssertionCastRepo<T>
    where T : class
{
    public bool Is(object value) => value is T;

    public T Run(T value)
    {
        return Cast();
        T Cast() => (T)value;
    }

    public IEnumerable<T> Iterate(T value)
    {
        return Cast();
        IEnumerable<T> Cast()
        {
            yield return (T)value;
        }
    }
}
