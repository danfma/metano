using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Operations;

namespace Metano.Compiler.Extraction;

/// <summary>Static type proofs for pattern filters, independent of nullable flow state.</summary>
internal static class PatternTypeSatisfaction
{
    public static bool IsSatisfied(
        Compilation compilation,
        ITypeSymbol? input,
        ITypeSymbol? matched
    )
    {
        if (input is null || matched is null || input is IDynamicTypeSymbol)
            return false;

        var unwrapped = input
            is INamedTypeSymbol
            {
                OriginalDefinition.SpecialType: SpecialType.System_Nullable_T,
            } nullable
            ? nullable.TypeArguments[0]
            : input;

        var conversion = compilation.ClassifyConversion(unwrapped, matched);

        return conversion.IsIdentity || conversion is { IsImplicit: true, IsReference: true };
    }

    public static bool IsSatisfied(SemanticModel semantic, SyntaxNode pattern) =>
        semantic.GetOperation(pattern) is IPatternOperation operation
        && IsSatisfied(semantic.Compilation, operation.InputType, MatchedType(operation));

    private static ITypeSymbol? MatchedType(IPatternOperation operation) =>
        operation switch
        {
            ITypePatternOperation type => type.MatchedType,
            IDeclarationPatternOperation declaration => declaration.MatchedType,
            IRecursivePatternOperation recursive => recursive.MatchedType,
            _ => null,
        };
}
