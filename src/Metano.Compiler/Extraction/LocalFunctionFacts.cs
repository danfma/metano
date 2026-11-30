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

    public static bool UsesContainingInstance(
        SemanticModel model,
        LocalFunctionStatementSyntax function
    ) =>
        UsesContainingInstance(
            model,
            function,
            new HashSet<ISymbol>(SymbolEqualityComparer.Default)
        );

    public static bool IsReferencedBeforeDeclaration(
        SemanticModel model,
        LocalFunctionStatementSyntax function
    )
    {
        var symbol = model.GetDeclaredSymbol(function);

        return function
            .Parent?.DescendantNodes()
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

    private static bool UsesContainingInstance(
        SemanticModel model,
        LocalFunctionStatementSyntax function,
        HashSet<ISymbol> visited
    )
    {
        var symbol = model.GetDeclaredSymbol(function);

        if (symbol is null || !visited.Add(symbol))
            return false;

        foreach (var node in function.DescendantNodes())
        {
            if (node is ThisExpressionSyntax or BaseExpressionSyntax)
                return true;

            if (node is not SimpleNameSyntax name || LocalFunctionReferences.IsInsideNameOf(name))
                continue;

            var referenced = model.GetSymbolInfo(name).Symbol;

            if (referenced is IMethodSymbol { MethodKind: MethodKind.LocalFunction } local)
            {
                if (
                    local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax()
                        is LocalFunctionStatementSyntax declaration
                    && UsesContainingInstance(model, declaration, visited)
                )
                    return true;
            }
            else if (
                referenced
                    is { IsStatic: false }
                        and (IFieldSymbol or IPropertySymbol or IEventSymbol or IMethodSymbol)
                && name.Parent is not MemberAccessExpressionSyntax
            )
            {
                return true;
            }
        }

        return false;
    }
}
