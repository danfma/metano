using Microsoft.CodeAnalysis;

namespace Metano.Compiler;

/// <summary>
/// The generic types a nested class, struct or interface is declared in. C# lets
/// the nested type use their type parameters without declaring them
/// (<c>Gen&lt;T&gt;.Sub : Gen&lt;T&gt;</c>), and a constructed reference carries
/// their type arguments (<c>Gen&lt;int&gt;.Sub</c>); a target that declares the
/// nested type outside its container must bind them itself (#436).
/// </summary>
public static class GenericContainers
{
    /// <summary>
    /// The type parameters of the generic containers of <paramref name="type"/>,
    /// outermost first; empty when no container is generic, and for an enum or a
    /// delegate, which cannot use them.
    /// </summary>
    public static IReadOnlyList<ITypeParameterSymbol> TypeParametersOf(INamedTypeSymbol type) =>
        [.. ContainersOf(type).SelectMany(container => container.TypeParameters)];

    /// <summary>
    /// How many type parameters <paramref name="type"/>'s generic containers declare
    /// (<see cref="TypeParametersOf"/>): the count a nested type's descriptor and
    /// slot place ahead of its own (#915).
    /// </summary>
    public static int ContainerArityOf(INamedTypeSymbol type) =>
        ContainersOf(type).Sum(container => container.TypeParameters.Length);

    /// <summary>
    /// The type arguments of the generic containers of the constructed
    /// <paramref name="type"/>, outermost first, matching
    /// <see cref="TypeParametersOf"/>.
    /// </summary>
    public static IReadOnlyList<ITypeSymbol> TypeArgumentsOf(INamedTypeSymbol type) =>
        [.. ContainersOf(type).SelectMany(container => container.TypeArguments)];

    /// <summary>
    /// The type parameters a declaration of <paramref name="type"/> lowered outside
    /// its containers declares: those of its generic containers, outermost first,
    /// then its own.
    /// </summary>
    public static IReadOnlyList<ITypeParameterSymbol> DeclaredTypeParametersOf(
        INamedTypeSymbol type
    ) => [.. TypeParametersOf(type), .. type.TypeParameters];

    /// <summary>
    /// The type arguments of the constructed <paramref name="type"/> matching
    /// <see cref="DeclaredTypeParametersOf"/>: its containers', then its own.
    /// </summary>
    public static IReadOnlyList<ITypeSymbol> DeclaredTypeArgumentsOf(INamedTypeSymbol type) =>
        [.. TypeArgumentsOf(type), .. type.TypeArguments];

    /// <summary>
    /// Each declared type parameter of the constructed <paramref name="type"/>'s
    /// definition with its argument (<see cref="DeclaredTypeParametersOf"/>,
    /// <see cref="DeclaredTypeArgumentsOf"/>).
    /// </summary>
    public static IEnumerable<(
        ITypeParameterSymbol Parameter,
        ITypeSymbol Argument
    )> DeclaredParameterArgumentPairsOf(INamedTypeSymbol type) =>
        DeclaredTypeParametersOf(type.OriginalDefinition).Zip(DeclaredTypeArgumentsOf(type));

    private static IEnumerable<INamedTypeSymbol> ContainersOf(INamedTypeSymbol type)
    {
        if (type.TypeKind is not (TypeKind.Class or TypeKind.Struct or TypeKind.Interface))
            return [];

        var containers = new List<INamedTypeSymbol>();

        for (
            var current = type.ContainingType;
            current is not null;
            current = current.ContainingType
        )
            containers.Insert(0, current);

        return containers;
    }
}
