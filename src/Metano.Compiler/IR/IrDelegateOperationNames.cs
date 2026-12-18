namespace Metano.Compiler.IR;

/// <summary>
/// The <see cref="IrRuntimeHelperCall.HelperName"/> values of the C# delegate
/// operations that a target runs through its runtime
/// (<c>IrExtractionContext.RunsDelegateOperations</c>). Each such target maps
/// them to its own exports.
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

    /// <summary><c>==</c> and <c>Equals</c> over two delegate values.</summary>
    /// <remarks>Not called <c>Equals</c>, which would hide <see cref="object.Equals(object)"/>.</remarks>
    public const string AreEqual = "DelegateEquals";
}
