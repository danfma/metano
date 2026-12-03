namespace Conformance;

public static class LocalFunctionReificationProbes
{
    public static string LocalDefaultSeed() =>
        new Round3SeedBox<int>().Make() + ":" + new Round3SeedBox<bool>().Make();

    public static string LocalStructSeed() =>
        new Round3SeedBox<int>().MakeInner().Is(7)
        + ":"
        + Round3SeedBox<bool>.StaticInner().Is(false);

    public static string LocalPatternSeed() =>
        new Round3SeedBox<int>().Check(7) + ":" + new Round3SeedBox<int>().Check("no");

    public static string BoxingAs() =>
        new Round3RefBox<string>().BoxedAs(42) + ":" + new Round3RefBox<string>().BoxedAs("ok");

    public static string RecursivePattern() =>
        new Round3Box<int>().Check(7) + ":" + new Round3Box<int>().Check("no");

    public static string ReferenceDefault() =>
        new Round3RefBox<string>().Make() is null ? "null" : "wrong";

    public static string StructDefault() => new Round3Box<int>().DefaultInner().Value.ToString();

    public static string GenericPropertyPattern() =>
        new Round3Box<int>().ListCheck(new System.Collections.Generic.List<int> { 7 })
        + ":"
        + new Round3Box<int>().ListCheck(new System.Collections.Generic.List<int>());

    public static string PositionalPattern() =>
        new Round3Box<int>().PairCheck(new Round3Pair<int>(7))
        + ":"
        + new Round3Box<int>().PairCheck("no");
}

public class Round3Box<T>
{
    public bool Is(object o) => o is T;

    public bool Check(object o)
    {
        bool Matches() => o is T { };

        return Matches();
    }

    public bool ListCheck(object o)
    {
        bool Matches() => o is System.Collections.Generic.List<T> { Count: > 0 };

        return Matches();
    }

    public bool PairCheck(object o)
    {
        bool Matches() => o is Round3Pair<T>(_);

        return Matches();
    }

    public Round3Inner<T> DefaultInner()
    {
        Round3Inner<T> Make() => default;

        return Make();
    }
}

public class Round3RefBox<T>
    where T : class
{
    public bool Is(object o) => o is T;

    public bool BoxedAs<U>(U value)
    {
        T? Check() => value as T;

        return Check() is not null;
    }

    public T? Make()
    {
        T? DefaultValue() => default(T);

        return DefaultValue();
    }
}

public struct Round3Inner<T>
{
    public int Value;

    public bool Is(object o) => o is T;
}

public record Round3Pair<T>(int Value)
{
    public bool Is(object o) => o is T;
}

public struct Round3Value<T>
{
    public int Value;

    public bool Is(object o) => o is T;
}

public class Round3SeedBox<T>
{
    public T Make()
    {
        T DefaultValue() => default(T);

        return DefaultValue();
    }

    public Round3Value<T> MakeInner()
    {
        Round3Value<T> DefaultValue() => default;

        return DefaultValue();
    }

    internal static Round3Value<T> StaticInner()
    {
        return DefaultValue();
        static Round3Value<T> DefaultValue() => default;
    }

    public bool Check(object o)
    {
        bool Matches() => o is T { };

        return Matches();
    }
}
