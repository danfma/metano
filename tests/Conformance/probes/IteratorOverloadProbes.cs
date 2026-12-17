namespace Conformance;

/// <summary>Overloaded iterators, static, instance and inherited (#808).</summary>
public class IteratorWalker
{
    public static IEnumerable<int> Map(Func<int, int> f, int n)
    {
        for (var i = 0; i < n; i++)
            yield return f(i);
    }

    public static IEnumerable<string> Map(Func<int, string> f, int n)
    {
        for (var i = 0; i < n; i++)
            yield return f(i);
    }

    public virtual IEnumerable<int> Walk(int n)
    {
        if (n < 0)
            yield break;

        yield return n;
    }

    public virtual IEnumerable<string> Walk(string text)
    {
        yield return text;
    }
}

public class IteratorStrider : IteratorWalker
{
    public override IEnumerable<int> Walk(int n)
    {
        foreach (var step in base.Walk(n))
            yield return step * 10;
    }
}

/// <summary>An iterator property, which JavaScript cannot express as a generator getter.</summary>
public class IteratorShelf
{
    public int First = 1;

    public virtual IEnumerable<int> Books
    {
        get
        {
            yield return First;
            yield return First + 1;
        }
    }
}

public class IteratorStack : IteratorShelf
{
    public override IEnumerable<int> Books
    {
        get
        {
            foreach (var book in base.Books)
                yield return book * 3;
        }
    }
}

public interface IIteratorSource<T>
{
    IEnumerable<T> Emit(T seed);

    IEnumerable<T> Emit(T seed, int times);
}

/// <summary>One generic interface implemented twice: its dispatchers own the bodies.</summary>
public class IteratorFountain : IIteratorSource<int>, IIteratorSource<string>
{
    public virtual IEnumerable<int> Emit(int seed)
    {
        yield return seed;
        yield return seed + 1;
    }

    public IEnumerable<int> Emit(int seed, int times = 2)
    {
        for (var i = 0; i < times; i++)
            yield return seed;
    }

    public IEnumerable<string> Emit(string seed)
    {
        yield return seed;
    }

    public IEnumerable<string> Emit(string seed, int times) => new[] { seed };
}

public class IteratorGeyser : IteratorFountain
{
    public override IEnumerable<int> Emit(int seed)
    {
        foreach (var value in base.Emit(seed))
            yield return value * 100;
    }
}

public class IteratorVector
{
    public int X = 5;

    public static IEnumerable<int> operator +(IteratorVector left, int right)
    {
        yield return left.X + right;
    }

    public static IEnumerable<int> operator -(IteratorVector left, int right)
    {
        yield return left.X - right;
    }

    public static IEnumerable<string> operator -(IteratorVector left, string right)
    {
        yield return right;
    }
}

[Metano.Annotations.InlineWrapper]
public readonly record struct IteratorTag(string Value)
{
    public static IEnumerable<int> Upto(int count)
    {
        for (var i = 0; i < count; i++)
            yield return i;
    }

    public static IEnumerable<int> Span(int only)
    {
        yield return only;
    }

    public static IEnumerable<string> Span(string only)
    {
        yield return only;
    }
}

[Metano.Annotations.PlainObject]
public record IteratorParcel(int Size)
{
    public IEnumerable<int> Contents()
    {
        yield return Size;
    }
}

public static class IteratorExtensions
{
    public static IEnumerable<int> Echoed(this int value)
    {
        yield return value;
        yield return value;
    }

    public static IEnumerable<string> Echoed(this string value)
    {
        yield return value;
    }

    extension(int value)
    {
        public IEnumerable<int> Countdown
        {
            get
            {
                for (var i = value; i > 0; i--)
                    yield return i;
            }
        }
    }
}

public static class IteratorOverloadProbes
{
    private static string Join<T>(IEnumerable<T> items) => string.Join(",", items);

    public static string StaticOverloads() =>
        Join(IteratorWalker.Map((int i) => i * 2, 3))
        + "|"
        + Join(IteratorWalker.Map((int i) => "s" + i, 2));

    public static string InheritedOverloads()
    {
        IteratorWalker walker = new IteratorStrider();

        return Join(walker.Walk(2)) + "|" + Join(walker.Walk(-1)) + "|" + Join(walker.Walk("w"));
    }

    public static string IteratorProperties()
    {
        IteratorShelf shelf = new IteratorStack();

        return Join(shelf.Books) + "|" + Join(new IteratorShelf().Books);
    }

    public static string MultiplyConstructed()
    {
        IIteratorSource<int> numbers = new IteratorGeyser();
        IIteratorSource<string> texts = new IteratorGeyser();

        return Join(numbers.Emit(1))
            + "|"
            + Join(numbers.Emit(7, 3))
            + "|"
            + Join(texts.Emit("t"))
            + "|"
            + Join(texts.Emit("u", 1));
    }

    public static string Operators()
    {
        var vector = new IteratorVector();

        return Join(vector + 1) + "|" + Join(vector - 1) + "|" + Join(vector - "v");
    }

    public static string CompanionAndPlainObject() =>
        Join(IteratorTag.Upto(3))
        + "|"
        + Join(IteratorTag.Span(4))
        + Join(IteratorTag.Span("c"))
        + "|"
        + Join(new IteratorParcel(6).Contents());

    public static string Extensions() =>
        Join(2.Echoed()) + "|" + Join("r".Echoed()) + "|" + Join(3.Countdown);
}
