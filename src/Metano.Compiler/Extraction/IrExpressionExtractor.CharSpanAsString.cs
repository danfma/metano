using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Extraction;

/// <summary>
/// A <c>ReadOnlySpan&lt;char&gt;</c> is the string it views (spec 011 FR-059, #730),
/// so the calls on one that no mapping of the span types lowers lower as the
/// <c>string</c> members they mirror, on every target: <c>Slice</c> as
/// <c>Substring</c>, <c>ToArray()</c> as <c>ToCharArray()</c>, and a
/// <c>System.MemoryExtensions</c> call as the instance <c>string</c> method of the
/// same name (<see cref="MirroredStringCallOf"/>). The arguments are passed in the
/// order of the parameters they bind to, as the <c>string</c> method declares them.
/// </summary>
public sealed partial class IrExpressionExtractor
{
    private INamedTypeSymbol StringType =>
        _semantic.Compilation.GetSpecialType(SpecialType.System_String);

    /// <summary>
    /// A <c>System.MemoryExtensions</c> call on a string (a <c>string</c> or a
    /// <c>ReadOnlySpan&lt;char&gt;</c>) that no mapping of the target lowers, as the
    /// string member it mirrors: <c>SequenceEqual(other)</c> as
    /// <c>string.Equals(a, b)</c>, and any other method as the instance string
    /// method of the same name whose parameters are the call's with each
    /// <c>ReadOnlySpan&lt;char&gt;</c> a <c>string</c> (<c>Equals(other,
    /// comparison)</c>, <c>StartsWith(value, comparison)</c>, <c>Trim(c)</c>, …),
    /// when the target lowers that method. <c>null</c> for a call in the static
    /// form, on another receiver, with an argument that is not a string, or that
    /// mirrors no string member.
    /// </summary>
    private IrExpression? MirroredStringCallOf(
        InvocationExpressionSyntax call,
        IMethodSymbol method
    )
    {
        if (!IsReducedCallOnString(call, method))
            return null;

        var receiver = QualifiedMemberSyntax.From(call.Expression)!.Value.Receiver;

        if (IsTextComparison(call, method))
            return StringEqualsCall(receiver, call.ArgumentList.Arguments[0].Expression);

        return LoweredStringMirrorOf(method, call.ArgumentList.Arguments.Count) is { } mirrored
            ? StringMemberCall(receiver, mirrored, call, method)
            : null;
    }

    /// <summary>
    /// Whether <paramref name="call"/> is a reduced extension call
    /// (<c>text.M(…)</c>, <c>text?.M(…)</c>) on a string that passes no chars that
    /// are not a string.
    /// </summary>
    private bool IsReducedCallOnString(InvocationExpressionSyntax call, IMethodSymbol method) =>
        IsReducedCall(call, method) && IsCallOnStringOnly(call);

    private static bool IsReducedCall(InvocationExpressionSyntax call, IMethodSymbol method) =>
        method.ReducedFrom is not null && QualifiedMemberSyntax.From(call.Expression) is not null;

    private bool IsCallOnStringOnly(InvocationExpressionSyntax call) =>
        HasStringReceiver(call) && !PassesNonStringCharsAsCharSpan(call);

    private static bool IsTextComparison(InvocationExpressionSyntax call, IMethodSymbol method) =>
        method.Name == nameof(MemoryExtensions.SequenceEqual)
        && call.ArgumentList.Arguments.Count == 1;

    /// <summary>
    /// The instance <c>string</c> method <paramref name="method"/> mirrors
    /// (<see cref="MirroredStringMethodOf"/>) when the target lowers it with
    /// <paramref name="argumentCount"/> arguments; <c>null</c> otherwise.
    /// </summary>
    private IMethodSymbol? LoweredStringMirrorOf(IMethodSymbol method, int argumentCount) =>
        MirroredStringMethodOf(method) is { } mirrored && IsLoweredWith(mirrored, argumentCount)
            ? mirrored
            : null;

    private bool IsLoweredWith(IMethodSymbol method, int argumentCount) =>
        argumentCount == method.Parameters.Length && LowersMappedMember(method, argumentCount);

    /// <summary>
    /// The instance <c>string</c> method of <paramref name="method"/>'s name whose
    /// parameters are <paramref name="method"/>'s, a <c>ReadOnlySpan&lt;char&gt;</c>
    /// read as a <c>string</c>; <c>null</c> when <c>string</c> declares none.
    /// </summary>
    private IMethodSymbol? MirroredStringMethodOf(IMethodSymbol method) =>
        StringType
            .GetMembers(method.Name)
            .OfType<IMethodSymbol>()
            .FirstOrDefault(candidate =>
                !candidate.IsStatic
                && candidate.Parameters.Length == method.Parameters.Length
                && candidate
                    .Parameters.Zip(method.Parameters)
                    .All(pair => MirrorsParameter(pair.First.Type, pair.Second.Type))
            );

    private static bool MirrorsParameter(ITypeSymbol stringParameter, ITypeSymbol spanParameter) =>
        SpanTypes.IsReadOnlyCharSpan(spanParameter)
            ? stringParameter.SpecialType == SpecialType.System_String
            : SymbolEqualityComparer.Default.Equals(stringParameter, spanParameter);

    /// <summary>
    /// Whether <paramref name="method"/> takes a start and a length as ints, not an
    /// <c>Index</c> or a <c>Range</c>.
    /// </summary>
    private static bool TakesOnlyInts(IMethodSymbol method) =>
        method.Parameters.All(parameter => parameter.Type.SpecialType == SpecialType.System_Int32);

    /// <summary>
    /// Whether <paramref name="call"/> passes, where a <c>ReadOnlySpan&lt;char&gt;</c>
    /// is expected, chars that are not a string (a <c>char[]</c>, a
    /// <c>Span&lt;char&gt;</c>): a string method would receive an array.
    /// </summary>
    private bool PassesNonStringCharsAsCharSpan(InvocationExpressionSyntax call) =>
        call.ArgumentList.Arguments.Any(argument =>
            ConvertsNonStringCharsToCharSpan(argument.Expression)
        );

    /// <summary>
    /// <c>string.Equals(left, right)</c>, the ordinal comparison of two strings;
    /// <c>null</c> when the target does not lower it, so the call reports.
    /// </summary>
    private IrCallExpression? StringEqualsCall(ExpressionSyntax left, ExpressionSyntax right)
    {
        var equals = StringType
            .GetMembers(nameof(string.Equals))
            .OfType<IMethodSymbol>()
            .First(IsTwoStringEquals);

        if (!LowersMappedMember(equals, 2))
            return null;

        return new IrCallExpression(
            new IrMemberAccess(new IrTypeReference(nameof(String)), equals.Name),
            [new IrArgument(Extract(left)), new IrArgument(Extract(right))],
            Origin: BuildOrigin(equals)
        );
    }

    private static bool IsTwoStringEquals(IMethodSymbol method) =>
        method
            is {
                IsStatic: true,
                Parameters: [
                    { Type.SpecialType: SpecialType.System_String },
                    { Type.SpecialType: SpecialType.System_String },
                ]
            };

    /// <summary>
    /// The call of the instance <c>string</c> method <paramref name="name"/> that a
    /// member of a char span (<paramref name="source"/>) mirrors, when the target
    /// lowers it (<see cref="IrExtractionContext.LowersMappedMember"/>); reported
    /// otherwise, so the member never runs by name on the string.
    /// </summary>
    private IrExpression MirroredMemberCall(
        ExpressionSyntax receiver,
        string name,
        InvocationExpressionSyntax call,
        IMethodSymbol source
    )
    {
        var mirrored = StringMethod(name, call.ArgumentList.Arguments.Count);

        return LowersMappedMember(mirrored, call.ArgumentList.Arguments.Count)
            ? StringMemberCall(receiver, mirrored, call, source)
            : ReportUnloweredSpanMember(call, source);
    }

    /// <summary>
    /// The call of the instance <c>string</c> method <paramref name="method"/> on
    /// <paramref name="receiver"/>, with the arguments <paramref name="call"/> passes
    /// to <paramref name="source"/> in the order of the parameters they bind to
    /// (<c>s.AsSpan(length: 1, start: 2)</c> → <c>Substring(2, 1)</c>).
    /// </summary>
    private IrCallExpression StringMemberCall(
        ExpressionSyntax receiver,
        IMethodSymbol method,
        InvocationExpressionSyntax call,
        IMethodSymbol source
    ) =>
        new(
            new IrMemberAccess(Extract(receiver), method.Name),
            [
                .. call
                    .ArgumentList.Arguments.OrderBy(argument =>
                        BoundParameterOf(argument, source).Ordinal
                    )
                    .Select(argument => ExtractArgument(argument) with { Name = null }),
            ],
            Origin: BuildOrigin(method)
        );

    /// <summary>
    /// <c>new string(chars)</c> over the array a <c>Span&lt;char&gt;</c> views: the
    /// string of its chars, a copy as in .NET; reported when the target does not
    /// lower that constructor.
    /// </summary>
    private IrExpression StringOfCharArray(
        InvocationExpressionSyntax call,
        ExpressionSyntax chars,
        IMethodSymbol toString
    )
    {
        var constructor = StringType.InstanceConstructors.First(candidate =>
            candidate.Parameters
                is [{ Type: IArrayTypeSymbol { ElementType.SpecialType: SpecialType.System_Char } }]
        );

        if (!LowersMappedMember(constructor, 1))
            return ReportUnloweredSpanMember(call, toString);

        return new IrNewExpression(
            new IrPrimitiveTypeRef(IrPrimitive.String),
            [new IrArgument(Extract(chars))],
            Origin: BuildOrigin(constructor)
        );
    }

    private IMethodSymbol StringMethod(string name, int parameterCount) =>
        StringType
            .GetMembers(name)
            .OfType<IMethodSymbol>()
            .First(method => !method.IsStatic && method.Parameters.Length == parameterCount);
}
