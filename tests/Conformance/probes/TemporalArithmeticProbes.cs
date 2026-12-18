using Metano.Annotations;

namespace Conformance;

public static class TemporalArithmeticProbes
{
    public static string TypedEquality() =>
        new DateOnly(2024, 1, 1).Equals(new DateOnly(2024, 1, 1)).ToString()
        + "|"
        + new TimeOnly(1, 2).Equals(new TimeOnly(1, 3)).ToString()
        + "|"
        + new DateTime(2024, 1, 1).Equals(new DateTime(2024, 1, 1)).ToString();

    public static string DateTimeUpperFractionalEdge()
    {
        try
        {
            return new DateTime(1, 1, 1).AddDays(3652058.5).Ticks.ToString();
        }
        catch (ArgumentOutOfRangeException)
        {
            return "ArgumentOutOfRangeException";
        }
    }

    public static string DateTimeUpperHourEdge()
    {
        try
        {
            return new DateTime(1, 1, 1).AddHours(87649415.5).Ticks.ToString();
        }
        catch (ArgumentOutOfRangeException)
        {
            return "ArgumentOutOfRangeException";
        }
    }

    public static string DateTimeLastAdmittedDay() =>
        new DateTime(1, 1, 1).AddDays(3652058).Ticks.ToString();

    public static string OffsetDstExactDay()
    {
        var value = InDstZone(new DateTimeOffset(2024, 3, 9, 12, 0, 0, TimeSpan.FromHours(-5)));

        return value.AddDays(1).Subtract(value).Ticks.ToString();
    }

    [Emit("$0.withTimeZone('America/New_York')")]
    private static DateTimeOffset InDstZone(DateTimeOffset value) => value;

    public static string OffsetDstOperators()
    {
        var value = InDstZone(new DateTimeOffset(2024, 3, 9, 12, 0, 0, TimeSpan.FromHours(-5)));

        return (value + TimeSpan.FromDays(1)).Hour.ToString()
            + "|"
            + (value.AddMonths(1) - value).Ticks.ToString();
    }

    public static string DateTimeOperators()
    {
        var start = new DateTime(2024, 2, 28, 12, 0, 0);
        var later = start + TimeSpan.FromHours(36);
        var earlier = start - TimeSpan.FromTicks(1);

        return later.Ticks.ToString()
            + "|"
            + earlier.Ticks.ToString()
            + "|"
            + (later - earlier).Ticks.ToString();
    }

    public static string OffsetOperators()
    {
        var start = new DateTimeOffset(2024, 3, 1, 1, 0, 0, TimeSpan.FromHours(2));
        var utc = new DateTimeOffset(2024, 2, 29, 23, 0, 0, TimeSpan.Zero);
        var later = start + TimeSpan.FromHours(1);

        return (later - utc).Ticks.ToString()
            + "|"
            + (start - TimeSpan.FromDays(1)).Day.ToString()
            + "|"
            + (start == utc).ToString()
            + (start != utc).ToString()
            + (later == utc).ToString();
    }

    public static string TimeOperators() =>
        (new TimeOnly(1, 0) - new TimeOnly(23, 30)).Ticks.ToString()
        + "|"
        + (new TimeOnly(23, 30) - new TimeOnly(1, 0)).Ticks.ToString();

    public static string SpanOperators()
    {
        var span = TimeSpan.FromTicks(15);
        var other = TimeSpan.FromTicks(4);

        return (span + other).Ticks.ToString()
            + "|"
            + (span - other).Ticks.ToString()
            + "|"
            + (-span).Ticks.ToString()
            + "|"
            + (+span).Ticks.ToString()
            + "|"
            + (span * 0.5).Ticks.ToString()
            + "|"
            + (2.5 * span).Ticks.ToString()
            + "|"
            + (span / 2.0).Ticks.ToString()
            + "|"
            + (span / other).ToString();
    }

    public static string OperatorEquality()
    {
        var date = new DateOnly(2024, 1, 1);
        var time = new TimeOnly(1, 2);
        var stamp = new DateTime(2024, 1, 1);
        var span = TimeSpan.FromMinutes(60);

        return (date == new DateOnly(2024, 1, 1)).ToString()
            + (date != new DateOnly(2024, 1, 1)).ToString()
            + (time == new TimeOnly(1, 3)).ToString()
            + (stamp == new DateTime(2024, 1, 1)).ToString()
            + (span == TimeSpan.FromHours(1)).ToString()
            + (span != TimeSpan.FromHours(1)).ToString();
    }

    public static string LiftedOperators()
    {
        DateTime? missing = null;
        DateTime? stamp = new DateTime(2024, 1, 1);
        TimeSpan? span = TimeSpan.FromHours(1);

        return (missing + span == null).ToString()
            + (missing == stamp).ToString()
            + (missing == null).ToString()
            + (stamp != null).ToString()
            + (stamp + span)!.Value.Ticks.ToString();
    }

    public static string CompoundOperators()
    {
        var stamp = new DateTime(2024, 1, 1);
        stamp += TimeSpan.FromDays(2);
        stamp -= TimeSpan.FromHours(1);

        var span = TimeSpan.FromHours(1);
        span += TimeSpan.FromMinutes(30);
        span -= TimeSpan.FromMinutes(15);
        span *= 2.0;
        span /= 5.0;

        return stamp.Ticks.ToString() + "|" + span.Ticks.ToString();
    }

    public static string CalendarClamp() =>
        $"{new DateOnly(2024, 1, 31).AddMonths(1):O}"
        + "|"
        + $"{new DateOnly(2024, 2, 29).AddYears(-1):O}"
        + "|"
        + $"{new DateOnly(2024, 3, 1).AddDays(-1):O}";

    public static string DateTimeFraction() =>
        new DateTime(2024, 1, 31)
            .AddMonths(1)
            .AddDays(0.5)
            .AddHours(-0.25)
            .AddMinutes(0.5)
            .AddSeconds(0.25)
            .AddMilliseconds(0.5)
            .AddMicroseconds(0.5)
            .AddTicks(1)
            .Ticks.ToString();

    public static string DateTimeNaN() =>
        new DateTime(2024, 1, 1).AddDays(double.NaN).Ticks.ToString();

    public static string OffsetCalendar() =>
        new DateTimeOffset(2024, 1, 31, 23, 0, 0, TimeSpan.FromHours(2))
            .AddMonths(1)
            .AddYears(-1)
            .AddDays(0.5)
            .Day.ToString();

    public static string TimeWrap() =>
        new TimeOnly(23, 30).AddHours(1.5).AddMinutes(-30).Minute.ToString();

    public static string SpanArithmetic() =>
        TimeSpan.FromTicks(15).Multiply(0.5).Negate().Duration().Ticks.ToString();

    public static string SpanDifference() =>
        TimeSpan
            .FromTicks(9007199254740993)
            .Subtract(TimeSpan.FromTicks(9007199254740992))
            .Add(TimeSpan.FromTicks(2))
            .Divide(2.0)
            .Ticks.ToString();

    public static string DateDifference() =>
        new DateTime(2024, 3, 1).Subtract(new DateTime(2024, 2, 29)).Ticks.ToString();

    public static string OffsetDifference() =>
        new DateTimeOffset(2024, 3, 1, 1, 0, 0, TimeSpan.FromHours(2))
            .Subtract(new DateTimeOffset(2024, 2, 29, 23, 0, 0, TimeSpan.Zero))
            .Ticks.ToString();

    public static string SpanOverflow()
    {
        try
        {
            return TimeSpan.FromTicks(long.MinValue).Negate().Ticks.ToString();
        }
        catch (OverflowException)
        {
            return "OverflowException";
        }
    }

    public static string CalendarRange()
    {
        try
        {
            return $"{new DateOnly(9999, 12, 31).AddDays(1):O}";
        }
        catch (ArgumentOutOfRangeException)
        {
            return "ArgumentOutOfRangeException";
        }
    }
}
