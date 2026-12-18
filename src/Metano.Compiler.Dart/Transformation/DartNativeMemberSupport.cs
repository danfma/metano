using Metano.Compiler.Extraction;
using Metano.Compiler.IR;
using Metano.Compiler.Mappings;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.Dart.Transformation;

/// <summary>
/// How far Dart's <c>Map</c> answers a member of a BCL dictionary it stands
/// for: the members its declarative mappings give a Dart spelling. One that
/// .NET types as an <c>ImmutableArray</c> is an <c>Iterable</c> in Dart, so it
/// can only be iterated or counted.
/// </summary>
internal static class DartNativeMemberSupport
{
    public static NativeMemberSupport Of(DeclarativeMappingRegistry mappings, ISymbol member)
    {
        if (!HasDartSpelling(mappings, member))
            return NativeMemberSupport.None;

        return IsImmutableArrayProperty(member)
            ? NativeMemberSupport.IterationOnly
            : NativeMemberSupport.Full;
    }

    private static bool IsImmutableArrayProperty(ISymbol member) =>
        member is IPropertySymbol { Type: INamedTypeSymbol type }
        && CollectionKindResolver.KindOf(type) is IrCollectionKind.ImmutableArray;

    private static bool HasDartSpelling(DeclarativeMappingRegistry mappings, ISymbol member) =>
        member switch
        {
            IPropertySymbol => mappings.TryGetPropertyByFullName(
                member.ContainingType.GetStableFullName(),
                member.Name,
                out var property
            ) && property.DartName is not null,
            IMethodSymbol method => mappings.HasDartMappingFor(method),
            _ => false,
        };
}
