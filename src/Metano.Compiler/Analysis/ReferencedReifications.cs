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
/// </summary>
internal sealed class ReferencedReifications
{
    private readonly IAssemblySymbol _currentAssembly;
    private readonly TargetLanguage _target;
    private readonly Dictionary<Compilation, ReifiedTypeAnalysisResult> _results = [];

    public ReferencedReifications(IAssemblySymbol currentAssembly, TargetLanguage target)
    {
        _currentAssembly = currentAssembly;
        _target = target;
    }

    /// <summary>
    /// What <paramref name="method"/> (a definition) takes, in the symbols the caller
    /// sees; <c>null</c> when it takes none or its package's sources are unavailable.
    /// </summary>
    public ReferencedReification? Of(IMethodSymbol method)
    {
        if (
            !MayTakeHiddenParameters(method)
            || ProjectReferenceSources.CompilationOf(method.ContainingAssembly)
                is not { } compilation
        )
            return null;

        var analysis = AnalysisOf(compilation);
        var declared = method.AsDeclared();
        var parameters = analysis.ReifiedParametersOf(declared);

        if (parameters.Count == 0)
            return null;

        var staticClassParameters = analysis
            .StaticClassParametersOf(declared)
            .Select(parameter => method.ContainingType.TypeParameters[parameter.Ordinal])
            .ToList();

        return new ReferencedReification(parameters, staticClassParameters);
    }

    /// <summary>
    /// Whether <paramref name="method"/> takes hidden parameters cannot be told:
    /// it may, and its package is referenced as metadata only, with no body to read.
    /// </summary>
    public bool IsUnknown(IMethodSymbol method) =>
        MayTakeHiddenParameters(method)
        && !ProjectReferenceSources.HasSource(method.ContainingAssembly);

    private bool MayTakeHiddenParameters(IMethodSymbol method) =>
        !SymbolEqualityComparer.Default.Equals(method.ContainingAssembly, _currentAssembly)
        && (method.Arity > 0 || method is { IsStatic: true, ContainingType.IsGenericType: true })
        && !ReifiedSymbols.IsExportedMember(method)
        && SymbolHelper.GetEmitPackage(
            method.ContainingAssembly,
            targetEnumValue: (int)_target.ToEmitTarget()
        )
            is not null
        && SymbolHelper.IsTranspilable(
            method.ContainingType,
            method.ContainingAssembly.HasTranspileAssembly(),
            method.ContainingAssembly
        );

    private ReifiedTypeAnalysisResult AnalysisOf(Compilation compilation)
    {
        if (_results.TryGetValue(compilation, out var known))
            return known;

        // The library's findings are its own build's to report.
        var result = ReifiedTypeParameterAnalysis.Analyze(
            compilation,
            compilation.Assembly.HasTranspileAssembly(),
            _target,
            typeNamesBySymbol: null,
            diagnostics: new List<MetanoDiagnostic>()
        );

        _results[compilation] = result;

        return result;
    }
}

/// <summary>
/// The hidden parameters of a method of another package, and those of its generic static
/// class that it takes.
/// </summary>
internal sealed record ReferencedReification(
    IReadOnlyList<IrReifiedTypeParameter> Parameters,
    IReadOnlyList<ITypeParameterSymbol> StaticClassParameters
)
{
    /// <summary>The type parameters of <paramref name="method"/> its callers bind.</summary>
    public IReadOnlySet<ITypeParameterSymbol> TypeParametersOf(IMethodSymbol method) =>
        method
            .TypeParameters.Where(parameter =>
                Parameters.Any(reified => reified.Name == parameter.Name)
            )
            .Concat(StaticClassParameters)
            .ToHashSet<ITypeParameterSymbol>(SymbolEqualityComparer.Default);
}
