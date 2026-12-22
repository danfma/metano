using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using Metano.Compiler.Extraction;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Caching;

/// <summary>
/// Hashes what a project declares: every token of its sources except the executable
/// bodies of its members, plus the compilation options. A call site in another file or
/// project spells names, parameter types and default values that only the declaring
/// side holds, so the incremental caches key on this surface (ADR-0021 and ADR-0024).
/// Editing a body leaves the hash as it is, apart from what the compiler reads in the
/// body of another declaration: an <c>[Inline]</c> member is copied into its callers,
/// an explicit implementation may only forward to the member that claims its name, and
/// <c>yield</c> or <c>field</c> change the shape of the member. Attributes, field
/// initializers and <c>const</c> values are declarations.
/// <para>
/// What callers learn from analysing bodies is not here: see
/// <see cref="Analysis.ReifiedTypeAnalysisResult.Fingerprint"/>.
/// </para>
/// </summary>
public static class DeclarationSurfaceHasher
{
    private static readonly ConditionalWeakTable<Compilation, string> Hashes = new();

    /// <summary>
    /// The hash of the declarations in <paramref name="compilation"/>'s own sources,
    /// computed once per compilation: the host and the target both ask.
    /// </summary>
    public static string Hash(Compilation compilation) => Hashes.GetValue(compilation, Compute);

    private static string Compute(Compilation compilation)
    {
        using var surface = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Append(surface, CompilationOptionsText.Of(compilation));

        foreach (
            var tree in compilation.SyntaxTrees.OrderBy(t => t.FilePath, StringComparer.Ordinal)
        )
        {
            AppendDeclarations(surface, compilation.GetSemanticModel(tree));
        }

        return Convert.ToHexString(surface.GetHashAndReset());
    }

    private static void Append(IncrementalHash surface, string text)
    {
        surface.AppendData(Encoding.UTF8.GetBytes(text));
        surface.AppendData([0]);
    }

    /// <summary>
    /// Walks the tree on Roslyn's own stack: an expression nests one node per
    /// operand, deeper than the call stack holds.
    /// </summary>
    private static void AppendDeclarations(IncrementalHash surface, SemanticModel model)
    {
        var root = model.SyntaxTree.GetRoot();
        var items = root.DescendantNodesAndTokens(node => !IsExecutableCode(node, model));

        foreach (var item in items)
        {
            if (item.AsNode() is not { } node)
                AppendToken(surface, item.AsToken());
            else if (IsExecutableCode(node, model))
                AppendShapeOf(surface, node);
        }
    }

    private static void AppendToken(IncrementalHash surface, SyntaxToken token)
    {
        if (token.ContainsDirectives)
            AppendNullableDirectives(surface, token.LeadingTrivia);

        Append(surface, token.Text);
    }

    /// <summary>What an omitted body says about the member that holds it.</summary>
    private static void AppendShapeOf(IncrementalHash surface, SyntaxNode body)
    {
        if (body.ContainsDirectives)
            AppendNullableDirectives(surface, body.DescendantTrivia());

        if (IteratorFacts.HasYield(body))
            Append(surface, "iterator");

        if (body.DescendantNodesAndSelf().Any(node => node is FieldExpressionSyntax))
            Append(surface, "field-backed");
    }

    /// <summary>
    /// <c>#nullable</c> changes what the declarations after it mean without changing a
    /// token, so each one is hashed where it occurs.
    /// </summary>
    private static void AppendNullableDirectives(
        IncrementalHash surface,
        IEnumerable<SyntaxTrivia> trivia
    )
    {
        foreach (var directive in trivia)
        {
            if (directive.IsKind(SyntaxKind.NullableDirectiveTrivia))
                Append(surface, directive.ToString());
        }
    }

    private static bool IsExecutableCode(SyntaxNode node, SemanticModel model)
    {
        if (node is GlobalStatementSyntax)
            return true;

        return OwnerOfBody(node) is { } member && !IsBodyReadElsewhere(member, model);
    }

    /// <summary>
    /// The member whose body <paramref name="node"/> is; <c>null</c> when it is none. An
    /// expression body answers for its expression alone, so the arrow stays in the surface.
    /// </summary>
    private static SyntaxNode? OwnerOfBody(SyntaxNode node) =>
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

    private static bool IsBodyReadElsewhere(SyntaxNode member, SemanticModel model) =>
        MayBeReadElsewhere(member)
        && model.GetDeclaredSymbol(member) is { } symbol
        && (symbol.IsInlineMember() || IsExplicitImplementation(symbol));

    /// <summary>
    /// Whether the syntax leaves room for <c>[Inline]</c> or an explicit
    /// implementation, so the semantic model is asked about few members. A
    /// <c>partial</c> declaration may carry its attribute on another part.
    /// </summary>
    private static bool MayBeReadElsewhere(SyntaxNode member) =>
        HasExplicitInterfaceSpecifier(member)
        || member
            .AncestorsAndSelf()
            .OfType<MemberDeclarationSyntax>()
            .Any(declaration =>
                declaration.AttributeLists.Count > 0
                || declaration.Modifiers.Any(SyntaxKind.PartialKeyword)
            );

    private static bool HasExplicitInterfaceSpecifier(SyntaxNode member) =>
        member switch
        {
            MethodDeclarationSyntax method => method.ExplicitInterfaceSpecifier is not null,
            BasePropertyDeclarationSyntax property => property.ExplicitInterfaceSpecifier
                is not null,
            OperatorDeclarationSyntax op => op.ExplicitInterfaceSpecifier is not null,
            ConversionOperatorDeclarationSyntax conversion => conversion.ExplicitInterfaceSpecifier
                is not null,
            _ => false,
        };

    private static bool IsExplicitImplementation(ISymbol symbol) =>
        symbol switch
        {
            IMethodSymbol method => !method.ExplicitInterfaceImplementations.IsEmpty,
            IPropertySymbol property => !property.ExplicitInterfaceImplementations.IsEmpty,
            IEventSymbol evt => !evt.ExplicitInterfaceImplementations.IsEmpty,
            _ => false,
        };
}
