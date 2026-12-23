using Metano.Annotations;
using Metano.Compiler;
using Metano.Compiler.Extraction;
using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.TypeScript.Transformation;

/// <summary>
/// Builds an <see cref="IrTypeOriginResolver"/> backed by the IR's
/// <see cref="IrCompilation.CrossAssemblyOrigins"/> map (carried through
/// <see cref="TypeMappingContext.CrossAssemblyOrigins"/>). The resolver:
/// <list type="bullet">
///   <item>Returns the frontend-built <see cref="IrTypeOrigin"/> when the type
///   lives in another transpilable assembly that declared <c>[EmitPackage]</c>
///   for this target.</item>
///   <item>Falls back to the source assembly's MSBuild
///   <see cref="IAssemblySymbol.Identity"/> version when the IR origin's
///   <see cref="IrTypeOrigin.VersionHint"/> is null, so the package.json writer
///   still pins a deterministic dependency range.</item>
///   <item>Marks a type of a referenced project that is no package
///   (<see cref="IrTypeOrigin.MissingPackageFor"/>). The import collector reports MS0007
///   for a marked reference left in a finished module.</item>
/// </list>
/// </summary>
public static class IrTypeOriginResolverFactory
{
    public static IrTypeOriginResolver Create(
        TypeMappingContext ctx,
        IAssemblySymbol? currentAssembly
    ) =>
        named =>
        {
            var key = named.OriginalDefinition;
            var stableKey = OriginKeyOf(named);

            if (!ctx.CrossAssemblyOrigins.TryGetValue(stableKey, out var origin))
                return IsImportedFromNoPackage(ctx, key, currentAssembly)
                    ? new IrTypeOrigin(PackageId: "", MissingPackageFor: named.ToDisplayString())
                    : null;

            // Record the version hint so package.json dependencies stay accurate
            // even when the IR path (rather than the legacy TypeMapper) is used.
            // Prefer the explicit [EmitPackage(Version=...)] override; otherwise
            // read the source assembly's MSBuild Identity through Roslyn — that
            // fallback can't move onto the IR until the frontend is target-aware.
            //
            // Resolving a type is NOT the same as importing it: a type from an
            // [EmitPackage] assembly can erase completely (JSX native element,
            // [NoContainer] facade, [External] base), in which case no import is
            // emitted and the package must not land in dependencies. So this only
            // stages a *candidate*; the import collector confirms it via
            // ConfirmCrossPackageDependency when it actually emits the import line.
            if (origin.VersionHint is { Length: > 0 } versionHint)
                ctx.CrossPackageVersionHints[origin.PackageId] = versionHint;
            else if (key.ContainingAssembly is { } sourceAsm)
                ctx.CrossPackageVersionHints[origin.PackageId] =
                    RoslynTypeQueries.FormatAssemblyVersion(sourceAsm);

            return origin;
        };

    /// <summary>
    /// <see cref="Create"/>'s lookup of a package origin without its side effect: it records
    /// no version hint and marks no type of a project that is no package, for a pass that
    /// reads a type's shape without emitting it (spec 013's claim pass).
    /// </summary>
    public static IrTypeOriginResolver CreateUnrecorded(TypeMappingContext ctx) =>
        named => ctx.CrossAssemblyOrigins.GetValueOrDefault(OriginKeyOf(named));

    /// <summary>
    /// Whether a reference to <paramref name="type"/> would have to import from a referenced
    /// project that is no package. The assembly is compared as a symbol first: the current
    /// one may bear the name of a referenced one. A type <c>[Ignore]</c> removes is reported
    /// as MS0013. An <c>[Import]</c> type is no exception: its binding is read from
    /// packages only, so the module it names is not imported from here.
    /// </summary>
    private static bool IsImportedFromNoPackage(
        TypeMappingContext ctx,
        INamedTypeSymbol type,
        IAssemblySymbol? currentAssembly
    ) =>
        type.ContainingAssembly is { } assembly
        && !SymbolEqualityComparer.Default.Equals(assembly, currentAssembly)
        && ctx.AssembliesNeedingEmitPackage.Contains(assembly.Name)
        && !IsIgnored(type);

    private static bool IsIgnored(INamedTypeSymbol type) =>
        type.HasIgnore(TargetLanguage.TypeScript)
        || type.ContainingType is { } container && IsIgnored(container);

    private static string OriginKeyOf(INamedTypeSymbol named) =>
        named.OriginalDefinition.GetCrossAssemblyOriginKey();
}
