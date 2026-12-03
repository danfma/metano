namespace Conformance;

public static class IntegrationReifiedScopeProbes
{
    public static string StaticLocalType() => new Round3TypeBox<int>().Kind();

    public static string StaticRootArray() =>
        Round3StaticBox<int>.Run()[0] + ":" + Round3StaticBox<bool>.Run()[0];

    public static string ConstructorArray() =>
        new Round3CtorBox<int>(2).Items[0] + ":" + new Round3CtorBox<bool>(2).Items[0];

    public static string StaticRootIterator() =>
        string.Join(",", Round3StaticBox<int>.RunItems())
        + ":"
        + string.Join(",", Round3StaticBox<bool>.RunItems());

    public static string ConstructorIterator() =>
        string.Join(",", new Round3CtorBox<int>(2).Sequence)
        + ":"
        + string.Join(",", new Round3CtorBox<bool>(2).Sequence);
}

public class Round3TypeBox<T>
{
    public bool Is(object o) => o is T;

    public string Kind()
    {
        static System.Type KindOf() => typeof(T);

        return KindOf().Name;
    }
}

public class Round3StaticBox<T>
{
    internal static System.Collections.Generic.IEnumerable<T> RunItems()
    {
        return Items();
        System.Collections.Generic.IEnumerable<T> Items()
        {
            yield return (new T[2])[0];
        }
    }

    internal static T[] Run()
    {
        return Make();
        static T[] Make() => new T[2];
    }
}

public class Round3CtorBox<T>
{
    public T[] Items;
    public System.Collections.Generic.IEnumerable<T> Sequence;

    public Round3CtorBox(int n)
    {
        Items = Make();
        Sequence = Values();
        T[] Make() => new T[n];
        System.Collections.Generic.IEnumerable<T> Values()
        {
            yield return (new T[n])[0];
        }
    }
}
