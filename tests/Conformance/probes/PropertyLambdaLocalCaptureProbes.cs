public static class PropertyLambdaLocalCaptureProbes
{
    public static string NestedPropertyLambda() => new NestedPropertyCounter().F()().ToString();
}

public class NestedPropertyCounter
{
    public int Count = 7;
    public Func<Func<int>> F =>
        () =>
            () =>
            {
                int L() => Count;
                return L();
            };
}
