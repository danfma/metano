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

    static GsdBox<T> Open<T>() => default(GsdBox<T>);
}
