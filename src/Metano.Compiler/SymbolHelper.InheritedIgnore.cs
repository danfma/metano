using Metano.Annotations;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler;

public static partial class SymbolHelper
{
    private static ISymbol? AssociatedIgnoreOwner(ISymbol symbol) =>
        symbol switch
        {
            IMethodSymbol method => method.AssociatedSymbol,
            IFieldSymbol field => field.AssociatedSymbol,
            _ => null,
        };

    /// <summary>
    /// FR-114: only an applicable attribute's own Inherited flag propagates.
    /// Walk each declaration's interface mappings as well as its override chain,
    /// so a further override inherits an interface opt-in from its base class.
    /// </summary>
    private static bool HasInheritedIgnore(ISymbol symbol, TargetLanguage? target)
    {
        if (symbol is not (IMethodSymbol or IPropertySymbol or IEventSymbol))
            return false;

        for (var member = symbol; member is not null; member = OverriddenIgnoreMember(member))
        {
            if (
                !SymbolEqualityComparer.Default.Equals(member, symbol)
                && HasTargetableFlag(member, "Ignore", target, requireInherited: true)
            )
                return true;

            if (member.ContainingType is not { } owner)
                continue;

            foreach (var contract in owner.AllInterfaces)
            {
                foreach (var declaration in contract.GetMembers())
                {
                    if (
                        declaration.Kind != member.Kind
                        || !HasTargetableFlag(declaration, "Ignore", target, requireInherited: true)
                    )
                        continue;

                    var implementation = owner.FindImplementationForInterfaceMember(declaration);

                    if (
                        implementation is not null
                        && SymbolEqualityComparer.Default.Equals(
                            implementation.OriginalDefinition,
                            member.OriginalDefinition
                        )
                    )
                        return true;
                }
            }
        }

        return false;
    }

    private static ISymbol? OverriddenIgnoreMember(ISymbol member) =>
        member switch
        {
            IMethodSymbol method => method.OverriddenMethod,
            IPropertySymbol property => property.OverriddenProperty,
            IEventSymbol @event => @event.OverriddenEvent,
            _ => null,
        };
}
