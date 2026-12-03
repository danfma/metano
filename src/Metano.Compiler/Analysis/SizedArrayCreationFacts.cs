using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Analysis;

/// <summary>Shared allocation facts for reification analysis and array extraction.</summary>
public static class SizedArrayCreationFacts
{
    /// <summary>A folded zero length has no slots and needs no element default.</summary>
    public static bool HasConstantZeroLength(
        ArrayCreationExpressionSyntax creation,
        SemanticModel semantic
    ) =>
        creation.Type.RankSpecifiers is [{ Sizes: [var size] }]
        && semantic.GetConstantValue(size) is { HasValue: true, Value: var value }
        && value switch
        {
            null => false,
            char character => character == '\0',
            _ => Convert.ToDecimal(value, CultureInfo.InvariantCulture) == 0,
        };
}
