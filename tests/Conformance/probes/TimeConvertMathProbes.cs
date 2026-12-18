namespace Conformance;

/// <summary>
/// The <c>TimeSpan</c>, <c>DateTimeOffset</c>, <c>Math</c> and <c>Convert</c> members of #686,
/// with the edges where Temporal or JavaScript differ from .NET.
/// </summary>
public static class TimeConvertMathProbes
{
    static string P<T>(Func<T> f)
    {
        try
        {
            return "" + f();
        }
        catch (Exception e)
        {
            return ProbeUtil.Kind(e);
        }
    }

    public static string TimeSpanTotals()
    {
        var t = TimeSpan.FromTicks(-1234567890123L);
        var max = new TimeSpan(long.MaxValue);
        var min = new TimeSpan(long.MinValue);

        return t.TotalDays
            + "|"
            + t.TotalHours
            + "|"
            + t.TotalMinutes
            + "|"
            + t.TotalSeconds
            + "|"
            + t.TotalMilliseconds
            + "|"
            + t.TotalMicroseconds
            + "|"
            + t.TotalNanoseconds
            + "|"
            + max.TotalMilliseconds
            + "|"
            + min.TotalMilliseconds
            + "|"
            + max.TotalSeconds
            + "|"
            + max.TotalNanoseconds
            + "|"
            + TimeSpan.Zero.TotalDays;
    }

    public static string TimeSpanMultiUnit() =>
        TimeSpan.FromDays(1, 2).Ticks
        + "|"
        + TimeSpan.FromDays(1, 2, 3, 4, 5, 6).Ticks
        + "|"
        + TimeSpan.FromHours(2, 30).Ticks
        + "|"
        + TimeSpan.FromHours(-1, 30, 1, 2, 3).Ticks
        + "|"
        + TimeSpan.FromMinutes(1, 30).Ticks
        + "|"
        + TimeSpan.FromSeconds(1, 500, 7).Ticks
        + "|"
        + TimeSpan.FromMilliseconds(1, 500).Ticks
        + "|"
        + TimeSpan.FromSeconds(seconds: 1, microseconds: 5).Ticks
        + "|"
        + TimeSpan.FromSeconds(milliseconds: 5, seconds: 1).Ticks
        + "|"
        + TimeSpan.FromDays(1, minutes: 5).Ticks;

    public static string TimeSpanMultiUnitOverflow() =>
        P(() => TimeSpan.FromDays(int.MaxValue, 0).Ticks)
        + "|"
        + P(() => TimeSpan.FromHours(1, long.MaxValue).Ticks)
        + "|"
        + P(() => TimeSpan.FromSeconds(long.MinValue, 1).Ticks)
        + "|"
        + P(() => TimeSpan.FromSeconds(long.MaxValue, long.MinValue).Ticks);

    public static string OffsetMembers()
    {
        var before = new DateTimeOffset(1969, 12, 31, 23, 59, 59, 500, TimeSpan.Zero);
        var west = new DateTimeOffset(2024, 12, 31, 23, 30, 0, TimeSpan.FromMinutes(-90));
        var utc = west.UtcDateTime;

        return before.ToUnixTimeSeconds()
            + "|"
            + before.ToUnixTimeMilliseconds()
            + "|"
            + west.Offset.TotalMinutes
            + "|"
            + west.Offset.Hours
            + "|"
            + west.Offset.Minutes
            + "|"
            + utc.Year
            + "-"
            + utc.Month
            + "-"
            + utc.Day
            + " "
            + utc.Hour
            + ":"
            + utc.Minute
            + "|"
            + west.ToUnixTimeSeconds()
            + "|"
            + (west.ToUnixTimeSeconds() + 1L)
            + "|"
            + DateTimeOffset.UtcNow.Offset.Ticks;
    }

    public static string LiftedReads()
    {
        TimeSpan? span = TimeSpan.FromHours(1, 30);
        TimeSpan? noSpan = null;
        DateTimeOffset? offset = new DateTimeOffset(1969, 12, 31, 23, 59, 59, 999, TimeSpan.Zero);
        DateTimeOffset? noOffset = null;

        return span?.TotalMinutes
            + "|"
            + noSpan?.TotalSeconds
            + "|"
            + offset?.ToUnixTimeSeconds()
            + "|"
            + offset?.Offset.TotalHours
            + "|"
            + offset?.UtcDateTime.Year
            + "|"
            + noOffset?.ToUnixTimeMilliseconds();
    }

    public static string NamedFactoryOrder()
    {
        var seen = "";

        long Next(string name, long value)
        {
            seen += name;

            return value;
        }

        var span = TimeSpan.FromMinutes(seconds: Next("s", 30), minutes: Next("m", 2));

        return seen + "|" + span.TotalSeconds;
    }

    public static string MathConstants() => Math.PI + "|" + Math.E + "|" + Math.Tau;

    public static string ConvertStrings()
    {
        string? missing = null;

        return P(() => Convert.ToSByte("-128"))
            + "|"
            + P(() => Convert.ToByte("256"))
            + "|"
            + P(() => Convert.ToInt16(" 12 "))
            + "|"
            + P(() => Convert.ToUInt16("-1"))
            + "|"
            + P(() => Convert.ToInt32("2147483648"))
            + "|"
            + P(() => Convert.ToUInt32("4294967295"))
            + "|"
            + P(() => Convert.ToInt32("1.0"))
            + "|"
            + P(() => Convert.ToInt32(""))
            + "|"
            + Convert.ToInt32(missing)
            + "|"
            + Convert.ToByte(missing)
            + "|"
            + Convert.ToSingle(missing)
            + "|"
            + P(() => Convert.ToSingle("1.5"))
            + "|"
            + P(() => Convert.ToSingle("x"))
            + "|"
            + Convert.ToBoolean(missing)
            + "|"
            + P(() => Convert.ToBoolean(" FALSE "))
            + "|"
            + P(() => Convert.ToBoolean("1"))
            + "|"
            + P(() =>
                Convert.ToInt32("7", System.Globalization.CultureInfo.InvariantCulture)
                + Convert.ToInt32(missing, System.Globalization.CultureInfo.InvariantCulture)
            )
            + "|"
            + Convert.ToBoolean("true", System.Globalization.CultureInfo.InvariantCulture);
    }

    public static string SingleRounding()
    {
        float.TryParse("1.00000005960464477539062500000001", out var above);

        return (double)above
            + "|"
            + (double)float.Parse("1.000000059604644775390625")
            + "|"
            + (double)float.Parse("1.00000017881393432617187499999999")
            + "|"
            + (double)Convert.ToSingle("-1.00000005960464477539062500000001")
            + "|"
            + (double)Convert.ToSingle("1,000.000030517578125000000001")
            + "|"
            + (double)float.Parse("340282356779733661637539395458142568447");
    }
}
