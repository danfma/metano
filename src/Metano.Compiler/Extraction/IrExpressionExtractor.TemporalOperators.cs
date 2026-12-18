using System.Diagnostics.CodeAnalysis;
using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Metano.Compiler.Extraction;

/// <summary>
/// The C# operators of the Temporal-backed BCL types (<c>a - b</c>, <c>-span</c>,
/// <c>a == b</c>, the <c>DateTime</c> to <c>DateTimeOffset</c> conversion) lower to calls of
/// their <c>op_</c> methods, so a target renders them through its declarative mappings like
/// any other member (FR-117) and reports one without a mapping (<c>MS0076</c>). JavaScript
/// arithmetic and identity do not work on Temporal objects. The relational operators keep
/// their <c>compare</c> lowering.
/// </summary>
public sealed partial class IrExpressionExtractor
{
    /// <summary>
    /// The operator method <paramref name="operation"/> binds to, when a Temporal-backed
    /// type declares it and the target lowers its operators; <c>null</c> otherwise.
    /// </summary>
    private IMethodSymbol? TemporalOperatorOf(IOperation? operation)
    {
        var method = operation switch
        {
            IBinaryOperation binary => binary.OperatorMethod,
            ICompoundAssignmentOperation compound => compound.OperatorMethod,
            IUnaryOperation unary => unary.OperatorMethod,
            IConversionOperation conversion => conversion.OperatorMethod,
            _ => null,
        };

        return IsLoweredTemporalOperator(method) ? method : null;
    }

    private bool IsLoweredTemporalOperator([NotNullWhen(true)] IMethodSymbol? method) =>
        method is not null
        && _context.LowersTemporalOperators
        && IsTemporalBacked(method.ContainingType);

    private IrCallExpression TemporalOperatorCall(
        IMethodSymbol method,
        params IrExpression[] operands
    ) =>
        new(
            new IrMemberAccess(BclTypeReference(method.ContainingType), method.Name),
            [.. operands.Select(operand => new IrArgument(operand))],
            Origin: BuildOrigin(method)
        );

    /// <summary>
    /// <c>left op right</c> as a call of the Temporal operator
    /// <paramref name="operatorSyntax"/> binds to, or <c>null</c> when it binds to none. A
    /// comparison with <c>null</c> stays a plain null check.
    /// </summary>
    private IrExpression? TryBuildTemporalBinary(
        ExpressionSyntax operatorSyntax,
        IrBinaryOp op,
        IrExpression left,
        IrExpression right
    )
    {
        if (op.IsRelational() || IsNullLiteralValue(left) || IsNullLiteralValue(right))
            return null;

        return TemporalOperatorOf(_semantic.GetOperation(operatorSyntax)) is { } method
            ? TemporalOperatorCall(method, left, right)
            : null;
    }

    /// <summary>
    /// <paramref name="value"/> passed through the Temporal conversion operator C# applies to
    /// <paramref name="expression"/>, written as a cast or implicit; <c>null</c> when there
    /// is none.
    /// </summary>
    private IrExpression? WithTemporalConversion(ExpressionSyntax expression, IrExpression value)
    {
        var method =
            expression is CastExpressionSyntax
                ? TemporalOperatorOf(_semantic.GetOperation(expression))
                : ImplicitOperatorOf(expression);

        return TemporalConversionThrough(method, value);
    }

    /// <summary>
    /// <paramref name="value"/> through <paramref name="conversionOperator"/> when it is a
    /// Temporal one, else <c>null</c>. Also used for the conversions Roslyn records on the
    /// parent instead of the expression: a <c>??</c> left operand and a <c>foreach</c>
    /// element.
    /// </summary>
    private IrExpression? TemporalConversionThrough(
        IMethodSymbol? conversionOperator,
        IrExpression value
    ) =>
        IsLoweredTemporalOperator(conversionOperator)
            ? TemporalOperatorCall(conversionOperator, value)
            : null;

    private IMethodSymbol? ImplicitOperatorOf(ExpressionSyntax expression) =>
        ImplicitOperatorOf(_semantic, expression);

    /// <summary>
    /// One element pair of a tuple <c>==</c> / <c>!=</c> as a call of the Temporal equality
    /// operator C# applies to it, or <c>null</c> when neither element is Temporal-backed or
    /// one is the <c>null</c> literal. A <c>DateTime</c> compared with a
    /// <c>DateTimeOffset</c> is converted first, as C# converts it.
    /// </summary>
    private IrExpression? TryCompareTemporalElements(
        ValueOperand left,
        ValueOperand right,
        bool negated
    )
    {
        if (left.IsNullLiteral || right.IsNullLiteral)
            return null;

        if (ComparedTemporalTypeOf(left.Type, right.Type) is not { } comparedType)
            return null;

        var operatorName = negated
            ? WellKnownMemberNames.InequalityOperatorName
            : WellKnownMemberNames.EqualityOperatorName;

        var equalityOperator = comparedType
            .GetMembers(operatorName)
            .OfType<IMethodSymbol>()
            .FirstOrDefault();

        return IsLoweredTemporalOperator(equalityOperator)
            ? TemporalOperatorCall(
                equalityOperator,
                ConvertedElement(left, comparedType),
                ConvertedElement(right, comparedType)
            )
            : null;
    }

    private IrExpression ConvertedElement(ValueOperand element, ITypeSymbol comparedType)
    {
        var elementType = element.Type?.UnwrapNullableValueType();

        if (SymbolEqualityComparer.Default.Equals(elementType, comparedType))
            return element.Value;

        var conversion = comparedType
            .GetMembers(WellKnownMemberNames.ImplicitConversionName)
            .OfType<IMethodSymbol>()
            .FirstOrDefault(method =>
                SymbolEqualityComparer.Default.Equals(method.Parameters[0].Type, elementType)
            );

        return conversion is null ? element.Value : TemporalOperatorCall(conversion, element.Value);
    }

    /// <summary>
    /// The Temporal-backed type an element pair compares in: <c>DateTimeOffset</c> when
    /// either element is one, since <c>DateTime</c> converts to it and not the reverse;
    /// otherwise the Temporal-backed type of the left element, or else of the right one.
    /// </summary>
    private ITypeSymbol? ComparedTemporalTypeOf(ITypeSymbol? left, ITypeSymbol? right)
    {
        var leftType = left?.UnwrapNullableValueType();
        var rightType = right?.UnwrapNullableValueType();

        if (IsDateTimeOffset(leftType))
            return leftType;

        if (IsDateTimeOffset(rightType))
            return rightType;

        if (IsTemporalBacked(leftType))
            return leftType;

        return IsTemporalBacked(rightType) ? rightType : null;
    }

    private bool IsDateTimeOffset(ITypeSymbol? type) =>
        SymbolEqualityComparer.Default.Equals(
            type,
            _semantic.Compilation.GetTypeByMetadataName("System.DateTimeOffset")
        );

    /// <summary>
    /// The type the extracted value of a tuple literal's element has: the converted one when
    /// a Temporal operator already converted it, so it is not converted again.
    /// </summary>
    private ITypeSymbol? ExtractedTypeOf(ExpressionSyntax element, TypeInfo typeInfo) =>
        IsLoweredTemporalOperator(ImplicitOperatorOf(element))
            ? typeInfo.ConvertedType
            : typeInfo.Type;

    private static bool IsNullLiteralValue(IrExpression value) =>
        value is IrLiteral { Kind: IrLiteralKind.Null };

    /// <summary>
    /// The user-defined operator C# converts <paramref name="expression"/> with implicitly.
    /// A method group conversion also names a method, which is not an operator. Roslyn
    /// reports an operand's conversion on a parenthesized, <c>checked</c> or null-forgiving
    /// wrapper too, so only the operand answers.
    /// </summary>
    internal static IMethodSymbol? ImplicitOperatorOf(
        SemanticModel semantic,
        ExpressionSyntax expression
    )
    {
        if (IsConversionWrapper(expression))
            return null;

        var conversion = semantic.GetConversion(expression);

        return conversion.IsUserDefined ? conversion.MethodSymbol : null;
    }

    /// <summary>
    /// Whether <paramref name="expression"/> only wraps an operand, whose conversion Roslyn
    /// reports on the wrapper too.
    /// </summary>
    private static bool IsConversionWrapper(ExpressionSyntax expression) =>
        expression is ParenthesizedExpressionSyntax or CheckedExpressionSyntax
        || expression.IsKind(SyntaxKind.SuppressNullableWarningExpression);

    /// <summary>
    /// The <c>foreach</c> element through the Temporal conversion operator of its loop
    /// variable, reported at <paramref name="variableType"/>; <c>null</c> when there is none.
    /// </summary>
    internal IrExpression? TemporalElementConversion(
        TypeSyntax variableType,
        IMethodSymbol? conversionOperator,
        IrExpression element
    ) => ReportedAt(variableType, () => TemporalConversionThrough(conversionOperator, element));
}
