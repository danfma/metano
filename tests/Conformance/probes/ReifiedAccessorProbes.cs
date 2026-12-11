using System.Collections.Generic;
using Metano.Annotations;

namespace Conformance;

[Transpile]
internal class RaBox<T>
{
    private string _last = "none";

    public string Name => typeof(T).Name;

    public object Last
    {
        get { return _last + ":" + typeof(T).Name; }
        set { _last = value is T ? "match" : "other"; }
    }
}

[Transpile]
internal class RaListBox<U> : RaBox<List<U>>
{
    public string Inner => typeof(U).Name;
}

[Transpile]
internal record RaTagged<T>(string Tag)
{
    public string Label => Tag + "<" + typeof(T).Name + ">";
}

[Transpile]
internal class RaSeen<T>
{
    private string _value = "";

    public string Value
    {
        get => _value;
        init { _value = value + ":" + typeof(T).Name; }
    }

    public bool Holds(object o) => o is T;
}

/// <summary>
/// Instance property accessors of a reified generic class read its type
/// arguments from the class's type-argument slot, as instance methods do
/// (#860), also when an object initializer sets them.
/// </summary>
public static class ReifiedAccessorProbes
{
    public static string Getter() => new RaBox<string>().Name + "|" + new RaBox<int>().Name;

    public static string GetterAndSetter()
    {
        var text = new RaBox<string>();
        var number = new RaBox<int>();

        text.Last = "hi";
        number.Last = "hi";

        return text.Last + "|" + number.Last;
    }

    public static string DerivedGetter() => new RaListBox<string>().Inner;

    public static string RecordGetter() => new RaTagged<int>("t").Label;

    public static string ObjectInitializer()
    {
        var seen = new RaSeen<int> { Value = "x" };

        return seen.Value + "|" + seen.Holds(1) + "|" + seen.Holds("1");
    }
}
