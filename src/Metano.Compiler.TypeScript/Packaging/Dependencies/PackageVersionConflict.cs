namespace Metano.Packaging.Dependencies;

/// <summary>A package whose C# declarations name more than one version.</summary>
/// <param name="PackageName">The npm package name.</param>
/// <param name="DeclaredVersions">The declared specifiers, highest first.</param>
/// <param name="WrittenVersion">The specifier <c>package.json</c> receives.</param>
public sealed record PackageVersionConflict(
    string PackageName,
    IReadOnlyList<VersionSpecifier> DeclaredVersions,
    VersionSpecifier WrittenVersion
);
