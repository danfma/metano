using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Extraction;

internal static class LocalFunctionFacts
{
    public static bool HasYield(SyntaxNode syntax) =>
        syntax
            .DescendantNodes(node =>
                node == syntax
                || node is not (LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax)
            )
            .OfType<YieldStatementSyntax>()
            .Any();

    public static bool IsReferencedBeforeDeclaration(
        SemanticModel model,
        LocalFunctionStatementSyntax function
    )
    {
        var symbol = model.GetDeclaredSymbol(function);

        var scope = function
            .Ancestors()
            .FirstOrDefault(node => node is BlockSyntax or SwitchStatementSyntax);

        return scope
            ?.DescendantNodes()
            .OfType<SimpleNameSyntax>()
            .Where(name =>
                name.SpanStart < function.SpanStart && !LocalFunctionReferences.IsInsideNameOf(name)
            )
            .Any(name =>
                SymbolEqualityComparer.Default.Equals(
                    model.GetSymbolInfo(name).Symbol?.OriginalDefinition,
                    symbol
                )
            )
            ?? false;
    }

    public static string DeclarationId(
        SemanticModel model,
        LocalFunctionStatementSyntax function
    ) =>
        model.Compilation.SyntaxTrees.TakeWhile(tree => tree != function.SyntaxTree).Count()
        + ":"
        + function.SpanStart;

    public static IReadOnlyList<string> ReferencedDeclarationIds(
        SemanticModel model,
        LocalFunctionStatementSyntax function
    ) =>
        ReferencedFunctions(model, function)
            .Select(declaration => DeclarationId(model, declaration))
            .Distinct()
            .ToList();

    private static IEnumerable<LocalFunctionStatementSyntax> ReferencedFunctions(
        SemanticModel model,
        LocalFunctionStatementSyntax function
    )
    {
        foreach (
            var name in function
                .DescendantNodes()
                .OfType<SimpleNameSyntax>()
                .Where(name => !LocalFunctionReferences.IsInsideNameOf(name))
        )
        {
            var referenced = model.GetSymbolInfo(name).Symbol;

            if (referenced is IMethodSymbol { MethodKind: MethodKind.LocalFunction } local)
            {
                if (
                    local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax()
                    is LocalFunctionStatementSyntax declaration
                )
                    yield return declaration;
            }
        }
    }
}
