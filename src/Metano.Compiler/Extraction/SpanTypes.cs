using System.Diagnostics.CodeAnalysis;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.Extraction;

/// <summary>
/// Recognizes the span types <c>System.Span&lt;T&gt;</c> and
/// <c>System.ReadOnlySpan&lt;T&gt;</c> (spec 011 FR-059, #730). A span is a view of
/// contiguous memory: every target keeps the viewed value itself (the array, or the
/// string a <c>ReadOnlySpan&lt;char&gt;</c> views), never a copy.
/// </summary>
public static class SpanTypes
{
    public const string SpanTypeName = "System.Span<T>";

    public const string ReadOnlySpanTypeName = "System.ReadOnlySpan<T>";

    /// <summary>Whether <paramref name="type"/> is <c>Span&lt;T&gt;</c> or <c>ReadOnlySpan&lt;T&gt;</c>.</summary>
    public static bool IsSpan([NotNullWhen(true)] ITypeSymbol? type) =>
        IsWritable(type) || IsReadOnly(type);

    /// <summary>Whether <paramref name="type"/> is <c>Span&lt;T&gt;</c>.</summary>
    public static bool IsWritable([NotNullWhen(true)] ITypeSymbol? type) =>
        type is INamedTypeSymbol { Arity: 1 } named && named.GetStableFullName() == SpanTypeName;

    /// <summary>Whether <paramref name="type"/> is <c>ReadOnlySpan&lt;T&gt;</c>.</summary>
    public static bool IsReadOnly([NotNullWhen(true)] ITypeSymbol? type) =>
        type is INamedTypeSymbol { Arity: 1 } named
        && named.GetStableFullName() == ReadOnlySpanTypeName;

    /// <summary>
    /// Whether <paramref name="type"/> is <c>ReadOnlySpan&lt;char&gt;</c>, which every
    /// target represents as the string it views.
    /// </summary>
    public static bool IsReadOnlyCharSpan([NotNullWhen(true)] ITypeSymbol? type) =>
        IsReadOnly(type) && HasCharElements(type);

    /// <summary>Whether <paramref name="type"/> is <c>Span&lt;char&gt;</c>.</summary>
    public static bool IsWritableCharSpan([NotNullWhen(true)] ITypeSymbol? type) =>
        IsWritable(type) && HasCharElements(type);

    /// <summary>Whether <paramref name="type"/> is <c>Span&lt;char&gt;</c> or <c>ReadOnlySpan&lt;char&gt;</c>.</summary>
    public static bool IsCharSpan([NotNullWhen(true)] ITypeSymbol? type) =>
        IsSpan(type) && HasCharElements(type);

    /// <summary>The element type of a span; <c>null</c> for any other type.</summary>
    public static ITypeSymbol? ElementTypeOf(ITypeSymbol? type) =>
        IsSpan(type) ? ((INamedTypeSymbol)type).TypeArguments[0] : null;

    private static bool HasCharElements(ITypeSymbol type) =>
        type is INamedTypeSymbol { TypeArguments: [{ SpecialType: SpecialType.System_Char }] };
}
