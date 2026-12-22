using Metano.Compiler.Extraction;
using Metano.Compiler.Frontend.Roslyn;
using Metano.Compiler.TypeScript.Bridge;
using Metano.Compiler.TypeScript.Transformation;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.TypeScript.Caching;

/// <summary>
/// The per-group cache input for calls into the overloaded module functions of a
/// project-referenced package (#961, ADR-0023). Such a call spells the fast path
/// the producer's barrel claimed, which follows the producer's parameter names,
/// while a group's closure covers the current assembly's types only: without this a
/// producer that renames a parameter leaves its consumers importing a name it no
/// longer exports. The signature is part of the entry, since an overload may take
/// another one's name. A metadata-only reference has no claims and adds nothing.
/// </summary>
internal static class ReferencedFastPathFingerprint
{
    /// <summary>The hash over every referenced fast path; empty when there is none.</summary>
    public static string Of(Compilation compilation, TsModuleFunctionClaims claims)
    {
        var entries = compilation
            .SourceModule.ReferencedAssemblySymbols.Where(ProjectReferenceSources.HasSource)
            .SelectMany(assembly =>
                TypeScriptTransformContext.EnumerateTopLevelStaticTypes(assembly.GlobalNamespace)
            )
            .Where(TsModuleFunctionClaims.IsModuleFunctionType)
            .SelectMany(type => EntriesOf(type, claims))
            .Order(StringComparer.Ordinal)
            .ToList();

        return entries.Count == 0 ? "" : FileMetadataExtractor.Sha256(string.Join("\n", entries));
    }

    private static IEnumerable<string> EntriesOf(
        INamedTypeSymbol type,
        TsModuleFunctionClaims claims
    ) =>
        claims
            .ClaimedNamesOf(type)
            .Where(claim => claim.Value.FastPath != claim.Value.Dispatcher)
            .Select(claim =>
                $"{type.ToDisplayString()}.{OverloadSignatureText.Of(claim.Key)}:{claim.Value.FastPath}"
            );
}
