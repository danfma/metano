using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;

namespace Metano;

/// <summary>The polyfill imported by emitted Temporal types and values (#865).
/// The version mirrors metano-runtime/package.json; regression tests enforce that contract.</summary>
public static partial class TemporalPackageDependency
{
    public const string PackageName = "@js-temporal/polyfill";

    public const string VersionSpecifier = "^0.5.1";

    /// <summary>Refresh only older stable caret ranges; never downgrade a consumer's range.</summary>
    public static bool ShouldUpgradeSpecifier(string? specifier, string requiredSpecifier)
    {
        if (
            specifier is null
            || !StableCaretSpecifier().IsMatch(specifier)
            || !StableCaretSpecifier().IsMatch(requiredSpecifier)
        )
            return false;

        var existing = specifier[1..].Split('.');
        var required = requiredSpecifier[1..].Split('.');

        for (var index = 0; index < required.Length; index++)
        {
            var comparison = BigInteger
                .Parse(existing[index], CultureInfo.InvariantCulture)
                .CompareTo(BigInteger.Parse(required[index], CultureInfo.InvariantCulture));

            if (comparison != 0)
                return comparison < 0;
        }

        return false;
    }

    [GeneratedRegex(@"^\^[0-9]+\.[0-9]+\.[0-9]+$")]
    private static partial Regex StableCaretSpecifier();
}
