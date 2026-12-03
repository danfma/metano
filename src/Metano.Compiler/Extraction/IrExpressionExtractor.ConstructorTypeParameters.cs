using Metano.Compiler.Analysis;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.Extraction;

public sealed partial class IrExpressionExtractor
{
    private static bool HasUnreferencedConstructorTypeParameter(IMethodSymbol? constructor)
    {
        if (constructor is null)
            return false;

        var definition = constructor.OriginalDefinition;

        var referenced = definition
            .Parameters.SelectMany(parameter =>
                ReifiedSymbols.CollectTypeParameters(parameter.Type)
            )
            .ToHashSet(SymbolEqualityComparer.Default);

        // Only the constructed type's own parameters need this occurrence check;
        // TypeScript's KeepsTypeArguments separately retains container arguments.
        return definition.ContainingType.TypeParameters.Any(parameter =>
            !referenced.Contains(parameter)
        );
    }
}
