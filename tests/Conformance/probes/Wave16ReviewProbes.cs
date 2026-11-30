using Metano.Annotations;

namespace Conformance;

public class ReviewSlots<T>
    where T : notnull
{
    public ReviewSlots() { }

    public string Kind() => typeof(T).Name;
}

public struct ReviewCell<T>
    where T : notnull
{
    public string Kind() => typeof(T).Name;
}

[Name(TargetLanguage.TypeScript, "ReviewJsEntity")]
public interface IReviewEntity
{
    int Id { get; }
}

public class ReviewImpl : IReviewEntity
{
    public int Id => 7;
}

public class ReviewBox<T>
    where T : class, IReviewEntity
{
    public ReviewBox() { }

    public string Kind() => typeof(T).Name;
}

public closed record ReviewTree<T>
    where T : notnull;

public sealed record ReviewLeaf<T>(T Value) : ReviewTree<T>
    where T : notnull;

public sealed record ReviewIntLeaf(int Value) : ReviewTree<int>;

public class ReviewOuter<T>
{
    public class Inner
    {
        public int Value => 7;
    }
}

public class ReviewNestedBox<T>
{
    public ReviewNestedBox(ReviewOuter<T>.Inner value)
    {
        Value = value.Value;
    }

    public int Value { get; }
}

public static class Wave16ReviewProbes
{
    private static string Nested<T>()
    {
        var value = new ReviewOuter<T>.Inner();
        return typeof(ReviewOuter<T>.Inner).Name + "|" + value.Value;
    }

    public static string NestedGenericMethodReification() => Nested<int>() + "|" + Nested<string>();

    public static string ConstrainedClassDescriptor() =>
        typeof(ReviewSlots<int>).Name.StartsWith("ReviewSlots")
        + "|"
        + new ReviewSlots<int>().Kind();

    public static string ConstrainedStructDescriptor() =>
        typeof(ReviewCell<int>).Name.StartsWith("ReviewCell") + "|" + new ReviewCell<int>().Kind();

    public static string RenamedConstraintDescriptor() =>
        typeof(ReviewBox<ReviewImpl>).Name.StartsWith("ReviewBox")
        + "|"
        + new ReviewBox<ReviewImpl>().Kind();

    public static string ClosedConstraintDescriptor()
    {
        ReviewTree<int> tree = new ReviewIntLeaf(7);

        return typeof(ReviewTree<int>).Name.StartsWith("ReviewTree")
            + "|"
            + typeof(ReviewIntLeaf).Name
            + "|"
            + (tree is ReviewIntLeaf);
    }

    private static object? Pass<T, U>(T value)
        where T : class?, U => Take(value);

    private static object? Take(object? value) => value;

    public static string NullableDependentConstraint() =>
        (Pass<string?, object?>(null) == null) + "|" + Pass<string, object>("text");

    public static string ContainingTypeConstructorInference()
    {
        var value = new ReviewNestedBox<int>(new ReviewOuter<int>.Inner());

        return value.Value.ToString();
    }

    private static T?[] NullableReferences<T>(int n)
        where T : class => new T?[n];

    private static T?[] NullableValues<T>(int n)
        where T : struct => new T?[n];

    public static string NullableGenericArrays() =>
        (NullableReferences<string>(2)[0] == null) + "|" + (NullableValues<int>(2)[1] == null);
}
