namespace Conformance;

public struct ArrayCell
{
    public int Value;
}

public static class GenericArrayProbes
{
    private static T[] Sized<T>(int n) => new T[n];

    public static string PlainGenericMethodDefaults() =>
        Sized<int>(2)[0] + "|" + (Sized<string>(2)[1] == null);

    private static T[] References<T>(int n)
        where T : class => new T[n];

    private static T[][] Jagged<T>(T a, T b) => new T[][] { new T[] { a }, new T[] { b } };

    public static string PrimitiveDefaults()
    {
        var integers = Sized<int>(3);
        var booleans = Sized<bool>(2);
        var nullable = Sized<int?>(2);
        var decimals = Sized<decimal>(2);

        return integers.Length
            + "|"
            + integers[0]
            + "|"
            + booleans[1]
            + "|"
            + (nullable[0] == null)
            + "|"
            + decimals[1];
    }

    public static string ReferenceDefaults()
    {
        var references = References<string>(2);
        var reified = Sized<string>(2);

        return references.Length + "|" + (references[0] == null) + "|" + (reified[1] == null);
    }

    public static string IndependentStructSlots()
    {
        var cells = Sized<ArrayCell>(2);
        cells[0].Value = 7;

        return cells[0].Value + "|" + cells[1].Value;
    }

    public static string JaggedInitializer()
    {
        var values = Jagged(3, 7);

        return values.Length + "|" + values[0][0] + "|" + values[1][0];
    }

    public static string NegativeLength()
    {
        try
        {
            Sized<int>(-1);

            return "no exception";
        }
        catch (System.OverflowException)
        {
            return "OverflowException";
        }
    }
}
