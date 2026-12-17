using Microsoft.CodeAnalysis;

namespace Metano.Compiler.Extraction;

/// <summary>
/// Recognizes the BCL types of an asynchronous stream (#625):
/// <c>IAsyncEnumerable&lt;T&gt;</c>, its cursor <c>IAsyncEnumerator&lt;T&gt;</c>, the
/// <c>ConfigureAwait</c> wrapper <c>ConfiguredCancelableAsyncEnumerable&lt;T&gt;</c> and
/// the <c>CancellationToken</c> the stream is enumerated with.
/// </summary>
public static class AsyncStreamTypes
{
    public const string CancellationTokenNamespace = "System.Threading";

    public const string CancellationTokenName = "CancellationToken";

    public const string CancellationTokenTypeName =
        $"{CancellationTokenNamespace}.{CancellationTokenName}";

    public const string CancellationTokenSourceTypeName =
        $"{CancellationTokenNamespace}.CancellationTokenSource";

    /// <summary>The class that declares the BCL's asynchronous stream extensions.</summary>
    public const string ExtensionsTypeName = "System.Threading.Tasks.TaskAsyncEnumerableExtensions";

    public const string SequenceTypeName = "System.Collections.Generic.IAsyncEnumerable<T>";

    public const string CursorTypeName = "System.Collections.Generic.IAsyncEnumerator<T>";

    public const string ConfiguredSequenceTypeName =
        "System.Runtime.CompilerServices.ConfiguredCancelableAsyncEnumerable<T>";

    public const string ConfiguredCursorTypeName = $"{ConfiguredSequenceTypeName}.Enumerator";

    /// <summary>Whether <paramref name="type"/> is <c>IAsyncEnumerable&lt;T&gt;</c>.</summary>
    public static bool IsSequence(INamedTypeSymbol type) => IsDefinedAs(type, SequenceTypeName);

    /// <summary>Whether <paramref name="type"/> is <c>IAsyncEnumerator&lt;T&gt;</c>.</summary>
    public static bool IsCursor(INamedTypeSymbol type) => IsDefinedAs(type, CursorTypeName);

    /// <summary>Whether <paramref name="type"/> is <c>CancellationToken</c>.</summary>
    public static bool IsCancellationToken(ITypeSymbol type) =>
        IsDefinedAs(type, CancellationTokenTypeName);

    /// <summary>
    /// Whether an <c>await foreach</c> over <paramref name="type"/> enumerates an
    /// <c>IAsyncEnumerable&lt;T&gt;</c>: the type is or implements one, or is the
    /// <c>ConfigureAwait</c> wrapper of one, whose call is erased.
    /// </summary>
    public static bool IsEnumeratedAsSequence(INamedTypeSymbol type) =>
        IsSequence(type)
        || type.AllInterfaces.Any(IsSequence)
        || IsDefinedAs(type, ConfiguredSequenceTypeName);

    private static bool IsDefinedAs(ITypeSymbol type, string definition) =>
        type.OriginalDefinition.ToDisplayString() == definition;
}
