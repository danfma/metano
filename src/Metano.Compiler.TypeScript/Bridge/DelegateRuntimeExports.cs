using Metano.Compiler.IR;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// The <c>metano-runtime</c> exports that run C# delegate operations: the one
/// place that spells their names for the TypeScript target.
/// </summary>
internal static class DelegateRuntimeExports
{
    public const string Add = "delegateAdd";

    public const string Remove = "delegateRemove";

    public const string Bind = "delegateBind";

    /// <summary>
    /// The export of the semantic <paramref name="operationName"/>
    /// (<see cref="IrDelegateOperationNames"/>); <c>null</c> for any other name.
    /// </summary>
    public static string? ExportOf(string operationName) =>
        operationName switch
        {
            IrDelegateOperationNames.Combine => Add,
            IrDelegateOperationNames.Remove => Remove,
            IrDelegateOperationNames.Bind => Bind,
            _ => null,
        };
}
