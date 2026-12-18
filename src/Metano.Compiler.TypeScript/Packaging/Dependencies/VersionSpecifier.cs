using System.Globalization;
using System.Numerics;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Metano.Packaging.Dependencies;

/// <summary>
/// An npm version specifier (<c>^0.10.0</c>, <c>~1.2</c>, <c>workspace:*</c>). Specifiers
/// order by the first version number each one names, a release above its prerelease, and
/// then ordinally, so any two distinct specifiers have one order. A specifier without a
/// number sorts lowest.
/// </summary>
[JsonConverter(typeof(VersionSpecifierJsonConverter))]
public readonly partial record struct VersionSpecifier : IComparable<VersionSpecifier>
{
    private VersionSpecifier(string value) => Value = value;

    public string Value { get; }

    /// <summary>Whether this is a <c>^x.y.z</c> range of a release.</summary>
    public bool IsStableCaret => StableCaretPattern().IsMatch(Value);

    public static VersionSpecifier From(string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(value);

        return new VersionSpecifier(value);
    }

    public static implicit operator string(VersionSpecifier self) => self.Value;

    public int CompareTo(VersionSpecifier other)
    {
        var numberOrder = CompareNumbers(other);

        if (numberOrder != 0)
            return numberOrder;

        // The other side's prerelease first, so that a release sorts above its prerelease.
        var stabilityOrder = other.IsPrerelease().CompareTo(IsPrerelease());

        return stabilityOrder != 0 ? stabilityOrder : string.CompareOrdinal(Value, other.Value);
    }

    /// <summary>Compares the version numbers alone, a missing part counting as zero.</summary>
    public int CompareNumbers(VersionSpecifier other)
    {
        var parts = NumberParts();
        var otherParts = other.NumberParts();

        if (parts.Count == 0 || otherParts.Count == 0)
            return parts.Count.CompareTo(otherParts.Count);

        var length = Math.Max(parts.Count, otherParts.Count);

        for (var index = 0; index < length; index++)
        {
            var comparison = PartAt(parts, index).CompareTo(PartAt(otherParts, index));

            if (comparison != 0)
                return comparison;
        }

        return 0;
    }

    public override string ToString() => Value;

    private bool IsPrerelease()
    {
        var number = VersionNumberPattern().Match(Value);
        var end = number.Index + number.Length;

        return number.Success && end < Value.Length && Value[end] == '-';
    }

    private List<BigInteger> NumberParts() =>
        [
            .. VersionNumberPattern()
                .Match(Value)
                .Value.Split('.', StringSplitOptions.RemoveEmptyEntries)
                .Select(part => BigInteger.Parse(part, CultureInfo.InvariantCulture)),
        ];

    private static BigInteger PartAt(List<BigInteger> parts, int index) =>
        index < parts.Count ? parts[index] : BigInteger.Zero;

    [GeneratedRegex(@"[0-9]+(\.[0-9]+)*")]
    private static partial Regex VersionNumberPattern();

    [GeneratedRegex(@"^\^[0-9]+\.[0-9]+\.[0-9]+$")]
    private static partial Regex StableCaretPattern();
}
