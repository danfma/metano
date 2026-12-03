using Metano.Annotations;

namespace Conformance;

public abstract class DeclarativeView<T>
{
    [Ignore(Inherited = true)]
    protected abstract T Description { get; }

    [Ignore(Inherited = true)]
    protected abstract T Render();
}

public sealed class GeneratedView : DeclarativeView<int>
{
    protected override int Description => DeclarativeStub.Make();

    protected override int Render() => DeclarativeStub.Make();

    public int Build() => 9;
}

public interface IDeclarativeView<T>
{
    [Ignore(Inherited = true)]
    T Render();
}

public sealed class GeneratedInterfaceView : IDeclarativeView<int>
{
    public int Render() => DeclarativeStub.Make();

    public int Build() => 11;
}

[Ignore]
public static class DeclarativeStub
{
    public static int Make() => 0;
}

public static class InheritedIgnoreProbes
{
    public static string OverrideBodyIsDotNetOnly() => new GeneratedView().Build().ToString();

    public static string InterfaceBodyIsDotNetOnly() =>
        new GeneratedInterfaceView().Build().ToString();
}
