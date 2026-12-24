using Metano.Compiler.Caching;
using Metano.Compiler.Frontend.Roslyn;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Analysis;

/// <summary>
/// The methods of referenced projects the transformation of a compilation can call:
/// those its code names, and those named by the referenced bodies it expands, which
/// are <c>[Inline]</c> members and <c>[PlainObject]</c> constructor chains.
/// </summary>
internal static class ReferencedBodyReach
{
    private readonly record struct Code(SyntaxNode Root, SemanticModel Model);

    /// <param name="candidates">
    /// The methods the caller asks about. Only names that can lead to one are bound.
    /// </param>
    public static IEnumerable<IMethodSymbol> MethodsReadBy(
        Compilation compilation,
        HiddenParameterCandidates candidates
    )
    {
        var names = NamesWorthBinding(compilation, candidates);

        if (names.Count == 0)
            yield break;

        var pending = new Stack<Code>(
            compilation.SyntaxTrees.Select(tree => new Code(
                tree.GetRoot(),
                compilation.GetSemanticModel(tree)
            ))
        );

        var visited = new HashSet<ISymbol>(SymbolEqualityComparer.Default);

        while (pending.TryPop(out var code))
        {
            foreach (var member in MembersNamedIn(code, names))
            {
                var declared = DeclarationOf(member);

                var isOwnMember = SymbolEqualityComparer.Default.Equals(
                    declared.ContainingAssembly,
                    compilation.Assembly
                );

                if (isOwnMember || !visited.Add(declared))
                    continue;

                if (declared is IMethodSymbol method)
                    yield return method;

                foreach (var body in ExpandedBodiesOf(declared))
                    pending.Push(body);
            }
        }
    }

    /// <summary>
    /// The names of the members of the referenced projects, transitive ones included,
    /// that are asked about or expanded; none when no referenced project is a package.
    /// </summary>
    private static HashSet<string> NamesWorthBinding(
        Compilation compilation,
        HiddenParameterCandidates candidates
    )
    {
        var projects = CacheKeyBuilder
            .ProjectReferencesOf(compilation, [])
            .Select(project => project.Assembly)
            .ToList();

        if (!projects.Any(candidates.IsPackage))
            return [];

        return projects
            .SelectMany(assembly => TypesIn(assembly.GlobalNamespace))
            .SelectMany(type => type.GetMembers())
            .Where(member =>
                member.IsInlineMember()
                || (member is IMethodSymbol method && candidates.Includes(method))
            )
            .Select(member => member.Name)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static IEnumerable<INamedTypeSymbol> TypesIn(INamespaceOrTypeSymbol container) =>
        container
            .GetMembers()
            .OfType<INamespaceOrTypeSymbol>()
            .SelectMany(member =>
                member is INamedTypeSymbol type ? TypesIn(type).Prepend(type) : TypesIn(member)
            );

    private static ISymbol DeclarationOf(ISymbol member) =>
        member is IMethodSymbol method
            ? CalledDeclaration.Of(method).OriginalDefinition.AsDeclared()
            : member.OriginalDefinition.AsDeclared();

    private static IEnumerable<ISymbol> MembersNamedIn(Code code, HashSet<string> names)
    {
        foreach (var node in code.Root.DescendantNodesAndSelf())
        {
            switch (node)
            {
                case SimpleNameSyntax name when !names.Contains(name.Identifier.ValueText):
                    break;

                case SimpleNameSyntax
                or BaseObjectCreationExpressionSyntax
                or ConstructorInitializerSyntax
                or PrimaryConstructorBaseTypeSyntax:
                    var named = code.Model.GetSymbolInfo(node).Symbol;

                    if (named is IMethodSymbol or IPropertySymbol or IFieldSymbol)
                        yield return named;

                    break;

                case InitializerExpressionSyntax initializer
                    when initializer.IsKind(SyntaxKind.CollectionInitializerExpression):
                    foreach (var add in ImplicitCallSyntax.AddsOf(initializer, code.Model))
                        yield return add.Method;

                    break;

                case InterpolatedStringExpressionSyntax interpolated:
                    foreach (var append in ImplicitCallSyntax.AppendsOf(interpolated, code.Model))
                        yield return append.Method;

                    break;
            }
        }
    }

    private static IEnumerable<Code> ExpandedBodiesOf(ISymbol member)
    {
        var isPlainObjectConstructor =
            member is IMethodSymbol { MethodKind: MethodKind.Constructor }
            && member.ContainingType.HasPlainObject();

        var isExpanded = isPlainObjectConstructor || member.IsInlineMember();

        if (
            !isExpanded
            || ProjectReferenceSources.CompilationOf(member.ContainingAssembly) is not { } owner
        )
            yield break;

        foreach (var reference in member.DeclaringSyntaxReferences)
        {
            var declaration = reference.GetSyntax();

            yield return new Code(declaration, owner.GetSemanticModel(declaration.SyntaxTree));
        }
    }
}
