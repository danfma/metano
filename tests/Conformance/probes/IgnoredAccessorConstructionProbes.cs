using Metano.Annotations;

namespace Conformance;

public abstract class ReviewIgnoredRoot<T>
{
    [Ignore(Inherited = true)]
    public abstract bool Check { get; }
}

public class ReviewIgnoredBox<T> : ReviewIgnoredRoot<T>
{
    public override bool Check => (object)1 is T;

    public int Build() => 7;
}

public static class IgnoredAccessorConstructionProbes
{
    public static string DroppedAccessorConstruction() =>
        new ReviewIgnoredBox<int>().Build().ToString();
}
