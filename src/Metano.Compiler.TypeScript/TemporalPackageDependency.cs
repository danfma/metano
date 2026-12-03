namespace Metano;

/// <summary>The polyfill imported by emitted Temporal types and values (#865).
/// The version mirrors metano-runtime/package.json; regression tests enforce that contract.</summary>
public static class TemporalPackageDependency
{
    public const string PackageName = "@js-temporal/polyfill";

    public const string VersionSpecifier = "^0.5.1";
}
