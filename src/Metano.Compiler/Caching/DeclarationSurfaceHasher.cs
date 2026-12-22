using System.Security.Cryptography;
using System.Text;
using Metano.Compiler.Extraction;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Caching;

/// <summary>
/// Hashes what a project declares: every token of its sources except the executable
/// bodies of its members. A call site in another file or project spells names,
/// parameter types and default values that only the declaring side holds, so the
/// incremental caches key on this surface (ADR-0023). Editing a body leaves the hash
/// as it is, apart from what the compiler reads in the body of another declaration: an
/// <c>[Inline]</c> member is copied into its callers, an explicit implementation may
/// only forward to the member that claims its name, and <c>yield</c> or <c>field</c>
/// change the shape of the member. Attributes, field initializers and <c>const</c>
/// values are declarations.
/// </summary>
public static class DeclarationSurfaceHasher
{
    /// <summary>The hash of the declarations in <paramref name="compilation"/>'s own sources.</summary>
    public static string Hash(Compilation compilation)
    {
        var surface = new StringBuilder();
        surface.Append(compilation.Options.NullableContextOptions).Append('\0');

        foreach (
            var tree in compilation.SyntaxTrees.OrderBy(t => t.FilePath, StringComparer.Ordinal)
        )
        {
            AppendSurface(surface, compilation.GetSemanticModel(tree));
        }

        var bytes = Encoding.UTF8.GetBytes(surface.ToString());

        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    private static void AppendSurface(StringBuilder surface, SemanticModel model)
    {
        var root = model.SyntaxTree.GetRoot();
        AppendDeclarations(surface, root, model);

        // `#nullable` changes what a declaration means without changing a token.
        foreach (var directive in root.DescendantTrivia().Where(IsNullableDirective))
        {
            surface.Append(directive.ToString()).Append('\0');
        }
    }

    private static void AppendDeclarations(
        StringBuilder surface,
        SyntaxNode node,
        SemanticModel model
    )
    {
        foreach (var child in node.ChildNodesAndTokens())
        {
            if (child.AsNode() is not { } childNode)
                surface.Append(child.AsToken().Text).Append('\0');
            else if (IsExecutableCode(childNode, model))
                AppendShapeOf(surface, childNode);
            else
                AppendDeclarations(surface, childNode, model);
        }
    }

    /// <summary>What an omitted body says about the member that holds it.</summary>
    private static void AppendShapeOf(StringBuilder surface, SyntaxNode body)
    {
        if (IteratorFacts.HasYield(body))
            surface.Append("iterator").Append('\0');

        if (body.DescendantNodesAndSelf().Any(node => node is FieldExpressionSyntax))
            surface.Append("field-backed").Append('\0');
    }

    private static bool IsNullableDirective(SyntaxTrivia trivia) =>
        trivia.IsKind(SyntaxKind.NullableDirectiveTrivia);

    private static bool IsExecutableCode(SyntaxNode node, SemanticModel model)
    {
        if (node is GlobalStatementSyntax)
            return true;

        return MemberWithBody(node) is { } member && !IsBodyReadByCallers(member, model);
    }

    /// <summary>
    /// The member whose body <paramref name="node"/> is; <c>null</c> when it is none. An
    /// expression body answers for its expression alone, so the arrow stays in the surface.
    /// </summary>
    private static SyntaxNode? MemberWithBody(SyntaxNode node) =>
        node switch
        {
            BlockSyntax { Parent: BaseMethodDeclarationSyntax method } => method,
            BlockSyntax { Parent: AccessorDeclarationSyntax accessor } => OwnerOf(accessor),
            ExpressionSyntax { Parent: ArrowExpressionClauseSyntax arrow } => arrow.Parent switch
            {
                AccessorDeclarationSyntax accessor => OwnerOf(accessor),
                var member => member,
            },
            _ => null,
        };

    private static SyntaxNode? OwnerOf(AccessorDeclarationSyntax accessor) =>
        accessor.Parent?.Parent;

    private static bool IsBodyReadByCallers(SyntaxNode member, SemanticModel model) =>
        model.GetDeclaredSymbol(member) is { } symbol
        && (symbol.IsInlineMember() || IsExplicitImplementation(symbol));

    private static bool IsExplicitImplementation(ISymbol symbol) =>
        symbol switch
        {
            IMethodSymbol method => !method.ExplicitInterfaceImplementations.IsEmpty,
            IPropertySymbol property => !property.ExplicitInterfaceImplementations.IsEmpty,
            IEventSymbol evt => !evt.ExplicitInterfaceImplementations.IsEmpty,
            _ => false,
        };
}
