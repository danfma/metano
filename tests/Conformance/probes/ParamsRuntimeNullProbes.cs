using Metano.Annotations;

namespace Conformance;

public delegate string PnCounter(string label, params string[]? xs);

public class PnBase
{
    public string Seen;

    public PnBase(string label, params string[]? xs)
    {
        Seen = $"{label}:{PnShow.Count(xs)}";
    }
}

public class PnDerived : PnBase
{
    public PnDerived(string[]? ys)
        : base("base", ys) { }
}

public class PnChain
{
    public string Seen;

    public PnChain(string label, params string[]? xs)
    {
        Seen = $"{label}:{PnShow.Count(xs)}";
    }

    public PnChain(string[]? ys)
        : this("chain", ys) { }
}

public class PnBox
{
    public string Seen;

    public PnBox(string label, params string[]? xs)
    {
        Seen = $"{label}:{PnShow.Count(xs)}";
    }

    public string Count(string label, params string[]? xs) => $"{label}:{PnShow.Count(xs)}";

    public static string Total(string label, params string[]? xs) => $"{label}:{PnShow.Count(xs)}";
}

public static class PnBoxExtensions
{
    public static string PnTally(this PnBox box, params string[]? xs) => $"ext:{PnShow.Count(xs)}";
}

[method: ObjectArgs]
public record PnTags(string Name, params string[]? Items)
{
    public string Seen => $"{Name}:{PnShow.Count(Items)}";
}

public static class PnShow
{
    public static string Count(string[]? xs) => xs is null ? "null" : xs.Length.ToString();
}

/// <summary>
/// A params array that is null only at run time (#756): the TypeScript callee's rest
/// parameter receives an empty array (the `?? []` rule), where .NET passes null.
/// </summary>
public static class ParamsRuntimeNullProbes
{
    static string[]? Maybe(bool present) => present ? ["x", "y"] : null;

    static string Shapes(string[]? arr)
    {
        var box = new PnBox("new", arr);
        PnCounter counter = (label, xs) => $"{label}:{PnShow.Count(xs)}";

        return string.Join(
            " ",
            box.Seen,
            box.Count("inst", arr),
            PnBox.Total("static", arr),
            box.PnTally(arr),
            new PnDerived(arr).Seen,
            new PnChain(arr).Seen,
            counter("delegate", arr),
            new PnTags("oa", arr).Seen
        );
    }

    public static string NullAcrossCallShapes() => Shapes(Maybe(false));

    public static string ArrayAcrossCallShapes() => Shapes(Maybe(true));

    static string Forward(params string[] xs) => PnBox.Total("fwd", xs);

    public static string ProvablyNonNullArrays()
    {
        var created = new[] { "a" };
        string[] typed = ["b", "c"];

        return string.Join(
            " ",
            PnBox.Total("var", created),
            PnBox.Total("typed", typed),
            PnBox.Total("collection", ["d", "e", "f"]),
            Forward("g", "h")
        );
    }
}
