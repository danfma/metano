using System.Diagnostics.CodeAnalysis;
using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Extraction;

/// <summary>
/// The calls that make or use a <c>Span&lt;T&gt;</c> / <c>ReadOnlySpan&lt;T&gt;</c>
/// (spec 011 FR-059, #730). A span is the value it views, so most of its members
/// lower through the target's declarative mappings of the span types
/// (<c>Length</c>, <c>IsEmpty</c>, <c>ToArray()</c>, <c>Fill</c>). Three rules sit
/// beside them:
/// <list type="bullet">
///   <item>
///     <c>value.AsSpan(…)</c> is the value it views on every target: the array or
///     the string itself, or the substring of a string (a string never changes,
///     so the copy sees what the span sees).
///   </item>
///   <item>
///     A <c>ReadOnlySpan&lt;char&gt;</c> is the string it views, so its members
///     lower as the string members they mirror (<c>Slice</c> as <c>Substring</c>,
///     <c>ToArray()</c> as <c>ToCharArray()</c>, <c>ToString()</c> as the string
///     itself; see <c>IrExpressionExtractor.CharSpanAsString.cs</c>); so does
///     <c>Span&lt;char&gt;.ToString()</c>, as the <c>new string(char[])</c> it
///     equals. Any other member of a <c>ReadOnlySpan&lt;char&gt;</c> reports, since
///     the mappings of the span types address an array.
///   </item>
///   <item>
///     A member no mapping of the target lowers
///     (<see cref="IrExtractionContext.LowersMappedMember"/>) reports <c>MS0001</c>
///     and lowers to the throwing placeholder: emitted by name it would run the
///     array member of the same name, and <c>Slice</c> would return a copy where
///     C# returns a view that sees and makes the writes to the array.
///   </item>
/// </list>
/// </summary>
public sealed partial class IrExpressionExtractor
{
    /// <summary>
    /// An invocation rewriter (<see cref="Invocation.SpanCallRewriter"/>):
    /// <c>AsSpan</c> as the value it views, a call to an instance method of a span
    /// as the string member it mirrors, or reported when the target does not lower
    /// it; <c>null</c> for a call the target's mappings lower, and for any other
    /// call.
    /// </summary>
    internal IrExpression? RewriteSpanCall(InvocationExpressionSyntax call, IMethodSymbol? symbol)
    {
        if (call.Expression is not MemberAccessExpressionSyntax access)
            return null;

        if (IsAsSpanCall(symbol))
            return SpanOverValueOf(call, access.Expression, symbol);

        if (!IsSpanInstanceMethod(symbol))
            return null;

        if (CharSpanMemberCallOf(call, access.Expression, symbol) is { } stringCall)
            return stringCall;

        return LowersSpanMember(symbol, call.ArgumentList.Arguments.Count)
            ? null
            : ReportUnloweredSpanMember(call, symbol);
    }

    private static bool IsAsSpanCall([NotNullWhen(true)] IMethodSymbol? method) =>
        method is { Name: nameof(MemoryExtensions.AsSpan), ReducedFrom: not null }
        && IsMemoryExtensionsCall(method);

    private static bool IsSpanInstanceMethod([NotNullWhen(true)] IMethodSymbol? method) =>
        method is { IsStatic: false } && SpanTypes.IsSpan(method.ContainingType);

    /// <summary>
    /// Whether the target lowers <paramref name="method"/>, a member of a span other
    /// than a <c>ReadOnlySpan&lt;char&gt;</c> (whose mappings address an array, not
    /// the string it is).
    /// </summary>
    private bool LowersSpanMember(IMethodSymbol method, int argumentCount) =>
        !SpanTypes.IsReadOnlyCharSpan(method.ContainingType)
        && LowersMappedMember(method, argumentCount);

    /// <summary>
    /// Whether the target lowers <paramref name="method"/> through its declarative
    /// mappings (<see cref="IrExtractionContext.LowersMappedMember"/>).
    /// </summary>
    private bool LowersMappedMember(IMethodSymbol method, int argumentCount) =>
        _context.LowersMappedMember?.Invoke(method, argumentCount) ?? true;

    /// <summary>
    /// <c>value.AsSpan(…)</c> on every target: over a whole array or string, the value
    /// itself; over part of a string, the substring; over part of an array (or an
    /// <c>Index</c> / <c>Range</c> bound), or over another value (an
    /// <c>ArraySegment&lt;T&gt;</c>), reported, since the span would be a copy.
    /// </summary>
    private IrExpression SpanOverValueOf(
        InvocationExpressionSyntax call,
        ExpressionSyntax value,
        IMethodSymbol asSpan
    )
    {
        var viewsWhole = call.ArgumentList.Arguments.Count == 0;
        var viewed = _semantic.GetTypeInfo(value).Type;

        var span = (INamedTypeSymbol)asSpan.ReturnType;

        if (IsStringValued(viewed))
            return viewsWhole ? ViewedValueOf(value, span) : SubstringOf(call, value, asSpan);

        if (viewsWhole && viewed is IArrayTypeSymbol)
            return ViewedValueOf(value, span);

        return ReportUnloweredSpanMember(call, asSpan);
    }

    /// <summary>
    /// A part of a string by start and length, as the <c>Substring</c> it equals;
    /// reported for an <c>Index</c> or a <c>Range</c> bound.
    /// </summary>
    private IrExpression SubstringOf(
        InvocationExpressionSyntax call,
        ExpressionSyntax text,
        IMethodSymbol slice
    ) =>
        TakesOnlyInts(slice)
            ? MirroredMemberCall(text, nameof(string.Substring), call, slice)
            : ReportUnloweredSpanMember(call, slice);

    /// <summary>
    /// The call to a member of a char span as the string member it mirrors;
    /// <c>null</c> for a member that mirrors none, or of another span.
    /// </summary>
    private IrExpression? CharSpanMemberCallOf(
        InvocationExpressionSyntax call,
        ExpressionSyntax receiver,
        IMethodSymbol method
    )
    {
        if (SpanTypes.IsWritableCharSpan(method.ContainingType))
            return method.Name == nameof(ToString)
                ? StringOfCharArray(call, receiver, method)
                : null;

        if (!SpanTypes.IsReadOnlyCharSpan(method.ContainingType))
            return null;

        return method.Name switch
        {
            nameof(ToString) => Extract(receiver),
            nameof(ReadOnlySpan<int>.Slice) => SubstringOf(call, receiver, method),
            nameof(ReadOnlySpan<int>.ToArray) => MirroredMemberCall(
                receiver,
                nameof(string.ToCharArray),
                call,
                method
            ),
            _ => null,
        };
    }

    private static IrUnsupportedExpression ReportUnloweredSpanMember(
        InvocationExpressionSyntax call,
        IMethodSymbol method
    )
    {
        var reason = method.Name
            is nameof(ReadOnlySpan<int>.Slice)
                or nameof(MemoryExtensions.AsSpan)
            ? " A slice of an array would be a copy that neither sees nor makes the writes "
                + "to the array a span shares."
            : string.Empty;

        ReportUnsupportedFeature(
            MethodNameLocationOf(call),
            $"'{method.ContainingType.ToDisplayString()}.{method.Name}' has no counterpart "
                + $"on the value the span views; the call throws at run time.{reason}"
        );

        return new IrUnsupportedExpression(UnsupportedSpanKind);
    }
}
