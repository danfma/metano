using Microsoft.CodeAnalysis;

namespace Metano.Compiler.Analysis;

/// <summary>
/// The one lookup of a hidden parameter list: this compilation's, else the referenced
/// one's.
/// </summary>
internal static class OwnOrReferencedLookup
{
    public static IReadOnlyList<T> OwnElseReferenced<T>(
        this IReadOnlyDictionary<IMethodSymbol, IReadOnlyList<T>> own,
        IMethodSymbol definition,
        Func<IMethodSymbol, IReadOnlyList<T>?> referenced
    ) => own.TryGetValue(definition, out var list) ? list : referenced(definition) ?? [];
}
