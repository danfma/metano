using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Extraction;

/// <summary>
/// BCL-specific rewrite paths the extractor takes before falling
/// through to ordinary binary / call lowering. Today this covers:
/// <list type="bullet">
///   <item>Temporal-backed types (<c>DateTime</c>, <c>DateOnly</c>,
///   <c>TimeSpan</c>, …) → <c>Temporal.PlainXxx.compare(left, right) op 0</c>.</item>
///   <item><c>decimal</c> binary operators → <c>left.plus(right)</c>
///   et al on the runtime <c>Decimal</c> wrapper.</item>
///   <item><c>System.Math</c> static helpers (<c>Round</c>, <c>Floor</c>,
///   <c>Ceiling</c>, <c>Abs</c>) when the argument is <c>decimal</c>:
///   route through the same <c>Decimal</c> instance methods.</item>
///   <item>A constant <c>NumberStyles</c> → its flags value under the exact
///   64-bit lowering.</item>
/// </list>
/// Kept on the extractor partial so each rewriter shares the
/// <c>_semantic</c> field and the recursive <c>Extract</c> entry point
/// without the indirection of a sub-object.
/// </summary>
public sealed partial class IrExpressionExtractor
{
    private const string NumberStylesTypeName = "System.Globalization.NumberStyles";

    /// <summary>
    /// A constant <c>System.Globalization.NumberStyles</c> argument of an
    /// integer <c>Parse</c> / <c>TryParse</c> (<c>HexNumber</c>,
    /// <c>Integer | AllowThousands</c>) folded to its flags value (spec 012
    /// FR-038, #668): the BCL enum has no counterpart in the targets, and the
    /// integer parsers take the flags as a number.
    /// <c>null</c> for any other expression.
    /// </summary>
    private IrLiteral? FoldedNumberStylesConstant(ExpressionSyntax expression)
    {
        if (!IsIntegerParserArgument(expression))
            return null;

        var isNumberStyles =
            _semantic.GetTypeInfo(expression).Type?.ToDisplayString() == NumberStylesTypeName;

        return
            isNumberStyles
            && _semantic.GetConstantValue(expression) is { HasValue: true, Value: int flags }
            ? new IrLiteral(flags, IrLiteralKind.Int32)
            : null;
    }

    private bool IsIntegerParserArgument(ExpressionSyntax expression) =>
        expression.Parent is ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax call }
        && _semantic.GetSymbolInfo(call).Symbol is IMethodSymbol parser
        && IsParserName(parser.Name)
        && IsFixedWidthInteger(parser.ContainingType.SpecialType);

    private static bool IsParserName(string name) => name is "Parse" or "TryParse";

    /// <summary>The integers whose <c>Parse</c> / <c>TryParse</c> the targets map: not <c>nint</c> / <c>nuint</c>.</summary>
    private static bool IsFixedWidthInteger(SpecialType type) =>
        type
            is SpecialType.System_Int64
                or SpecialType.System_UInt64
                or SpecialType.System_Int32
                or SpecialType.System_UInt32
                or SpecialType.System_Int16
                or SpecialType.System_UInt16
                or SpecialType.System_Byte
                or SpecialType.System_SByte;

    /// <summary>
    /// Returns the target Temporal subtype name
    /// (<c>Temporal.PlainDate</c>, <c>Temporal.PlainDateTime</c>, …)
    /// when either operand of a binary expression is one of the
    /// Temporal-backed BCL types. Returns <c>null</c> otherwise so
    /// the caller falls through to the regular operator lowering.
    /// </summary>
    private string? GetTemporalTypeName(ExpressionSyntax left, ExpressionSyntax right) =>
        GetTemporalTypeName(left) ?? GetTemporalTypeName(right);

    private string? GetTemporalTypeName(ExpressionSyntax expression)
    {
        var info = _semantic.GetTypeInfo(expression);

        // Nullable-value wrappers (`DateOnly?`, `TimeSpan?`, …) still
        // trip the same runtime error when the inner value is used in
        // a relational operator. Peel `System.Nullable<T>` so the
        // underlying Temporal-backed type resolves against the map
        // below.
        return TemporalTypeNameOf((info.ConvertedType ?? info.Type).UnderlyingValueType());
    }

    internal static string? TemporalTypeNameOf(ITypeSymbol? type)
    {
        if (type is null)
            return null;

        // BCL types map to Temporal subtypes. `DateTime` / `TimeSpan`
        // carry `SpecialType`s so `OriginalDefinition.ToDisplayString`
        // is the reliable key here rather than the `SpecialType.None`
        // fast path.
        return type.OriginalDefinition.ToDisplayString() switch
        {
            "System.DateTime" => "Temporal.PlainDateTime",
            "System.DateTimeOffset" => "Temporal.ZonedDateTime",
            "System.DateOnly" => "Temporal.PlainDate",
            "System.TimeOnly" => "Temporal.PlainTime",
            "System.TimeSpan" => "Temporal.Duration",
            _ => null,
        };
    }

    private static IrExpression BuildTemporalCompareCall(
        IrExpression left,
        IrExpression right,
        IrBinaryOp op,
        string temporalTypeName
    )
    {
        // Emit the qualified Temporal type name as an IrTypeReference
        // so the bridge preserves the original PascalCase (type
        // references bypass the camelCase member-access policy that
        // would otherwise turn `.PlainDate` into `.plainDate`).
        var call = new IrCallExpression(
            new IrMemberAccess(new IrTypeReference(temporalTypeName), "compare"),
            [new IrArgument(left), new IrArgument(right)]
        );
        return new IrBinaryExpression(call, op, new IrLiteral(0, IrLiteralKind.Int32));
    }

    private bool IsDecimalOperand(ExpressionSyntax expr) =>
        OperandType(expr)?.SpecialType == SpecialType.System_Decimal;

    /// <summary>
    /// A <c>decimal</c> or <c>decimal?</c> operand: a lifted operator works
    /// on the underlying <c>decimal</c>, while an unlifted one over a
    /// <c>decimal?</c> (<c>a == null</c>) is not a Decimal method call and
    /// checks <see cref="IsDecimalOperand"/>.
    /// </summary>
    private bool IsDecimalOrNullableDecimalOperand(ExpressionSyntax expr) =>
        OperandType(expr).UnderlyingValueType()?.SpecialType == SpecialType.System_Decimal;

    private ITypeSymbol? OperandType(ExpressionSyntax expr)
    {
        var info = _semantic.GetTypeInfo(expr);

        return info.ConvertedType ?? info.Type;
    }

    /// <summary>
    /// C# binary operator → decimal.js method name. Comparison forms that
    /// need a logical negation (<c>!=</c>) carry a leading <c>"!"</c> so the
    /// builder wraps the call in <c>IrUnaryExpression(LogicalNot, …)</c>.
    /// </summary>
    private static string? MapDecimalBinaryMethod(IrBinaryOp op) =>
        op switch
        {
            IrBinaryOp.Add => "plus",
            IrBinaryOp.Subtract => "minus",
            IrBinaryOp.Multiply => "times",
            IrBinaryOp.Divide => "div",
            IrBinaryOp.Modulo => "mod",
            IrBinaryOp.Equal => "eq",
            IrBinaryOp.NotEqual => "!eq",
            IrBinaryOp.LessThan => "lt",
            IrBinaryOp.GreaterThan => "gt",
            IrBinaryOp.LessThanOrEqual => "lte",
            IrBinaryOp.GreaterThanOrEqual => "gte",
            _ => null,
        };

    private static IrExpression BuildDecimalBinaryCall(
        IrExpression left,
        IrExpression right,
        string method
    )
    {
        var negate = method.StartsWith('!');
        if (negate)
            method = method[1..];
        IrExpression call = new IrCallExpression(
            new IrMemberAccess(left, method),
            [new IrArgument(right)]
        );
        if (negate)
            call = new IrUnaryExpression(IrUnaryOp.LogicalNot, call);
        return call;
    }

    // `Math.{Round,Floor,Ceiling,Abs}(decimal)` and `decimal.Parse`
    // rewrites moved to `Invocation/IntrinsicBclLoweringTable.cs` as
    // a symbol-keyed dispatch table — see ADR-adjacent note in the
    // class docstring there.
}
