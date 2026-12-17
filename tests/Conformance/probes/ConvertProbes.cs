namespace Conformance;

/// <summary>
/// <c>Convert</c> follow-ups of #515: <c>Convert.ToDecimal</c> of a 64-bit
/// integer, and <c>Convert.ToInt64(object)</c> over a boxed <c>char</c>, which
/// parses its text because a <c>char</c> is a string at run time.
/// </summary>
public static class ConvertProbes
{
    static string P(Func<string> f)
    {
        try
        {
            return f();
        }
        catch (Exception e)
        {
            return ProbeUtil.Kind(e);
        }
    }

    private static string Int64ToDecimal(long value) => Convert.ToDecimal(value).ToString();

    private static string UInt64ToDecimal(ulong value) => Convert.ToDecimal(value).ToString();

    private static string Int64FromBox(object value) => P(() => Convert.ToInt64(value).ToString());

    private static string UInt64FromBox(object value) =>
        P(() => Convert.ToUInt64(value).ToString());

    public static string SixtyFourBitsToDecimal() =>
        Int64ToDecimal(long.MinValue)
        + "|"
        + Int64ToDecimal(9007199254740993L)
        + "|"
        + UInt64ToDecimal(ulong.MaxValue)
        + "|"
        + Convert.ToDecimal(long.MinValue).ToString();

    public static string BoxedCharToInt64() => Int64FromBox('5') + "|" + Int64FromBox('A');

    public static string BoxedCharToUInt64() => UInt64FromBox('5') + "|" + UInt64FromBox('A');
}
