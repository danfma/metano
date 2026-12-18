namespace Metano.Compiler.IR;

/// <summary>
/// The <see cref="IrRuntimeHelperCall.HelperName"/> values of the C# delegate
/// operations a target without multicast delegates runs through its runtime.
/// Each target that receives one maps it to its own export.
/// </summary>
public static class IrDelegateOperationNames
{
    /// <summary><c>Delegate.Combine(left, right)</c>: <c>left + right</c>, <c>+=</c>.</summary>
    public const string Combine = "DelegateCombine";

    /// <summary><c>Delegate.Remove(left, right)</c>: <c>left - right</c>, <c>-=</c>.</summary>
    public const string Remove = "DelegateRemove";

    /// <summary>
    /// A method group on an instance: <c>(receiver, method)</c>, equal for equal
    /// pairs, so that <c>-=</c> finds it.
    /// </summary>
    public const string Bind = "DelegateBind";
}
