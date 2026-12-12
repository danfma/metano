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

    /// <summary>
    /// A class nested in a generic class, built from its descriptor (#915): its
    /// type test reads its own type argument.
    /// </summary>
    public class Probe<U>
    {
        public bool Holds(object value) => value is U;
    }
}

public struct GsdHolder<X>
{
    public GsdOuter<X>.Inner<int> Nested;
}

/// <summary>
/// Structs nested without a <c>[Transpile]</c> of their own (the assembly's
/// <c>TranspileAssembly</c> covers them) whose static members read
/// <c>default</c> (#914): each declares the <c>$default</c> they call, so the
/// module loads. The hosts are internal on purpose: a public type of this
/// <c>[EmitPackage]</c> package gets its descriptor (and a <c>$default</c>)
/// whether or not anything reads it, which masked the missing scan.
/// <see cref="GsdGenericHost{T}"/> checks the same inside a generic class.
/// </summary>
internal class GsdHost
{
    public struct Opt<U>
    {
        public int Count;
        public U Own;

        public static readonly Opt<U> Empty = default;

        public static Opt<U> None => default;
    }

    public struct Point
    {
        public int X;

        public Point(int x)
        {
            X = x;
        }

        public static Point Origin => default;
    }
}

internal class GsdGenericHost<T>
{
    public struct Opt<U>
    {
        public int Count;
        public U Own;
        public T Outer;

        public static Opt<U> None => default;
    }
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

    /// <summary>
    /// A type nested in a generic class reached through its descriptor (#915): the
    /// descriptor carries the container's type argument too, so the zero value gives
    /// the outer-typed field that argument's default, and a construction through it
    /// keeps the class's own.
    /// </summary>
    public static string nestedThroughDescriptor()
    {
        var closed = default(GsdBox<GsdOuter<int>.Inner<string>>);
        var open = OpenBoxedInner<long>();
        var made = Make<GsdOuter<int>.Probe<string>>();

        return $"{closed.Held.Outer}|{closed.Held.Own is null}|{open.Held.Outer}"
            + $"|{made.Holds("x")}:{made.Holds(1)}"
            + $"|{made.GetType() == typeof(GsdOuter<int>.Probe<string>)}"
            + $"|{typeof(GsdOuter<int>.Inner<string>) == typeof(GsdOuter<long>.Inner<string>)}";
    }

    public static string nestedStaticDefault() =>
        $"{GsdHost.Opt<int>.None.Count}|{GsdHost.Opt<string>.Empty.Count}"
        + $"|{GsdHost.Point.Origin.X}|{GsdGenericHost<long>.Opt<int>.None.Count}";

    static GsdBox<T> Open<T>() => default(GsdBox<T>);

    static GsdBox<GsdOuter<A>.Inner<string>> OpenBoxedInner<A>() =>
        default(GsdBox<GsdOuter<A>.Inner<string>>);

    static T Make<T>()
        where T : new() => new T();

    static GsdOuter<A>.Inner<B> OpenInner<A, B>() => default(GsdOuter<A>.Inner<B>);
}
