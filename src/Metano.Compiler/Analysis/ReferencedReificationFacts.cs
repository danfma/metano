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
/// <param name="Candidates"><c>null</c> when nothing was analyzed.</param>
/// <param name="Analyzed">The referenced projects <paramref name="Methods"/> covers.</param>
internal sealed record ReferencedReificationFacts(
    ImmutableDictionary<IMethodSymbol, ReferencedReification> Methods,
    HiddenParameterCandidates? Candidates,
    ImmutableHashSet<Compilation> Analyzed
)
{
    public static readonly IEqualityComparer<IMethodSymbol> KeyComparer =
        SymbolEqualityComparer.Default;

    public static readonly ReferencedReificationFacts Empty = new(
        ImmutableDictionary.Create<IMethodSymbol, ReferencedReification>(KeyComparer),
        Candidates: null,
        []
    );

    /// <summary>
    /// What <paramref name="definition"/> takes, <c>null</c> when it takes none. A
    /// method of a project that was never analyzed throws: answering "none" for it
    /// would pass no descriptor without a word.
    /// </summary>
    public ReferencedReification? Of(IMethodSymbol definition)
    {
        if (Candidates is null)
            return null;

        var declared = definition.AsDeclared();

        if (Methods.TryGetValue(declared, out var reification))
            return reification;

        if (Candidates.SourceOf(declared) is { } source && !Analyzed.Contains(source))
            throw new InvalidOperationException(
                $"'{declared.ToDisplayString()}' was asked about, but its project "
                    + "was never analyzed."
            );

        return null;
    }
}
