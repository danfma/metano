using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Analysis;

/// <summary>
/// Symbol and syntax facts the reified type parameter analysis, the runtime question
/// scanner and the extractor share.
/// </summary>
internal static class ReifiedSymbols
{
    /// <summary>
    /// Whether <paramref name="site"/> sits in a parameter's default value, which
    /// runs before a method's trailing descriptor parameters are bound.
    /// </summary>
    public static bool IsInParameterDefault(SyntaxNode site) =>
        site.Ancestors()
            .OfType<EqualsValueClauseSyntax>()
            .Any(clause => clause.Parent is ParameterSyntax);

    /// <summary>
    /// The generic struct <paramref name="creation"/> builds through C#'s implicit
    /// parameterless constructor, with no initializer: a construction whose value
    /// is the struct's zero value. <c>null</c> for any other construction; a
    /// non-generic struct's constructor takes the implicit parameterless overload as
    /// a branch of its own.
    /// </summary>
    public static INamedTypeSymbol? ImplicitZeroValueStructOf(
        BaseObjectCreationExpressionSyntax creation,
        IMethodSymbol? constructor
    ) =>
        creation.Initializer is null
        && constructor
            is {
                IsImplicitlyDeclared: true,
                Parameters.IsEmpty: true,
                ContainingType: { IsValueType: true, IsGenericType: true } structType,
            }
            ? structType
            : null;

    /// <summary>
    /// Whether a struct's zero value reads the descriptor of
    /// <paramref name="argument"/>, bound to <paramref name="parameter"/> (#851): the
    /// parameter is one the zero value stores a default of
    /// (<paramref name="readParameters"/>), and the argument is not a reference
    /// type or a nullable value type, whose default is <c>null</c> either way, nor
    /// one whose descriptor gives no zero value
    /// (<see cref="RoslynTypeQueries.LacksZeroValueDescriptor"/>).
    /// </summary>
    public static bool IsReadByZeroValue(
        ITypeParameterSymbol parameter,
        ITypeSymbol argument,
        IReadOnlyCollection<ITypeParameterSymbol> readParameters
    ) =>
        !argument.IsReferenceType
        && !argument.IsNullableValueType()
        && !argument.LacksZeroValueDescriptor()
        && readParameters.Contains(parameter, SymbolEqualityComparer.Default);

    /// <summary>The type parameters <paramref name="type"/> is, or is built from.</summary>
    public static IEnumerable<ITypeParameterSymbol> CollectTypeParameters(ITypeSymbol type)
    {
        switch (type)
        {
            case ITypeParameterSymbol tp:
                yield return tp;
                break;
            case IArrayTypeSymbol arr:
                foreach (var tp in CollectTypeParameters(arr.ElementType))
                    yield return tp;

                break;
            case INamedTypeSymbol named:
                if (named.ContainingType is { } container)
                {
                    foreach (var tp in CollectTypeParameters(container))
                        yield return tp;
                }

                foreach (var arg in named.TypeArguments)
                {
                    foreach (var tp in CollectTypeParameters(arg))
                        yield return tp;
                }

                break;
        }
    }

    /// <summary>
    /// Whether <paramref name="parameter"/> belongs to a type that the type of
    /// <paramref name="reader"/>, a member or a type, is nested in: a nested type holds no
    /// descriptor of its container's type arguments.
    /// </summary>
    public static bool IsContainerParameterOf(ITypeParameterSymbol parameter, ISymbol reader)
    {
        if (parameter.DeclaringType is not { } declaring)
            return false;

        var member = MemberOf(reader);

        for (
            var container = (member as INamedTypeSymbol ?? member.ContainingType)?.ContainingType;
            container is not null;
            container = container.ContainingType
        )
        {
            if (
                SymbolEqualityComparer.Default.Equals(
                    container.OriginalDefinition,
                    declaring.OriginalDefinition
                )
            )
                return true;
        }

        return false;
    }

    /// <summary>
    /// The member <paramref name="symbol"/> sits in: the symbol itself, or the member
    /// that declares the lambdas (and, with <paramref name="throughLocalFunctions"/>, the
    /// local functions) around it.
    /// </summary>
    public static ISymbol MemberOf(ISymbol symbol, bool throughLocalFunctions = true)
    {
        var current = symbol;

        while (
            current is IMethodSymbol { ContainingSymbol: { } parent } method
            && (
                method.MethodKind is MethodKind.AnonymousFunction
                || (throughLocalFunctions && method.MethodKind is MethodKind.LocalFunction)
            )
        )
            current = parent;

        return current;
    }

    /// <summary>
    /// Whether a hidden parameter can describe <paramref name="parameter"/>: a generic
    /// local function takes none, so nothing describes the ones it declares.
    /// </summary>
    public static bool IsDescribable(ITypeParameterSymbol parameter) =>
        parameter.DeclaringMethod is not { MethodKind: MethodKind.LocalFunction };

    /// <summary>
    /// The type parameters of <paramref name="type"/> a hidden parameter can describe
    /// (<see cref="IsDescribable"/>).
    /// </summary>
    public static IEnumerable<ITypeParameterSymbol> CollectDescribableTypeParameters(
        ITypeSymbol type
    ) => CollectTypeParameters(type).Where(IsDescribable);

    /// <summary>
    /// The type arguments a call to <paramref name="callee"/> binds to parameters it is
    /// reified for: its own, and, on a static, its containing type's.
    /// </summary>
    public static IEnumerable<ITypeSymbol> ArgumentsBoundTo(
        IMethodSymbol callee,
        IReadOnlySet<ITypeParameterSymbol> reified
    )
    {
        var definition = callee.OriginalDefinition;

        var parameters = definition.TypeParameters.Concat(
            callee.IsStatic ? definition.ContainingType.TypeParameters : []
        );

        var arguments = callee.TypeArguments.Concat(
            callee.IsStatic ? callee.ContainingType.TypeArguments : []
        );

        return parameters
            .Zip(arguments)
            .Where(binding => reified.Contains(binding.First))
            .Select(binding => binding.Second);
    }

    /// <summary>A public or protected member of a public or protected type.</summary>
    public static bool IsExportedMember(IMethodSymbol method) =>
        method.DeclaredAccessibility is Accessibility.Public or Accessibility.Protected
        && method.ContainingType.DeclaredAccessibility
            is Accessibility.Public
                or Accessibility.Protected;

    /// <summary>
    /// Whether <paramref name="constructor"/> leaves any of its containing
    /// type's own type parameters unreferenced by its parameter types.
    /// </summary>
    public static bool HasUnreferencedConstructorTypeParameter(IMethodSymbol? constructor)
    {
        if (constructor is null)
            return false;

        var definition = constructor.OriginalDefinition;

        var referenced = definition
            .Parameters.SelectMany(parameter => CollectTypeParameters(parameter.Type))
            .ToHashSet(SymbolEqualityComparer.Default);

        // Only the constructed type's own parameters need this occurrence check;
        // TypeScript's KeepsTypeArguments separately retains container arguments.
        return definition.ContainingType.TypeParameters.Any(parameter =>
            !referenced.Contains(parameter)
        );
    }
}
