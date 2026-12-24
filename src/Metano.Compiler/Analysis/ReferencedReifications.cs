using System.Collections.Immutable;
using Metano.Annotations;
using Metano.Compiler.Diagnostics;
using Metano.Compiler.Frontend.Roslyn;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.Analysis;

/// <summary>
/// The hidden type parameters of the generic methods a compilation reaches in another
/// package without their being part of that package's public surface (<c>internal</c>
/// through <c>InternalsVisibleTo</c>, <c>protected internal</c>). Only such a method can
/// carry them: a public one of an <c>[EmitPackage]</c> library reports <c>MS0054</c>
/// there. Each referenced project is analyzed from its sources, as its own build does.
/// It serves one analysis, on one thread; <see cref="Freeze"/> is what outlives it.
/// </summary>
internal sealed class ReferencedReifications
{
    private readonly HiddenParameterCandidates _candidates;
    private readonly Dictionary<Compilation, ReifiedTypeAnalysisResult> _analyzed;
    private readonly HashSet<Compilation> _reached = [];

    private readonly Dictionary<IMethodSymbol, ReferencedReification?> _known = new(
        SymbolEqualityComparer.Default
    );

    /// <param name="analyzed">
    /// The referenced projects already analyzed in this run, shared so a diamond of
    /// references analyzes each once.
    /// </param>
    public ReferencedReifications(
        IAssemblySymbol currentAssembly,
        TargetLanguage target,
        Dictionary<Compilation, ReifiedTypeAnalysisResult> analyzed
    )
    {
        _candidates = new HiddenParameterCandidates(currentAssembly, target);
        _analyzed = analyzed;
    }

    /// <summary>
    /// What <paramref name="method"/> (a definition) takes; <c>null</c> when it takes
    /// none or its package's sources are unavailable.
    /// </summary>
    public ReferencedReification? Of(IMethodSymbol method)
    {
        if (_known.TryGetValue(method, out var known))
            return known;

        ReferencedReification? reification = null;

        if (_candidates.SourceOf(method) is { } source)
        {
            _reached.Add(source);
            reification = AnalysisOf(source).OwnReificationOf(method.AsDeclared());
        }

        _known[method] = reification;

        return reification;
    }

    /// <summary>
    /// Whether <paramref name="method"/> takes hidden parameters cannot be told:
    /// it may, and its package is referenced as metadata only, with no body to read.
    /// </summary>
    public bool IsUnknown(IMethodSymbol method) =>
        _candidates.Includes(method)
        && !ProjectReferenceSources.HasSource(method.ContainingAssembly);

    /// <summary>
    /// What the methods of every referenced project take, for the projects asked about
    /// and those the transformation of <paramref name="compilation"/> can ask about.
    /// </summary>
    /// <param name="implemented">
    /// The members the compilation overrides or implements, which it asks about without
    /// naming them.
    /// </param>
    public ReferencedReificationFacts FreezeReachableFrom(
        Compilation compilation,
        IEnumerable<IMethodSymbol> implemented
    )
    {
        _reached.UnionWith(
            ReferencedBodyReach
                .MethodsReadBy(compilation, _candidates)
                .Concat(implemented.SelectMany(SelfAndOverridden))
                .Select(_candidates.SourceOf)
                .OfType<Compilation>()
        );

        var methods = _reached
            .SelectMany(source => AnalysisOf(source).OwnReifications(_candidates.Includes))
            .ToImmutableDictionary(
                fact => fact.Key,
                fact => fact.Value,
                ReferencedReificationFacts.KeyComparer
            );

        return new ReferencedReificationFacts(methods, _candidates, [.. _reached]);
    }

    private static IEnumerable<IMethodSymbol> SelfAndOverridden(IMethodSymbol method)
    {
        for (var current = method; current is not null; current = current.OverriddenMethod)
            yield return current.OriginalDefinition;
    }

    private ReifiedTypeAnalysisResult AnalysisOf(Compilation compilation)
    {
        if (_analyzed.TryGetValue(compilation, out var known))
            return known;

        // The library's findings are its own build's to report.
        var result = ReifiedTypeParameterAnalysis.Analyze(
            compilation,
            compilation.Assembly.HasTranspileAssembly(),
            _candidates.Target,
            typeNamesBySymbol: null,
            diagnostics: new List<MetanoDiagnostic>(),
            _analyzed
        );

        _analyzed[compilation] = result;

        return result;
    }
}
