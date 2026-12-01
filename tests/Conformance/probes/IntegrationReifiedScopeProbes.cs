namespace Conformance;

public static class IntegrationReifiedScopeProbes
{
    public static string StaticLocalType() => new Round3TypeBox<int>().Kind();

    public static string StaticRootArray() =>
        Round3StaticBox<int>.Run()[0] + ":" + Round3StaticBox<bool>.Run()[0];

    public static string ConstructorArray() =>
        new Round3CtorBox<int>(2).Items[0] + ":" + new Round3CtorBox<bool>(2).Items[0];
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
    internal static T[] Run()
    {
        return Make();
        static T[] Make() => new T[2];
    }
}

public class Round3CtorBox<T>
{
    public T[] Items;

    public Round3CtorBox(int n)
    {
        Items = Make();
        T[] Make() => new T[n];
    }
}
