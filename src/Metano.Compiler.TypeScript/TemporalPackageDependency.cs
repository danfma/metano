using System.Text.RegularExpressions;

namespace Metano;

/// <summary>The polyfill imported by emitted Temporal types and values (#865).
/// The version mirrors metano-runtime/package.json; regression tests enforce that contract.</summary>
public static partial class TemporalPackageDependency
{
    public const string PackageName = "@js-temporal/polyfill";

    public const string VersionSpecifier = "^0.5.1";

    /// <summary>Only a stable caret range has the shape this writer produces.</summary>
    public static bool IsOwnSpecifier(string? specifier) =>
        specifier is not null && StableCaretSpecifier().IsMatch(specifier);

    [GeneratedRegex(@"^\^\d+\.\d+\.\d+$")]
    private static partial Regex StableCaretSpecifier();
}
