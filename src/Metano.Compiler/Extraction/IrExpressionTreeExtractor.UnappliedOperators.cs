using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Extraction;

/// <summary>
/// The tree keeps an operator as its token, not as a call of the user-defined operator C#
/// binds it to, so the target is asked about each one of a captured body
/// (<see cref="IrExtractionContext.UnappliedOperatorDiagnostic"/>).
/// </summary>
internal sealed partial class IrExpressionTreeExtractor
{
    private void ReportUnappliedOperators(ExpressionSyntax body)
    {
        if (_unappliedOperatorDiagnostic is null)
            return;

        foreach (var node in body.DescendantNodesAndSelf().OfType<ExpressionSyntax>())
        {
            // A node can bind both: `a + span` converted to the type its context wants.
            var diagnostic = DiagnosticFor(WrittenOperatorOf(node), node)
                ?? DiagnosticFor(IrExpressionExtractor.ImplicitOperatorOf(_semantic, node), node);

            if (diagnostic is not null)
                ExtractionDiagnostics.Report(diagnostic);
        }
    }

    private Diagnostics.MetanoDiagnostic? DiagnosticFor(IMethodSymbol? method, SyntaxNode node) =>
        method is null
            ? null
            : _unappliedOperatorDiagnostic?.Invoke(
                method,
                UnappliedOperatorSite.ExpressionTree,
                node.GetLocation()
            );

    private IMethodSymbol? WrittenOperatorOf(ExpressionSyntax node) =>
        IsWrittenOperator(node) ? _semantic.GetSymbolInfo(node).Symbol as IMethodSymbol : null;

    /// <summary>A binary or unary operator that is not a <c>null</c> check.</summary>
    private bool IsWrittenOperator(ExpressionSyntax node) =>
        node is BinaryExpressionSyntax or PrefixUnaryExpressionSyntax && !IsNullCheck(node);

    private bool IsNullCheck(ExpressionSyntax node) =>
        node is BinaryExpressionSyntax binary
        && (IsNullConstant(binary.Left) || IsNullConstant(binary.Right));

    private bool IsNullConstant(ExpressionSyntax expression) =>
        _semantic.GetConstantValue(expression) is { HasValue: true, Value: null };
}
