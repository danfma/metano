using Metano.Packaging.Dependencies;

namespace Metano;

/// <summary>The polyfill imported by emitted Temporal types and values (#865).
/// The version mirrors metano-runtime/package.json; regression tests enforce that contract.</summary>
public static class TemporalPackageDependency
{
    public const string PackageName = "@js-temporal/polyfill";

    public const string RequiredVersion = "^0.5.1";

    /// <summary>Refresh only older stable caret ranges; never downgrade a consumer's range.</summary>
    public static bool ShouldUpgradeSpecifier(string? specifier, string requiredSpecifier)
    {
        if (string.IsNullOrEmpty(specifier))
            return false;

        var existing = VersionSpecifier.From(specifier);
        var required = VersionSpecifier.From(requiredSpecifier);

        return existing.IsStableCaret
            && required.IsStableCaret
            && existing.CompareNumbers(required) < 0;
    }
}
