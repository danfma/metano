using System.Collections.Immutable;
using Metano.Compiler.Frontend.Roslyn;
using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.Analysis;

/// <summary>
/// The hidden parameters of a method of another package, and the ordinals of the type
/// parameters of its generic static class that it takes.
/// </summary>
internal sealed record ReferencedReification(
    IReadOnlyList<IrReifiedTypeParameter> Parameters,
    IReadOnlyList<int> StaticClassOrdinals
)
{
    /// <summary>Those type parameters as <paramref name="method"/>'s caller sees them.</summary>
    public IReadOnlyList<ITypeParameterSymbol> StaticClassParametersOf(IMethodSymbol method) =>
        [.. StaticClassOrdinals.Select(ordinal => method.ContainingType.TypeParameters[ordinal])];

    /// <summary>The type parameters of <paramref name="method"/> its callers bind.</summary>
    public IReadOnlySet<ITypeParameterSymbol> TypeParametersOf(IMethodSymbol method) =>
        method
            .TypeParameters.Where(parameter =>
                Parameters.Any(reified => reified.Name == parameter.Name)
            )
            .Concat(StaticClassParametersOf(method))
            .ToHashSet<ITypeParameterSymbol>(SymbolEqualityComparer.Default);
}

/// <summary>
/// What the analysis learned about the methods of the referenced projects, read by the
/// transformation on any thread.
/// </summary>
/// <param name="Methods">Keyed by the definition its own compilation declares.</param>
internal sealed record ReferencedReificationFacts(
    ImmutableDictionary<IMethodSymbol, ReferencedReification> Methods
)
{
    public static readonly IEqualityComparer<IMethodSymbol> KeyComparer =
        SymbolEqualityComparer.Default;

    public static readonly ReferencedReificationFacts Empty = new(
        ImmutableDictionary.Create<IMethodSymbol, ReferencedReification>(KeyComparer)
    );

    public ReferencedReification? Of(IMethodSymbol definition) =>
        Methods.IsEmpty ? null : Methods.GetValueOrDefault(definition.AsDeclared());
}
