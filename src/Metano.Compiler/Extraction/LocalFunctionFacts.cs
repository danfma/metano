using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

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

    private static bool UsesContainingInstance(
        SemanticModel model,
        LocalFunctionStatementSyntax function,
        HashSet<ISymbol> visited
    )
    {
        var symbol = model.GetDeclaredSymbol(function);

        if (symbol is null || !visited.Add(symbol))
            return false;

        foreach (var operation in model.GetOperation(function)?.DescendantsAndSelf() ?? [])
        {
            if (LocalFunctionReferences.IsInsideNameOf(operation.Syntax))
                continue;

            if (
                operation is IInstanceReferenceOperation
                {
                    ReferenceKind: InstanceReferenceKind.ContainingTypeInstance
                }
            )
                return true;

            var referenced = operation switch
            {
                IInvocationOperation invocation => invocation.TargetMethod,
                IMethodReferenceOperation reference => reference.Method,
                _ => null,
            };

            if (referenced is IMethodSymbol { MethodKind: MethodKind.LocalFunction } local)
            {
                if (
                    local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax()
                        is LocalFunctionStatementSyntax declaration
                    && UsesContainingInstance(model, declaration, visited)
                )
                    return true;
            }
        }

        return false;
    }
}
