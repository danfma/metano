using Metano.Annotations;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.Extraction;

/// <summary>
/// .NET 9's <c>System.Threading.Lock</c>, which only serves as the gate of a <c>lock</c>
/// statement in the generated code (#783): TypeScript lowers it to the runtime's
/// <c>Lock</c> class (<c>Runtime/Locks.cs</c>), Dart to <c>Object</c>.
/// </summary>
internal static class ThreadingLockType
{
    public const string TypeName = "System.Threading.Lock";

    /// <summary>Whether <paramref name="type"/> is the lock type, annotated <c>Lock?</c> or not.</summary>
    public static bool Is(ITypeSymbol? type) =>
        type?.OriginalDefinition.ToDisplayString() == TypeName;

    /// <summary>
    /// Whether <paramref name="target"/> has no runtime library to declare the type in,
    /// so it lowers as its base, <c>object</c>.
    /// </summary>
    public static bool LowersToObjectOn(TargetLanguage? target) => target is TargetLanguage.Dart;
}
