using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Extraction;

/// <summary>Syntax shapes that tell a called method from a method group.</summary>
public sealed partial class IrExpressionExtractor
{
    /// <summary>Whether <paramref name="expression"/>, parentheses aside, is a callee.</summary>
    private static bool IsInvokedExpression(ExpressionSyntax expression) =>
        expression.Parent switch
        {
            ParenthesizedExpressionSyntax parenthesized => IsInvokedExpression(parenthesized),
            InvocationExpressionSyntax invocation => invocation.Expression == expression,
            _ => false,
        };
}
