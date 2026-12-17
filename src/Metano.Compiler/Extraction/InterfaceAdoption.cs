using Microsoft.CodeAnalysis;

namespace Metano.Compiler.Extraction;

/// <summary>
/// Whether a type takes on an interface contract itself: a contract the base type
/// already has is carried by the base.
/// </summary>
public static class InterfaceAdoption
{
    /// <summary>
    /// Whether the class or struct <paramref name="type"/> implements an interface
    /// <paramref name="isContract"/> accepts, and its base type does not.
    /// </summary>
    public static bool TakesOn(INamedTypeSymbol type, Func<INamedTypeSymbol, bool> isContract)
    {
        if (type.TypeKind is not (TypeKind.Class or TypeKind.Struct))
            return false;

        var inheritsContract = type.BaseType?.AllInterfaces.Any(isContract) is true;

        return type.AllInterfaces.Any(isContract) && !inheritsContract;
    }
}
