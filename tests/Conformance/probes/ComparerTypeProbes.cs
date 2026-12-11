namespace Conformance;

/// <summary>
/// The abstract BCL comparers held in fields, created with <c>Create</c> and passed to
/// <c>Sort</c> (#845).
/// </summary>
public record CtPoint(int X, int Y);

public class CtKeyed<TKey>
{
    private readonly EqualityComparer<TKey> _equality = EqualityComparer<TKey>.Default;
    private readonly Comparer<TKey> _order = Comparer<TKey>.Default;

    public EqualityComparer<TKey> Equality => _equality;

    public bool Same(TKey a, TKey b) => _equality.Equals(a, b);

    public int Order(TKey a, TKey b) => _order.Compare(a, b);
}

public static class ComparerTypeProbes
{
    public static string heldComparers()
    {
        var points = new CtKeyed<CtPoint>();
        var numbers = new CtKeyed<int>();

        return $"{points.Same(new CtPoint(1, 2), new CtPoint(1, 2))}"
            + $"|{points.Equality.Equals(new CtPoint(1, 2), new CtPoint(2, 1))}"
            + $"|{numbers.Order(1, 2)}|{numbers.Order(5, 5)}|{numbers.Order(9, 3)}";
    }

    public static string createdComparer()
    {
        // Typed on purpose: the local is a `Comparer<T>` type position.
        Comparer<int> descending = Comparer<int>.Create((x, y) => y.CompareTo(x));
        var values = new List<int> { 3, 1, 2 };
        values.Sort(descending);

        return $"{descending.Compare(1, 2)}|{string.Join(",", values)}";
    }
}
