public static class LocalFunctionDefaultCaptureProbes
{
    public static string BoxedDefault() => new BoxedDefaultRepo<int>().Run()?.ToString() ?? "null";

    public static string ReferenceDefault() =>
        new ReferenceDefaultRepo<string>().Find() == null ? "null" : "wrong";
}

public class BoxedDefaultRepo<T>
{
    public object? Run()
    {
        object? Make() => default(T);
        return Make();
    }
}

public class ReferenceDefaultRepo<T>
    where T : class
{
    public T? Find()
    {
        return F();
        T? F() => default(T);
    }
}
