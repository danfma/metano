using Metano.Compiler.IR;
using Metano.Compiler.TypeScript.AST;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// Constant and relational patterns over <c>decimal</c> (#875). A <c>decimal</c>
/// is a runtime <c>Decimal</c> object, so <c>===</c> compares references and
/// <c>&lt;</c> / <c>&gt;</c> compare the text: the comparison calls the value's
/// <c>eq</c> / <c>lt</c> / <c>lte</c> / <c>gt</c> / <c>gte</c> method instead, as the
/// binary operators already do. Extraction guards the tested value against
/// <c>null</c> and non-<c>decimal</c> inputs first.
/// </summary>
public static partial class IrToTsExpressionBridge
{
    private static TsExpression DecimalComparison(
        TsExpression value,
        string method,
        TsExpression constant
    ) => new TsCallExpression(new TsPropertyAccess(value, method), [constant]);

    /// <summary>
    /// The <c>Decimal</c> method of a relational pattern. The binary operators
    /// use the same names (<c>MapDecimalBinaryMethod</c> in the core); keep the
    /// two in step.
    /// </summary>
    private static string DecimalComparisonMethod(IrRelationalOp op) =>
        op switch
        {
            IrRelationalOp.LessThan => "lt",
            IrRelationalOp.LessThanOrEqual => "lte",
            IrRelationalOp.GreaterThan => "gt",
            IrRelationalOp.GreaterThanOrEqual => "gte",
            _ => throw new ArgumentOutOfRangeException(nameof(op), op, null),
        };
}
