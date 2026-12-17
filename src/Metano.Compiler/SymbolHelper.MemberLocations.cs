using Microsoft.CodeAnalysis;

namespace Metano.Compiler;

public static partial class SymbolHelper
{
    /// <summary>
    /// Where the member of <paramref name="type"/> named <paramref name="memberName"/> is
    /// declared, or the type's own location when it declares none by that name.
    /// </summary>
    public static Location? LocationOfMember(this INamedTypeSymbol type, string memberName) =>
        type.GetMembers(memberName).FirstOrDefault()?.Locations.FirstOrDefault()
        ?? type.Locations.FirstOrDefault();
}
