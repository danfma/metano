namespace Metano.Compiler.Extraction;

/// <summary>
/// How far the native collection a target keeps for a BCL collection type
/// answers one of its members
/// (<see cref="IrExtractionContext.NativeReadOnlyDictionaryMemberSupport"/>).
/// </summary>
public enum NativeMemberSupport
{
    /// <summary>The native collection has no counterpart.</summary>
    None,

    /// <summary>
    /// The counterpart can only be iterated or counted: the source of a
    /// <c>foreach</c>, or <c>.Length</c>.
    /// </summary>
    IterationOnly,

    /// <summary>The member works wherever C# uses it.</summary>
    Full,
}
