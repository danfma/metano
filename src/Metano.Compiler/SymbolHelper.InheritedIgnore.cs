using System.Runtime.CompilerServices;
using Metano.Annotations;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler;

public static partial class SymbolHelper
{
    /// <summary>The ignore answer per actual symbol and target, without retaining symbols.</summary>
    private static readonly ConditionalWeakTable<ISymbol, IgnoreAnswers> IgnoreResults = new();

    /// <summary>
    /// Three tri-state slots (untargeted, TypeScript, Dart): 0 unknown, 1 false, 2 true.
    /// A racing writer stores the same deterministic answer.
    /// </summary>
    private sealed class IgnoreAnswers
    {
        private int _untargeted;
        private int _typeScript;
        private int _dart;

        public bool GetOrCompute(ISymbol symbol, TargetLanguage? target)
        {
            ref var slot = ref SlotFor(target);
            var known = Volatile.Read(ref slot);

            if (known != 0)
                return known == 2;

            var answer = ComputeIgnore(symbol, target);
            Volatile.Write(ref slot, answer ? 2 : 1);

            return answer;
        }

        private ref int SlotFor(TargetLanguage? target)
        {
            switch (target)
            {
                case null:
                    return ref _untargeted;
                case TargetLanguage.TypeScript:
                    return ref _typeScript;
                case TargetLanguage.Dart:
                    return ref _dart;
                default:
                    throw new ArgumentOutOfRangeException(nameof(target), target, null);
            }
        }
    }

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
