namespace Metano.Compiler.IR;

/// <summary>A block-scoped callable, with neutral facts about its enclosing-instance capture.</summary>
public sealed record IrLocalFunctionStatement(
    IrMethodDeclaration Function,
    bool UsesContainingInstance,
    bool IsReferencedBeforeDeclaration
) : IrStatement;
