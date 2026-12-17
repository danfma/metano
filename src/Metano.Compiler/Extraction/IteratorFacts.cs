using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Extraction;

internal static class IteratorFacts
{
    /// <summary>
    /// Whether the member or accessor body is an iterator block: a <c>yield</c>
    /// of its own, not one of a local function or lambda it contains.
    /// </summary>
    public static bool HasYield(SyntaxNode? syntax) =>
        syntax is not null
        && syntax
            .DescendantNodes(node =>
                node == syntax
                || node is not (LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax)
            )
            .OfType<YieldStatementSyntax>()
            .Any();
}
