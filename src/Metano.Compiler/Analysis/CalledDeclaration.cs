using Microsoft.CodeAnalysis;

namespace Metano.Compiler.Analysis;

/// <summary>
/// The declaration a call binds to, as the reified type parameter analysis knows it.
/// </summary>
internal static class CalledDeclaration
{
    /// <summary>
    /// <paramref name="callee"/>, except where Roslyn binds the call to a symbol that
    /// stands for another declaration, constructed over the type arguments the call binds:
    /// an extension method called on its receiver (<c>x.M()</c>) is the static method
    /// that declares it, and the static form of an extension block member
    /// (<c>Ext.M(x)</c>) is the member of the block.
    /// </summary>
    public static IMethodSymbol Of(IMethodSymbol callee) =>
        callee.GetConstructedReducedFrom() ?? BlockMemberImplementedBy(callee) ?? callee;

    private static IMethodSymbol? BlockMemberImplementedBy(IMethodSymbol callee)
    {
        if (callee is not { IsStatic: true, ContainingType: { IsStatic: true } })
            return null;

        var implementation = callee.OriginalDefinition;

        var member = implementation
            .ContainingType.GetTypeMembers()
            .Where(type => type.IsExtension)
            .SelectMany(block => block.GetMembers().OfType<IMethodSymbol>())
            .FirstOrDefault(candidate =>
                SymbolEqualityComparer.Default.Equals(
                    candidate.AssociatedExtensionImplementation?.OriginalDefinition,
                    implementation
                )
            );

        if (member is null || member.Arity == 0)
            return member;

        // The implementation declares the block's type parameters before the member's.
        return member.Construct([.. callee.TypeArguments.TakeLast(member.Arity)]);
    }
}
