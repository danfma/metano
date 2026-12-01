using Metano.Annotations;
using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.Extraction;

/// <summary>
/// The dispatcher overloads an emitted base class already declares for a
/// group, as the derived type sees them (spec 013 FR-025, naming.md § Root anchoring).
/// </summary>
internal static partial class MethodOverloadGroups
{
    /// <summary>
    /// The overloads an emitted base class's dispatcher declares for
    /// <paramref name="name"/>, as <paramref name="type"/> sees them; a
    /// <c>new</c> method of the type hides the base overload of its
    /// signature. <c>null</c> when no base dispatches the name.
    /// </summary>
    internal static IReadOnlyList<GroupMember>? InheritedOverloadsOf(
        INamedTypeSymbol type,
        string name,
        IReadOnlyList<GroupMember> declared,
        OverloadGroupingPolicy policy
    )
    {
        // Operators lower to static helpers of their own type, never to an
        // inherited dispatcher.
        if (declared.Any(member => member.IsOperator))
            return null;

        var inheritedSides = InheritedSidesOf(declared, policy)
            .Select(isStatic => DispatcherOverloadsAbove(type, name, isStatic, policy))
            .OfType<IReadOnlyList<GroupMember>>()
            .ToList();

        if (inheritedSides.Count == 0)
            return null;

        return inheritedSides
            .SelectMany(side => side)
            .Where(overload => !IsHiddenBy(declared, overload))
            .ToList();
    }

    /// <summary>A null side preserves the target's unfiltered inheritance traversal.</summary>
    private static IEnumerable<bool?> InheritedSidesOf(
        IReadOnlyList<GroupMember> declared,
        OverloadGroupingPolicy policy
    ) =>
        policy.SeparatesUndispatchedOverrideOverloads
            ? declared.Select(member => (bool?)member.IsStatic).Distinct()
            : [null];

    /// <summary>
    /// Whether a <c>new</c> method of <paramref name="declared"/> hides the
    /// inherited <paramref name="overload"/> of its signature. A synthesized
    /// member is overridden, never hidden.
    /// </summary>
    private static bool IsHiddenBy(IReadOnlyList<GroupMember> declared, GroupMember overload) =>
        declared.Any(member => member.Hides(overload));

    /// <summary>
    /// The dispatcher overloads the nearest emitted base declaring
    /// <paramref name="name"/> emits, constructed through
    /// <paramref name="type"/>'s base chain: the overloads every level adds,
    /// base-most first. <c>null</c> when that base's group is not
    /// dispatched.
    /// </summary>
    private static IReadOnlyList<GroupMember>? DispatcherOverloadsAbove(
        INamedTypeSymbol type,
        string name,
        bool? isStatic,
        OverloadGroupingPolicy policy
    )
    {
        for (
            var ancestor = type.BaseType;
            EmittedTypes.IsEmittedBase(ancestor, policy.Target);
            ancestor = ancestor!.BaseType
        )
        {
            var group = Of(ancestor!, policy)
                .FirstOrDefault(candidate =>
                    candidate.Name == name
                    && !candidate.IsSegregatedOverrides
                    && (
                        isStatic is null
                        || candidate.Members.Any(member => member.IsStatic == isStatic)
                    )
                );

            if (group is null)
                continue;

            var added = group
                .Members.Where(member =>
                    (isStatic is null || member.IsStatic == isStatic)
                    && member.Anchor?.Kind is not IrOverloadAnchorKind.Override
                )
                .Select(member => member.ConstructedIn(ancestor!))
                .ToList();

            if (group.InheritedOverloads is null)
            {
                var isDispatched = policy.SeparatesUndispatchedOverrideOverloads
                    ? group.IsDispatched
                    : group.Members.Count >= 2;

                return isDispatched ? added : null;
            }

            var above = (DispatcherOverloadsAbove(ancestor!, name, isStatic, policy) ?? []).Where(
                overload => !added.Any(own => own.HasSameParametersAs(overload))
            );

            return [.. above, .. added];
        }

        return null;
    }
}
