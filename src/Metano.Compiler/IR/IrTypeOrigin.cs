namespace Metano.Compiler.IR;

/// <summary>
/// Identifies the cross-assembly origin of a type. This is a logical package identifier,
/// not a target-specific import path. Each backend resolves this to its own module/import
/// system (e.g., TypeScript: <c>import from "package/subpath"</c>,
/// Dart: <c>import 'package:name/path.dart'</c>).
/// </summary>
/// <param name="PackageId">Logical package identifier (from <c>[EmitPackage]</c>).</param>
/// <param name="Namespace">Namespace of the referenced type (C# namespace hierarchy).</param>
/// <param name="AssemblyRootNamespace">Root namespace of the producing assembly; backends
/// combine this with <see cref="Namespace"/> to compute a package-relative path for imports.</param>
/// <param name="VersionHint">Version specifier, if declared. Backends use this for
/// dependency manifest generation (e.g., <c>package.json</c>).</param>
/// <param name="PackageSubpathRoot">The producing package's validated
/// <c>[EmitPackage(SubpathRoot = …)]</c>; <see cref="Compiler.PackageSubpathRoot.None"/> (the default) when it declares none. Backends that shorten their
/// package's public subpaths with it apply the same mapping to consumer imports.</param>
/// <param name="MissingPackageFor">Set for a type of a referenced project that is no
/// package, to the name MS0007 reports. Such an origin names no package: a backend reports
/// it where the import of a reference left in a module would be written.</param>
public sealed record IrTypeOrigin(
    string PackageId,
    string? Namespace = null,
    string? AssemblyRootNamespace = null,
    string? VersionHint = null,
    PackageSubpathRoot PackageSubpathRoot = default,
    string? MissingPackageFor = null
)
{
    /// <summary>
    /// Whether an import can be written from this origin. <c>false</c> for a type of a
    /// referenced project that is no package (<see cref="WithoutPackage"/>).
    /// </summary>
    public bool NamesPackage => MissingPackageFor is null;

    /// <summary>
    /// The origin of a type of a referenced project that is no package: it carries no
    /// package id, only the <paramref name="typeName"/> MS0007 reports.
    /// </summary>
    public static IrTypeOrigin WithoutPackage(string typeName) =>
        new(PackageId: "", MissingPackageFor: typeName);
}
