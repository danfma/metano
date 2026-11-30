using Metano.Compiler.IR;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// A single inherited virtual keeps the plain name. New overloads beside it expose
/// only their claimed fast paths, never a dispatcher that would replace it (#841).
/// </summary>
internal static class UndispatchedOverrideOverloads
{
    public static bool KeepsPlainName(IrMethodDeclaration method) =>
        !method.IsStatic && method.HasReservedPlainName;
}
