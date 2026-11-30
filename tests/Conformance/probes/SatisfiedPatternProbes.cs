namespace Conformance;

public static class SatisfiedPatternProbes
{
    public static string DelegateNullChecks()
    {
        var calls = 0;
        Action? action = null;
        var missing = action is { };
        action = () => calls++;

        if (action is { } bound)
            bound();

        var typed = action is Action { };

        return missing + ":" + typed + ":" + (action is not null) + ":" + calls;
    }

    public static string EffectfulDelegateBinding()
    {
        var reads = 0;
        var calls = 0;
        Func<Action?> next = () =>
        {
            reads++;

            return () => calls++;
        };

        if (next() is { } bound)
            bound();

        return reads + ":" + calls;
    }

    public static string NullableValueTypeCheck()
    {
        int? number = null;
        var absent = number is int;
        number = 3;

        return absent + ":" + (number is int value ? value : -1);
    }
}
