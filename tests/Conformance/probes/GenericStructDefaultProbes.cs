namespace Conformance;

/// <summary>
/// The default value of a generic struct whose field holds a type parameter
/// (#851): the field takes the type argument's own default.
/// </summary>
public struct GsdBox<T>
{
    private T _held;

    public T Held => _held;
}

public struct GsdSlot<T>
{
    public int Count;

    public T Item { get; set; }
}

public struct GsdNest<T>
{
    public GsdBox<T> Box;
    public int Depth;
}

public struct GsdPoint
{
    public int X;
    public string? Tag;
}

/// <summary>
/// A struct nested in a generic class reads its container's type argument too
/// (#911): its zero value gives the outer-typed field that argument's default.
/// </summary>
public class GsdOuter<T>
{
    public struct Inner<U>
    {
        public U Own;
        public T Outer;
    }
}

public struct GsdHolder<X>
{
    public GsdOuter<X>.Inner<int> Nested;
}

public static class GenericStructDefaultProbes
{
    public static string closedArguments()
    {
        var number = default(GsdBox<int>);
        var text = default(GsdBox<string>);
        var flag = default(GsdBox<bool>);
        GsdBox<long> wide = default;

        return $"{number.Held}|{text.Held is null}|{flag.Held}|{wide.Held}";
    }

    public static string structArgument()
    {
        var point = default(GsdBox<GsdPoint>);
        var slot = default(GsdSlot<double>);

        return $"{point.Held.X}|{point.Held.Tag is null}|{slot.Item}|{slot.Count}";
    }

    public static string nestedStruct()
    {
        var nest = default(GsdNest<decimal>);

        return $"{nest.Box.Held}|{nest.Depth}";
    }

    public static string openArgument() =>
        $"{Open<int>().Held}|{Open<char>().Held == '\0'}|{Open<string>().Held is null}";

    public static string nestedInGenericClass()
    {
        var closed = default(GsdOuter<int>.Inner<string>);
        var holder = default(GsdHolder<long>);
        var open = OpenInner<double, bool>();

        return $"{closed.Outer}|{closed.Own is null}|{holder.Nested.Outer}|{holder.Nested.Own}"
            + $"|{open.Outer}|{open.Own}";
    }

    static GsdBox<T> Open<T>() => default(GsdBox<T>);

    static GsdOuter<A>.Inner<B> OpenInner<A, B>() => default(GsdOuter<A>.Inner<B>);
}
