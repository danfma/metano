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
