namespace Conformance;

public record Amount(decimal Value);

/// <summary>
/// Constant and relational patterns over <c>decimal</c> compare by value (#875), with
/// .NET's scale-insensitive equality (<c>1.00m is 1m</c>), across <c>is</c>, switch
/// expressions, switch statements, nullable and <c>object</c> inputs, and property
/// patterns.
/// </summary>
public static class DecimalPatternProbes
{
    static string B(bool value) => value ? "T" : "F";

    static readonly decimal[] Values = [-1m, 0m, 0.00m, 1.00m, 5m, 50m, 100m, 100.5m, 1000m];

    static string Each(Func<decimal, bool> test) => string.Join("", Values.Select(v => B(test(v))));

    public static string IsConstant() => Each(v => v is 0m) + "|" + Each(v => v is 1m);

    public static string IsNotConstant() => Each(v => v is not 0m);

    public static string Relational() =>
        Each(v => v is < 0m)
        + "|"
        + Each(v => v is > 100m)
        + "|"
        + Each(v => v is <= 5m)
        + "|"
        + Each(v => v is >= 50m);

    public static string Combined() =>
        Each(v => v is < 0m or > 100m) + "|" + Each(v => v is >= 1m and <= 50m);

    static string Classify(decimal v) =>
        v switch
        {
            0m => "zero",
            < 0m => "neg",
            > 100m => "big",
            1m or 5m => "small",
            _ => "mid",
        };

    public static string SwitchExpression() => string.Join(",", Values.Select(Classify));

    static string ConstantSwitch(decimal v)
    {
        switch (v)
        {
            case 0m:
                return "zero";
            case 1m:
                return "one";
            case 100m:
                return "hundred";
            default:
                return "other";
        }
    }

    public static string ConstantSwitchStatement() =>
        string.Join(",", Values.Select(ConstantSwitch));

    static string MixedSwitch(decimal v)
    {
        switch (v)
        {
            case 0m:
                return "zero";
            case > 100m:
                return "big";
            default:
                return "other";
        }
    }

    public static string MixedSwitchStatement() => string.Join(",", Values.Select(MixedSwitch));

    public static string Nullable()
    {
        decimal?[] values = [null, 0m, 5m, 200m];
        return string.Join("", values.Select(v => B(v is 0m)))
            + "|"
            + string.Join("", values.Select(v => B(v is > 100m)))
            + "|"
            + string.Join("", values.Select(v => B(v is not 0m)));
    }

    public static string ObjectInput()
    {
        object?[] values = [null, 0m, 5m, 200m, 0, "0", 0.0];
        return string.Join("", values.Select(o => B(o is 0m)))
            + "|"
            + string.Join("", values.Select(o => B(o is > 100m)));
    }

    static string ObjectSwitch(object? o)
    {
        switch (o)
        {
            case 0m:
                return "zero";
            case 5m:
                return "five";
            default:
                return "other";
        }
    }

    public static string ObjectSwitchStatement()
    {
        object?[] values = [null, 0m, 5m, 0, "5"];
        return string.Join(",", values.Select(ObjectSwitch));
    }

    public static string PropertyPattern() =>
        string.Join("", Values.Select(v => B(new Amount(v) is { Value: 0m or > 100m })));
}
