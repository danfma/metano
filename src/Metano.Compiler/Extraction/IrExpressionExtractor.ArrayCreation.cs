using Metano.Compiler.Analysis;
using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Extraction;

/// <summary>
/// <c>new T[length]</c> without an initializer (spec 012 FR-004, FR-036): a
/// one-dimensional array whose elements all hold C#'s <c>default(T)</c>.
/// </summary>
public sealed partial class IrExpressionExtractor
{
    /// <summary>
    /// The <see cref="IrArrayCreation"/> of a sized one-dimensional array
    /// whose element default is a value every slot can share (a literal,
    /// an enum member, <c>Guid.Empty</c>); <c>null</c> for any other shape,
    /// which stays unsupported. A target may also support a reified default;
    /// it must then preserve distinct mutable value defaults in each slot.
    /// A constant-empty generic array needs no default and is a typed literal.
    /// </summary>
    private IrExpression? TryExtractSizedArray(ArrayCreationExpressionSyntax creation)
    {
        if (creation.Initializer is not null)
            return null;

        if (creation.Type.RankSpecifiers is not [{ Sizes: [var size] }])
            return null;

        if (_semantic.GetTypeInfo(creation).Type is not IArrayTypeSymbol { Rank: 1 } array)
            return null;

        if (
            _context.LowersGenericArrayCreation
            && array.ElementType is ITypeParameterSymbol
            && SizedArrayCreationFacts.HasConstantZeroLength(creation, _semantic)
        )
        {
            return new IrArrayLiteral(
                [],
                IrTypeRefMapper.Map(array.ElementType, _originResolver, _target)
            );
        }

        var elementDefault = SizedArrayElementDefault(array.ElementType, creation);

        if (elementDefault is null || !CanCreateArrayElements(elementDefault))
            return null;

        return new IrArrayCreation(
            IrTypeRefMapper.Map(array.ElementType, _originResolver, _target),
            Extract(size),
            elementDefault,
            SixtyFourBitKindOf(size),
            IsNonNegativeConstant(size)
        );
    }

    private bool CanExtractArrayLiteral(ExpressionSyntax creation) =>
        !_context.RejectsRectangularArrayCreation
        || (
            _semantic.GetTypeInfo(creation) is var info
            && (info.Type ?? info.ConvertedType) is IArrayTypeSymbol { Rank: 1 }
        );

    private IrExpression? SizedArrayElementDefault(ITypeSymbol elementType, SyntaxNode site)
    {
        if (elementType is not ITypeParameterSymbol { IsReferenceType: false } parameter)
            return DefaultOrMarker(elementType);

        if (!_context.LowersGenericArrayCreation)
            return null;

        var reified = MapTypeParameterWithScope(parameter, site);

        return reified.Scope == IrTypeParameterScope.None
            ? null
            : new IrReifiedDefaultExpression(reified);
    }

    /// <summary>
    /// Whether <paramref name="size"/> folds to a constant of at least zero (a
    /// <c>char</c> constant always does; the others are integers).
    /// </summary>
    private bool IsNonNegativeConstant(ExpressionSyntax size) =>
        _semantic.GetConstantValue(size) is { HasValue: true, Value: var value }
        && value switch
        {
            null => false,
            char => true,
            _ => Convert.ToDecimal(value, System.Globalization.CultureInfo.InvariantCulture) >= 0,
        };

    /// <summary>
    /// A supported element default: a reified default the target can create,
    /// or a value every slot can share (not the opaque struct marker nor a
    /// struct construction), and not
    /// <c>null</c> for Dart, whose sound null safety rejects a
    /// <c>List&lt;T&gt;</c> filled with <c>null</c> where C# types the slots
    /// as <c>T</c>.
    /// </summary>
    private bool CanCreateArrayElements(IrExpression elementDefault) =>
        elementDefault switch
        {
            IrReifiedDefaultExpression => _context.LowersGenericArrayCreation,
            IrLiteral { Kind: IrLiteralKind.Default } => false,
            // One `new S()` filling every slot would alias them; C# gives
            // each slot its own zeroed struct.
            IrNewExpression => false,
            IrLiteral { Kind: IrLiteralKind.Null } => _target
                is not Metano.Annotations.TargetLanguage.Dart,
            _ => true,
        };
}
