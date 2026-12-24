using Metano.Annotations;
using Metano.Compiler.Extraction;
using Metano.Compiler.Frontend.Roslyn;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.Analysis;

/// <summary>
/// The methods of other packages that can carry hidden parameters without their being
/// part of that package's public surface, as <paramref name="CurrentAssembly"/> sees
/// them.
/// </summary>
internal sealed record HiddenParameterCandidates(
    IAssemblySymbol CurrentAssembly,
    TargetLanguage Target
)
{
    public bool Includes(IMethodSymbol method)
    {
        var isReferenced = !SymbolEqualityComparer.Default.Equals(
            method.ContainingAssembly,
            CurrentAssembly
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

    public bool IsPackage(IAssemblySymbol assembly) =>
        SymbolHelper.GetEmitPackage(assembly, targetEnumValue: (int)Target.ToEmitTarget())
            is not null;

    /// <summary>
    /// The compilation that declares <paramref name="method"/> when it is a candidate
    /// with a body to read, else <c>null</c>.
    /// </summary>
    public Compilation? SourceOf(IMethodSymbol method) =>
        Includes(method) ? ProjectReferenceSources.CompilationOf(method.ContainingAssembly) : null;
}
