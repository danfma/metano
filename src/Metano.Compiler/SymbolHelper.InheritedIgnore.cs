using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Metano.Annotations;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler;

public static partial class SymbolHelper
{
    /// <summary>The ignore answer per actual symbol and target, without retaining symbols.</summary>
    private static readonly ConditionalWeakTable<
        ISymbol,
        ConcurrentDictionary<(bool HasTarget, TargetLanguage Target), bool>
    > IgnoreResults = new();

    private static bool ComputeIgnore(ISymbol symbol, TargetLanguage? target) =>
        HasTargetableFlag(symbol, "Ignore", target)
        || HasInheritedIgnore(symbol, target)
        || (AssociatedIgnoreOwner(symbol) is { } owner && HasIgnore(owner, target));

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
