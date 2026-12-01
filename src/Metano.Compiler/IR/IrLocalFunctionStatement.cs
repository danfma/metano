namespace Metano.Compiler.IR;

/// <summary>A block-scoped callable, with neutral facts about its enclosing-instance capture.</summary>
public sealed record IrLocalFunctionStatement(
    IrMethodDeclaration Function,
    bool UsesContainingInstance,
    bool IsReferencedBeforeDeclaration
) : IrStatement
{
    /// <summary>Source identity, independent of names reused in disjoint scopes.</summary>
    public int DeclarationId { get; init; } = -1;

    /// <summary>Symbol-resolved local-function references, including deferred bodies.</summary>
    public IReadOnlyList<int> ReferencedDeclarationIds { get; init; } = [];
}
