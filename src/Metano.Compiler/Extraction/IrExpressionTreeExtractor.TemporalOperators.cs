using System.Diagnostics.CodeAnalysis;
using Metano.Compiler.Diagnostics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Extraction;

/// <summary>
/// The tree keeps an operator as its token, which the runtime evaluator applies as the
/// JavaScript operator. That fails on a Temporal object or compares it by reference, so each
/// Temporal operator of a captured body reports <c>MS0076</c> (#867).
/// </summary>
internal sealed partial class IrExpressionTreeExtractor
{
    private void ReportTemporalOperators(ExpressionSyntax body)
    {
        if (!IrExtractionContext.LowersTemporalOperatorsFor(_target))
            return;

        foreach (var node in body.DescendantNodesAndSelf().OfType<ExpressionSyntax>())
        {
            if (TemporalOperatorAt(node) is { } method)
                ReportTemporalOperator(node, method);
        }
    }

    /// <summary>
    /// The Temporal operator <paramref name="node"/> binds to, written or as an implicit
    /// conversion; <c>null</c> for any other node and for a <c>null</c> check.
    /// </summary>
    private IMethodSymbol? TemporalOperatorAt(ExpressionSyntax node)
    {
        var written =
            node is BinaryExpressionSyntax or PrefixUnaryExpressionSyntax && !IsNullCheck(node)
                ? _semantic.GetSymbolInfo(node).Symbol as IMethodSymbol
                : null;

        if (IsTemporalOperator(written))
            return written;

        var implied = IrExpressionExtractor.ImplicitOperatorOf(_semantic, node);

        return IsTemporalOperator(implied) ? implied : null;
    }

    private bool IsNullCheck(ExpressionSyntax node) =>
        node is BinaryExpressionSyntax binary
        && (IsNullConstant(binary.Left) || IsNullConstant(binary.Right));

    private bool IsNullConstant(ExpressionSyntax expression) =>
        _semantic.GetConstantValue(expression) is { HasValue: true, Value: null };

    private static bool IsTemporalOperator([NotNullWhen(true)] IMethodSymbol? method) =>
        method is not null
        && IrExpressionExtractor.TemporalTypeNameOf(method.ContainingType) is not null;

    private static void ReportTemporalOperator(ExpressionSyntax node, IMethodSymbol method) =>
        ExtractionDiagnostics.Report(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Warning,
                DiagnosticCodes.UnmappedTemporalMember,
                $"'{method.ContainingType.ToDisplayString()}.{method.Name}' has no supported "
                    + "Temporal mapping in an expression tree: evaluating the tree applies the "
                    + "JavaScript operator.",
                node.GetLocation()
            )
        );
}
