using Metano.Compiler.TypeScript.AST;
using Metano.Compiler.TypeScript.Transformation;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// Where a file group's <c>GetType()</c> calls meet the function that registers the classes
/// they may meet (<see cref="RuntimeTypeEmitter.RegistrationsFunction"/>): a call reads it
/// through <see cref="Reference"/>, which records that the file needs the function, so the
/// transform of the group declares it once, after the file's types, and only when a call
/// uses it. One instance per group transform; the group is transformed on one thread.
/// </summary>
internal sealed class RuntimeTypeRegistrationSite
{
    /// <summary>Whether a call of the group reads the function.</summary>
    public bool Used { get; private set; }

    /// <summary>The function, marked as read.</summary>
    public TsExpression Reference()
    {
        Used = true;

        return new TsIdentifier(RuntimeTypeEmitter.RegistrationsFunctionName);
    }
}
