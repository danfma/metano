using Metano.Compiler.Diagnostics;
using Metano.Compiler.Frontend.Roslyn;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.Extraction;

/// <summary>Rejects shapes whose plain-name override cannot coexist with dispatch (W16-2).</summary>
internal static class UndispatchedOverrideShapeReporter
{
    public static void Report(INamedTypeSymbol type, OverloadGroupingPolicy policy)
    {
        if (!policy.SeparatesUndispatchedOverrideOverloads)
            return;

        foreach (var group in MethodOverloadGroups.Of(type, policy))
        {
            var multipleRoots = group.IsSegregatedOverrides && group.Members.Count >= 2;

            var interfaceConflict =
                group.RequiresDistinctNames
                && group.DeclaredMembers.Any(member =>
                    MethodOverloadGroups.ImplementsTranspiledInterfaceMember(
                        type,
                        member.Symbol,
                        policy.Target
                    )
                );

            var inheritedInterfaceConflict =
                group.Members.Any(member =>
                    !member.IsStatic
                    && member.Anchor?.Root
                        is DeclaredRoot { Method.ContainingType.TypeKind: TypeKind.Interface }
                ) && MethodOverloadGroups.AncestorReservesName(type, group.Name, policy);

            if (!multipleRoots && !interfaceConflict && !inheritedInterfaceConflict)
                continue;

            ExtractionDiagnostics.Report(
                new MetanoDiagnostic(
                    MetanoDiagnosticSeverity.Error,
                    DiagnosticCodes.UnsupportedFeature,
                    $"'{type.Name}.{group.Name}' cannot preserve its inherited plain-name override "
                        + (
                            multipleRoots
                                ? "alongside multiple undispatched override roots."
                                : "alongside a transpiled interface implementation."
                        ),
                    group.DeclaredMembers.FirstOrDefault()?.Symbol.Locations.FirstOrDefault()
                        ?? type.Locations.FirstOrDefault()
                )
            );
        }
    }
}
