using Metano.Annotations;

namespace Conformance;

[Transpile]
[StringEnum]
public enum SePriority
{
    Low,
    Mid,
    High,
}

[Transpile]
[StringEnum]
public enum SeGap
{
    Top = 5,
    Bottom = 1,
    Middle = 3,
}

/// <summary>
/// Relational patterns over a <c>[StringEnum]</c> follow the members' underlying values
/// (#876), not the emitted strings, across <c>is</c>, <c>and</c> / <c>or</c>
/// combinations, switch expressions, switch statements and nullable and
/// <c>object</c> inputs.
/// </summary>
public static class StringEnumPatternProbes
{
    static readonly SePriority[] Priorities = [SePriority.Low, SePriority.Mid, SePriority.High];

    static readonly SeGap[] Gaps = [SeGap.Bottom, SeGap.Middle, SeGap.Top];

    static string B(bool value) => value ? "T" : "F";

    static string EachPriority(Func<SePriority, bool> test) =>
        string.Join("", Priorities.Select(p => B(test(p))));

    static string EachGap(Func<SeGap, bool> test) => string.Join("", Gaps.Select(g => B(test(g))));

    public static string Relational() =>
        EachPriority(p => p is > SePriority.Low)
        + "|"
        + EachPriority(p => p is <= SePriority.Mid)
        + "|"
        + EachGap(g => g is < SeGap.Middle)
        + "|"
        + EachGap(g => g is > SeGap.Top);

    public static string Combined() =>
        EachGap(g => g is >= SeGap.Middle and <= SeGap.Top)
        + "|"
        + EachPriority(p => p is < SePriority.Mid or SePriority.High)
        + "|"
        + EachGap(g => g is not > SeGap.Bottom)
        + "|"
        + EachPriority(p => p is not SePriority.Low and <= SePriority.Mid);

    static int AfterLow(SePriority p)
    {
        if (p is SePriority.Low)
            return 0;

        return p is <= SePriority.Mid ? 1 : 2;
    }

    public static string AfterEarlierTest() => string.Join("", Priorities.Select(AfterLow));

    static string Classify(SePriority p) =>
        p switch
        {
            < SePriority.Mid => "low",
            >= SePriority.High => "high",
            _ => "mid",
        };

    public static string SwitchExpression() => string.Join(",", Priorities.Select(Classify));

    static string Place(SeGap g)
    {
        switch (g)
        {
            case <= SeGap.Bottom:
                return "bottom";
            case > SeGap.Middle:
                return "top";
            default:
                return "middle";
        }
    }

    public static string SwitchStatement() => string.Join(",", Gaps.Select(Place));

    public static string NullableInput()
    {
        SePriority?[] values = [null, SePriority.Low, SePriority.Mid, SePriority.High];

        return string.Join("", values.Select(p => B(p is > SePriority.Low)));
    }

    public static string ObjectInput()
    {
        object?[] values = [null, 2, SePriority.Low, SePriority.Mid, SePriority.High];

        return string.Join("", values.Select(o => B(o is > SePriority.Low)));
    }
}
