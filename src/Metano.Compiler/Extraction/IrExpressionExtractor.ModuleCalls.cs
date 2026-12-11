using Microsoft.CodeAnalysis;

namespace Metano.Compiler.Extraction;

public sealed partial class IrExpressionExtractor
{
    /// <summary>
    /// Whether <paramref name="symbol"/> is a static method or a module-state field or
    /// property of an extension container the toolchain emits
    /// (<see cref="SymbolHelper.IsEmittedExtensionContainer"/>): the fact a target that
    /// emits such a class as a module reads to flatten the call (#554) or the access to
    /// its module variable (#859).
    /// </summary>
    private bool IsStaticMemberOfExtensionContainer(ISymbol symbol) =>
        IsFlattenableStaticMember(symbol)
        && symbol.ContainingType is { } owner
        && owner.IsEmittedExtensionContainer(_target);

    /// <summary>
    /// Whether <paramref name="symbol"/> is a member a module-shaped class flattens:
    /// a static ordinary method or a module-state field or property.
    /// </summary>
    private bool IsFlattenableStaticMember(ISymbol symbol) =>
        symbol is IMethodSymbol { IsStatic: true, MethodKind: MethodKind.Ordinary }
        || IrModuleVariableExtractor.IsModuleState(symbol.OriginalDefinition, _target);
}
