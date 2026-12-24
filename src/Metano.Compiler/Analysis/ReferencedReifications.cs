using System.Collections.Immutable;
using Metano.Annotations;
using Metano.Compiler.Diagnostics;
using Metano.Compiler.Extraction;
using Metano.Compiler.Frontend.Roslyn;
using Metano.Compiler.IR;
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
    private readonly IAssemblySymbol _currentAssembly;
    private readonly TargetLanguage _target;
    private readonly Dictionary<Compilation, ReifiedTypeAnalysisResult> _analyzed;
    private readonly HashSet<Compilation> _reached = [];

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
        _currentAssembly = currentAssembly;
        _target = target;
        _analyzed = analyzed;
    }

    /// <summary>
    /// What <paramref name="method"/> (a definition) takes; <c>null</c> when it takes
    /// none or its package's sources are unavailable.
    /// </summary>
    public ReferencedReification? Of(IMethodSymbol method)
    {
        if (
            !MayTakeHiddenParameters(method)
            || ProjectReferenceSources.CompilationOf(method.ContainingAssembly)
                is not { } compilation
        )
            return null;

        return AnalysisOf(compilation).OwnReificationOf(method.AsDeclared());
    }

    /// <summary>
    /// Whether <paramref name="method"/> takes hidden parameters cannot be told:
    /// it may, and its package is referenced as metadata only, with no body to read.
    /// </summary>
    public bool IsUnknown(IMethodSymbol method) =>
        MayTakeHiddenParameters(method)
        && !ProjectReferenceSources.HasSource(method.ContainingAssembly);

    /// <summary>
    /// Analyzes every referenced project the transformation of
    /// <paramref name="compilation"/> can ask about.
    /// </summary>
    public void ReachFrom(Compilation compilation)
    {
        var referencesPackageSources = compilation
            .References.Select(compilation.GetAssemblyOrModuleSymbol)
            .OfType<IAssemblySymbol>()
            .Any(assembly => ProjectReferenceSources.HasSource(assembly) && IsPackage(assembly));

        if (!referencesPackageSources)
            return;

        foreach (
            var method in ReferencedBodyReach.MethodsReadBy(compilation, MayTakeHiddenParameters)
        )
            Of(method);
    }

    /// <summary>What every reached project's methods take.</summary>
    public ReferencedReificationFacts Freeze() =>
        new(
            _reached
                .SelectMany(compilation => _analyzed[compilation].OwnReifications())
                .Where(fact => MayTakeHiddenParameters(fact.Key))
                .ToImmutableDictionary(
                    fact => fact.Key,
                    fact => fact.Value,
                    ReferencedReificationFacts.KeyComparer
                )
        );

    private bool MayTakeHiddenParameters(IMethodSymbol method)
    {
        var isReferenced = !SymbolEqualityComparer.Default.Equals(
            method.ContainingAssembly,
            _currentAssembly
        );

        var hasTypeParameterToDescribe =
            method.Arity > 0 || method is { IsStatic: true, ContainingType.IsGenericType: true };

        if (!isReferenced || !hasTypeParameterToDescribe || ReifiedSymbols.IsExportedMember(method))
            return false;

        var isEmittedByItsPackage =
            IsPackage(method.ContainingAssembly)
            && SymbolHelper.IsTranspilable(
                method.ContainingType,
                method.ContainingAssembly.HasTranspileAssembly(),
                method.ContainingAssembly
            );

        return isEmittedByItsPackage;
    }

    private bool IsPackage(IAssemblySymbol assembly) =>
        SymbolHelper.GetEmitPackage(assembly, targetEnumValue: (int)_target.ToEmitTarget())
            is not null;

    private ReifiedTypeAnalysisResult AnalysisOf(Compilation compilation)
    {
        _reached.Add(compilation);

        if (_analyzed.TryGetValue(compilation, out var known))
            return known;

        // The library's findings are its own build's to report.
        var result = ReifiedTypeParameterAnalysis.Analyze(
            compilation,
            compilation.Assembly.HasTranspileAssembly(),
            _target,
            typeNamesBySymbol: null,
            diagnostics: new List<MetanoDiagnostic>(),
            _analyzed
        );

        _analyzed[compilation] = result;

        return result;
    }
}
