using Metano.Compiler.IR;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// The <c>metano-runtime</c> export of each semantic runtime operation of the IR:
/// the one place that spells their names for the TypeScript target.
/// </summary>
internal static class RuntimeHelperExports
{
    public const string DelegateAdd = "delegateAdd";

    public const string DelegateRemove = "delegateRemove";

    public const string DelegateBind = "delegateBind";

    public const string DelegateEquals = "delegateEquals";

    /// <summary>
    /// The export of <paramref name="operationName"/>
    /// (<see cref="IrDelegateOperationNames"/>); <c>null</c> for any other name.
    /// </summary>
    public static string? ExportOf(string operationName) =>
        operationName switch
        {
            IrDelegateOperationNames.Combine => DelegateAdd,
            IrDelegateOperationNames.Remove => DelegateRemove,
            IrDelegateOperationNames.Bind => DelegateBind,
            IrDelegateOperationNames.AreEqual => DelegateEquals,
            _ => null,
        };
}
