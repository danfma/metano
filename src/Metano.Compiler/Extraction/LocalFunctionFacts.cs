using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Extraction;

internal static class LocalFunctionFacts
{
    private static readonly ConditionalWeakTable<
        Compilation,
        IReadOnlyDictionary<SyntaxTree, int>
    > TreeIndices = new();

    private static readonly ConditionalWeakTable<
        Compilation,
        ConcurrentDictionary<SimpleNameSyntax, string?>
    > References = new();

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

    public static string DeclarationId(SemanticModel model, LocalFunctionStatementSyntax function)
    {
        var indices = TreeIndices.GetValue(model.Compilation, static compilation =>
            compilation
                .SyntaxTrees.Select((tree, index) => (tree, index))
                .ToDictionary(entry => entry.tree, entry => entry.index)
        );

        if (!indices.TryGetValue(function.SyntaxTree, out var index))
        {
            throw new InvalidOperationException(
                $"Local function '{function.Identifier.ValueText}' belongs to a syntax tree "
                    + "outside the semantic model's compilation."
            );
        }

        return index + ":" + function.SpanStart;
    }

    public static IReadOnlyList<string> ReferencedDeclarationIds(
        SemanticModel model,
        LocalFunctionStatementSyntax function
    )
    {
        var references = References.GetValue(model.Compilation, static _ => new());

        return function
            .DescendantNodes()
            .OfType<SimpleNameSyntax>()
            .Where(name => !LocalFunctionReferences.IsInsideNameOf(name))
            .Select(name =>
                references.GetOrAdd(name, reference => ReferencedDeclarationId(model, reference))
            )
            .OfType<string>()
            .Distinct()
            .ToList();
    }

    private static string? ReferencedDeclarationId(SemanticModel model, SimpleNameSyntax name)
    {
        return
            model.GetSymbolInfo(name).Symbol
                is IMethodSymbol { MethodKind: MethodKind.LocalFunction } local
            && local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax()
                is LocalFunctionStatementSyntax declaration
            ? DeclarationId(model, declaration)
            : null;
    }
}
