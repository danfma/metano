using Metano.Compiler.Analysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Metano.Compiler.Extraction;

internal static partial class LocalFunctionFacts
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
        LocalFunctionStatementSyntax function,
        IrExtractionContext context
    ) =>
        ContainingInstanceUsage.Uses(
            function,
            declaration =>
                Operations(model, declaration)
                    .Any(operation =>
                        operation
                            is IInstanceReferenceOperation
                            {
                                ReferenceKind: InstanceReferenceKind.ContainingTypeInstance
                            }
                        || ReadsReifiedClassSlot(operation, model, context)
                    ),
            declaration => ReferencedFunctions(model, declaration)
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

    public static IReadOnlyList<int> ReferencedDeclarationIds(
        SemanticModel model,
        LocalFunctionStatementSyntax function
    ) =>
        ReferencedFunctions(model, function)
            .Select(declaration => declaration.SpanStart)
            .Distinct()
            .ToList();

    private static IEnumerable<IOperation> Operations(
        SemanticModel model,
        LocalFunctionStatementSyntax function
    ) =>
        (model.GetOperation(function)?.DescendantsAndSelf() ?? []).Where(operation =>
            !LocalFunctionReferences.IsInsideNameOf(operation.Syntax)
        );

    private static IEnumerable<LocalFunctionStatementSyntax> ReferencedFunctions(
        SemanticModel model,
        LocalFunctionStatementSyntax function
    )
    {
        foreach (var operation in Operations(model, function))
        {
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
                )
                    yield return declaration;
            }
        }
    }
}
