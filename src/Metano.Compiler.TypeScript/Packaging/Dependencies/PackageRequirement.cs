using System.Text.Json.Serialization;

namespace Metano.Packaging.Dependencies;

/// <summary>
/// The versions one npm package was required at: the ones declared in C# (a
/// <c>Version</c> on <c>[ExportFromBcl]</c>, <c>[Import]</c> or <c>[EmitPackage]</c>) and
/// the one the transpiler carries for a package it imports by itself (the Temporal
/// polyfill). A declared version wins over the built-in one and, among disagreeing
/// declared versions, the highest wins, so the written version never depends on which
/// worker thread recorded first. A requirement names at least one version.
/// </summary>
public sealed record PackageRequirement
{
    [JsonConstructor]
    private PackageRequirement(
        IReadOnlyList<VersionSpecifier> declaredVersions,
        VersionSpecifier? builtInVersion
    )
    {
        if (declaredVersions is not { Count: > 0 } && builtInVersion is null)
            throw new ArgumentException("A package requirement names at least one version.");

        // Every path in, the group cache included, gets the same order.
        DeclaredVersions = [.. (declaredVersions ?? []).Distinct().OrderDescending()];
        BuiltInVersion = builtInVersion;
    }

    /// <summary>Distinct declared specifiers, highest first.</summary>
    public IReadOnlyList<VersionSpecifier> DeclaredVersions { get; }

    /// <summary>The transpiler's own specifier, when it requires one.</summary>
    public VersionSpecifier? BuiltInVersion { get; }

    /// <summary>The specifier <c>package.json</c> receives.</summary>
    [JsonIgnore]
    public VersionSpecifier WrittenVersion =>
        DeclaredVersions is [var highest, ..] ? highest : BuiltInVersion.GetValueOrDefault();

    [JsonIgnore]
    public bool HasConflictingDeclarations => DeclaredVersions.Count > 1;

    public PackageRequirement Merge(PackageRequirement other) =>
        new(
            [.. DeclaredVersions, .. other.DeclaredVersions],
            BuiltInVersion ?? other.BuiltInVersion
        );

    public PackageVersionConflict ConflictFor(string packageName) =>
        new(packageName, DeclaredVersions, WrittenVersion);

    public static PackageRequirement Declared(string version) =>
        new([VersionSpecifier.From(version)], null);

    public static PackageRequirement BuiltIn(string version) =>
        new([], VersionSpecifier.From(version));
}
