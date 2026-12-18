using System.Globalization;

namespace Conformance;

/// <summary>
/// The <c>nint</c> / <c>nuint</c> members that reuse the <c>long</c> / <c>ulong</c>
/// mappings (spec 012 FR-005, #560). Metano defines both as 64-bit (DECIDED-2), and the
/// recorded .NET host is 64-bit, so the ranges match.
/// </summary>
public static class NativeIntegerMemberProbes
{
    public static string NativeEquals() => EqualsOf(5, 5, -5, 7, 8);

    public static string NativeCompareTo()
    {
        nint a = -3;
        nint b = 4;
        nuint u = 9;
        nuint v = 9;

        return a.CompareTo(b) + "," + b.CompareTo(a) + "," + u.CompareTo(v);
    }

    public static string NativeToString()
    {
        nint a = -1234567;
        nuint u = 255;

        return a.ToString("N0")
            + "|"
            + u.ToString("X4", CultureInfo.InvariantCulture)
            + "|"
            + a.ToString(CultureInfo.InvariantCulture)
            + "|"
            + u.ToString(CultureInfo.InvariantCulture);
    }

    public static string NativeParse() =>
        nint.Parse("-9223372036854775808")
        + ","
        + nint.Parse("7fffffffffffffff", NumberStyles.HexNumber)
        + ","
        + nint.Parse(" 42 ", CultureInfo.InvariantCulture)
        + ","
        + nint.Parse("1,234", NumberStyles.Integer | NumberStyles.AllowThousands, null);

    public static string NativeUnsignedParse() =>
        nuint.Parse("18446744073709551615")
        + ","
        + nuint.Parse("ff", NumberStyles.HexNumber)
        + ","
        + nuint.Parse("12,345", NumberStyles.Number, CultureInfo.InvariantCulture);

    public static string NativeParseErrors() =>
        Safe(() => nint.Parse("9223372036854775808"))
        + ";"
        + Safe(() => nuint.Parse("-1"))
        + ";"
        + Safe(() => nint.Parse("12abc"));

    public static string NativeTryParse()
    {
        var parsed = nint.TryParse("-77", out var a);
        var overflow = nint.TryParse("9223372036854775808", out var b);
        var hex = nint.TryParse("1f", NumberStyles.HexNumber, null, out var c);
        var unsigned = nuint.TryParse("18446744073709551615", out var u);
        var negative = nuint.TryParse("-1", CultureInfo.InvariantCulture, out var v);

        return parsed
            + ":"
            + a
            + ","
            + overflow
            + ":"
            + b
            + ","
            + hex
            + ":"
            + c
            + ","
            + unsigned
            + ":"
            + u
            + ","
            + negative
            + ":"
            + v;
    }

    public static string NativeStatics()
    {
        nint a = -9;
        nint b = 4;
        var (quotient, remainder) = nint.DivRem(a, b);

        return nint.Abs(a)
            + ","
            + nint.Max(a, b)
            + ","
            + nint.Min(a, b)
            + ","
            + nint.Sign(a)
            + ","
            + quotient
            + ","
            + remainder;
    }

    public static string NativeUnsignedStatics()
    {
        nuint u = 17;
        nuint v = 5;
        var (quotient, remainder) = nuint.DivRem(u, v);

        return nuint.Max(u, v)
            + ","
            + nuint.Min(u, v)
            + ","
            + nuint.Sign(u)
            + ","
            + quotient
            + ","
            + remainder;
    }

    public static string NativeStaticErrors() =>
        Safe(() => nint.Abs(nint.MinValue))
        + ";"
        + Safe(() => nint.DivRem(1, 0).Quotient)
        + ";"
        + Safe(() => nuint.DivRem(1, 0).Remainder);

    public static string NativeConvert()
    {
        nint a = 300;
        nuint u = 5;

        return Convert.ToInt32(a)
            + ","
            + Convert.ToUInt64(u)
            + ","
            + Convert.ToDouble(a)
            + ","
            + Safe(() => Convert.ToByte(a));
    }

    static string Safe<T>(Func<T> body)
    {
        try
        {
            return "" + body();
        }
        catch (Exception exception)
        {
            return exception.GetType().Name + ":" + exception.Message.Replace("\n", "|");
        }
    }

    // Parameters, not locals: TypeScript rejects `===` between two distinct literal types.
    static string EqualsOf(nint a, nint b, nint c, nuint u, nuint v)
    {
        object boxed = a;

        return a.Equals(b) + "," + a.Equals(c) + "," + u.Equals(v) + "," + a.Equals(boxed);
    }
}
