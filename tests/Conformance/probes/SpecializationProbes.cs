using System;
using System.Collections.Generic;
using Metano.Annotations;

namespace Conformance;

internal class SpecBox<T>
{
    public bool Is(object o) => o is T;

    public string Name() => typeof(T).Name;
}

internal class SpecIntBox : SpecBox<int> { }

internal class SpecPair<U, V> : SpecBox<List<U>>
{
    public bool First(object o) => o is U;

    public bool Second(object o) => o is V;
}

internal class SpecLeaf : SpecPair<int, string> { }

internal class SpecOver<T> : SpecBox<T>
{
    public string Tag;

    public SpecOver(int x) => Tag = "i" + x;

    public SpecOver(string s) => Tag = "s" + s + typeof(T).Name;
}

internal class SpecDerivedOver : SpecOver<int>
{
    public SpecDerivedOver(int x)
        : base(x) { }

    public SpecDerivedOver(string s)
        : base(s) { }
}

internal class SpecNamed
{
    public string Seen;

    public SpecNamed(string s) => Seen = s;
}

internal class SpecNamedOf<T> : SpecNamed
{
    public string Local;

    public SpecNamedOf()
        : base(typeof(T).Name)
    {
        string Read() => typeof(T).Name;

        Local = Read();
    }

    public bool Is(object o) => o is T;
}

internal class SpecParamsBase<T> : SpecNamed
{
    public int Count;

    public SpecParamsBase(string label, params int[] items)
        : base(label) => Count = items.Length;

    public bool Is(object o) => o is T;
}

internal class SpecParamsDerived : SpecParamsBase<int>
{
    public SpecParamsDerived()
        : base("p", 1, 2, 3) { }
}

internal class SpecVirtualBase
{
    public string Seen = "";

    public SpecVirtualBase() => Seen = Describe();

    public virtual string Describe() => "base";
}

internal class SpecVirtualDerived<T> : SpecVirtualBase
{
    public override string Describe() => typeof(T).Name;

    public bool Is(object o) => o is T;
}

internal class SpecMutualBase<T>
{
    public bool Is(object o) => o is T;
}

internal class SpecMutualLeft : SpecMutualBase<SpecMutualRight> { }

internal class SpecMutualRight : SpecMutualBase<SpecMutualLeft> { }

internal class SpecPrivate<T>
{
    private readonly int _value;

    private SpecPrivate(int value) => _value = value;

    public int Value => _value;

    public static SpecPrivate<T> Make(int value) => new(value);

    public bool Is(object o) => o is T;
}

internal class SpecObjectArgs<T>
{
    public int Value;

    [ObjectArgs]
    public SpecObjectArgs(int value) => Value = value;

    public bool Is(object o) => o is T;
}

internal record SpecRecord<T>(int Id)
{
    public bool Is(object o) => o is T;
}

internal struct SpecCell<T>
{
    public int Size;

    public bool Is(object o) => o is T;

    public string Name() => typeof(T).Name;
}

internal struct SpecHolding
{
    public SpecCell<int> Inner;
}

internal struct SpecHoldingWithCtor
{
    public SpecCell<int> Inner;
    public int Number;

    public SpecHoldingWithCtor(int number) => Number = number;
}

internal class SpecFields
{
    public SpecCell<decimal> Field;
    public static SpecCell<long> Static;
    public SpecHolding Nested;

    public SpecCell<string> Property { get; set; }
}

internal class SpecGenericFields<T>
{
    public SpecCell<T> Field;

    public bool Is(object o) => o is T;
}

internal class SpecStatics<T>
{
    public string Which;

    public SpecStatics() => Which = "none";

    public SpecStatics(int value) => Which = "int" + value;

    public bool Is(object o) => o is T;
}

public static class SpecializationProbes
{
    private static T Make<T>()
        where T : new() => new T();

    public static string SpecializationChains() =>
        $"{new SpecIntBox().Is(1)}|{new SpecIntBox().Is("a")}|{new SpecPair<int, string>().Second("s")}"
        + $"|{new SpecPair<int, string>().Is(new List<int>())}|{new SpecLeaf().First(1)}"
        + $"|{new SpecLeaf().Second("s")}|{new SpecLeaf().Second(1)}";

    public static string SpecializationDerivedOverloads() =>
        $"{new SpecOver<string>("q").Tag}|{new SpecOver<int>(3).Is(1)}|{new SpecDerivedOver("q").Tag}"
        + $"|{new SpecDerivedOver(1).Is(1)}|{new SpecDerivedOver(1).Is("a")}";

    public static string SpecializationConstructorReads() =>
        $"{new SpecNamedOf<string>().Seen}|{new SpecNamedOf<int>().Local}"
        + $"|{new SpecParamsBase<string>("l", 4, 5).Is("a")}|{new SpecParamsDerived().Count}"
        + $"|{new SpecParamsDerived().Is(1)}|{new SpecVirtualDerived<string>().Seen}";

    public static string SpecializationMutualBases() =>
        $"{new SpecMutualLeft().Is(new SpecMutualRight())}|{new SpecMutualRight().Is(new SpecMutualLeft())}"
        + $"|{new SpecMutualLeft().Is(new SpecMutualLeft())}";

    public static string SpecializationConstructionSites() =>
        $"{SpecPrivate<string>.Make(2).Is("s")}|{new SpecObjectArgs<string>(1).Is("s")}"
        + $"|{(new SpecRecord<string>(1) with { Id = 2 }).Is("s")}|{Make<SpecBox<string>>().Is("s")}"
        + $"|{Make<SpecCell<string>>().Is("s")}|{default(SpecCell<int>).Is(1)}"
        + $"|{new SpecCell<string>().Is("s")}|{new SpecStatics<int>(5).Is(1)}|{Make<SpecStatics<int>>().Which}";

    public static string SpecializationEquality() =>
        $"{new SpecRecord<int>(1) == new SpecRecord<int>(1)}"
        + $"|{new SpecRecord<int>(1).Equals((object)new SpecRecord<string>(1))}"
        + $"|{new SpecBox<int>().GetType() == new SpecBox<string>().GetType()}";

    public static string SpecializationFieldDefaults()
    {
        var fields = new SpecFields();
        var generic = new SpecGenericFields<int>();

        return $"{fields.Field.Name()}|{fields.Property.Name()}|{SpecFields.Static.Name()}"
            + $"|{fields.Nested.Inner.Name()}|{new SpecHolding().Inner.Name()}|{default(SpecHolding).Inner.Name()}"
            + $"|{new SpecHoldingWithCtor(1).Inner.Name()}|{generic.Field.Name()}";
    }
}
