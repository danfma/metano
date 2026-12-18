using System.Diagnostics.CodeAnalysis;
using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Extraction;

/// <summary>
/// The members of <c>Span&lt;T&gt;</c> and <c>ReadOnlySpan&lt;T&gt;</c> (spec 011
/// FR-059, #730). A span is the value it views, so most members lower through the
/// target's declarative mappings of the span types (<c>Length</c>, <c>IsEmpty</c>,
/// <c>ToArray()</c>, <c>Fill</c>). Two rules sit beside them:
/// <list type="bullet">
///   <item>
///     A <c>ReadOnlySpan&lt;char&gt;</c> is the string it views, so its members
///     lower as the string members they mirror: <c>Slice</c> as
///     <c>Substring</c>, <c>ToArray()</c> as <c>ToCharArray()</c>,
///     <c>ToString()</c> as the string itself; so does
///     <c>Span&lt;char&gt;.ToString()</c>, as the <c>new string(char[])</c> it
///     equals. Any other member of a <c>ReadOnlySpan&lt;char&gt;</c> reports, since
///     the mappings of the span types address an array.
///   </item>
///   <item>
///     A member no mapping of the target lowers reports <c>MS0001</c> and lowers
///     to the throwing placeholder, as an unlowered <c>MemoryExtensions</c> call
///     does: emitted by name it would run the array member of the same name, and
///     <c>Slice</c> would return a copy where C# returns a view that sees and
///     makes writes to the array.
///   </item>
/// </list>
/// </summary>
public sealed partial class IrExpressionExtractor
{
    private const string UnloweredSpanMemberKind = "UnloweredSpanMember";

    /// <summary>
    /// An invocation rewriter (<see cref="Invocation.SpanMemberCallRewriter"/>): a
    /// call to an instance method of a span, lowered as the string member it
    /// mirrors, or reported when the target does not lower it; <c>null</c> for a
    /// call the target's mappings lower, and for any other call.
    /// </summary>
    internal IrExpression? RewriteSpanMemberCall(
        InvocationExpressionSyntax call,
        IMethodSymbol? symbol
    )
    {
        if (IsAsSpanCall(symbol) && call.Expression is MemberAccessExpressionSyntax viewed)
            return SpanOverValueOf(call, viewed.Expression, symbol);

        if (
            symbol is not { IsStatic: false }
            || !SpanTypes.IsSpan(symbol.ContainingType)
            || call.Expression is not MemberAccessExpressionSyntax access
        )
            return null;

        if (CharSpanMemberCallOf(call, access.Expression, symbol) is { } stringCall)
            return stringCall;

        var lowers =
            !SpanTypes.IsCharReadOnly(symbol.ContainingType)
            && LowersByTargetMapping(symbol, call.ArgumentList.Arguments.Count);

        return lowers ? null : ReportUnloweredSpanMember(call, symbol);
    }

    /// <summary>
    /// <c>value.AsSpan(…)</c> on every target: over a whole array or string, the value
    /// itself; over part of a string, the substring (a string never changes, so the
    /// copy sees what the span sees); over part of an array (or an <c>Index</c> /
    /// <c>Range</c> bound), reported, since the slice would be a copy.
    /// </summary>
    private IrExpression SpanOverValueOf(
        InvocationExpressionSyntax call,
        ExpressionSyntax value,
        IMethodSymbol asSpan
    )
    {
        var arguments = call.ArgumentList.Arguments;

        if (arguments.Count == 0)
            return Extract(value);

        if (IsStringValued(_semantic.GetTypeInfo(value).Type) && TakesOnlyInts(asSpan))
            return StringMemberCall(value, "Substring", arguments);

        return ReportUnloweredSpanMember(call, asSpan);
    }

    private static bool IsAsSpanCall([NotNullWhen(true)] IMethodSymbol? method) =>
        method is { Name: "AsSpan", ReducedFrom: not null } && IsMemoryExtensionsCall(method);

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
        if (SpanTypes.IsCharWritable(method.ContainingType))
            return method.Name == nameof(ToString) ? StringOfCharArray(receiver) : null;

        if (!SpanTypes.IsCharReadOnly(method.ContainingType))
            return null;

        return method.Name switch
        {
            nameof(ToString) => Extract(receiver),
            "Slice" when TakesOnlyInts(method) => StringMemberCall(
                receiver,
                "Substring",
                call.ArgumentList.Arguments
            ),
            "ToArray" => StringMemberCall(receiver, "ToCharArray", call.ArgumentList.Arguments),
            _ => null,
        };
    }

    /// <summary>
    /// A <c>System.MemoryExtensions</c> call on a string (a <c>string</c> or a
    /// <c>ReadOnlySpan&lt;char&gt;</c>) that no mapping of the target lowers, as the
    /// string member it mirrors: <c>SequenceEqual(other)</c> as
    /// <c>string.Equals(a, b)</c>, and any other method as the instance string method of the same name
    /// whose parameters are the call's with each <c>ReadOnlySpan&lt;char&gt;</c> a
    /// <c>string</c> (<c>Equals(other, comparison)</c>, <c>StartsWith(value,
    /// comparison)</c>, <c>Trim(c)</c>, …), when the target lowers that method.
    /// <c>null</c> for a call in the static form, on another receiver, with an
    /// argument that is not a string, or that mirrors no string member.
    /// </summary>
    private IrExpression? MirroredStringCallOf(
        InvocationExpressionSyntax call,
        IMethodSymbol method
    )
    {
        if (
            method.ReducedFrom is null
            || call.Expression is not MemberAccessExpressionSyntax access
            || !HasStringReceiver(call)
            || SearchesCharsInString(call)
        )
            return null;

        var arguments = call.ArgumentList.Arguments;

        return method.Name switch
        {
            "SequenceEqual" when arguments.Count == 1 => StringEqualsCall(
                access.Expression,
                arguments[0].Expression
            ),
            _ when MirroredStringMethodOf(method) is { } mirrored
                    && arguments.Count == mirrored.Parameters.Length
                    && LowersByTargetMapping(mirrored, arguments.Count) => StringMemberCall(
                access.Expression,
                mirrored,
                arguments
            ),
            _ => null,
        };
    }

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

    /// <summary>
    /// Whether <paramref name="method"/> takes a start and a length as ints, not an
    /// <c>Index</c> or a <c>Range</c>.
    /// </summary>
    private static bool TakesOnlyInts(IMethodSymbol method) =>
        method.Parameters.All(parameter => parameter.Type.SpecialType == SpecialType.System_Int32);

    private static bool MirrorsParameter(ITypeSymbol stringParameter, ITypeSymbol spanParameter) =>
        SpanTypes.IsCharReadOnly(spanParameter)
            ? stringParameter.SpecialType == SpecialType.System_String
            : SymbolEqualityComparer.Default.Equals(stringParameter, spanParameter);

    /// <summary>
    /// Whether <paramref name="call"/> passes, where a <c>ReadOnlySpan&lt;char&gt;</c>
    /// is expected, chars that are not a string (a <c>char[]</c>, a
    /// <c>Span&lt;char&gt;</c>): a string method would receive an array.
    /// </summary>
    private bool SearchesCharsInString(InvocationExpressionSyntax call) =>
        call.ArgumentList.Arguments.Any(argument =>
            _semantic.GetTypeInfo(argument.Expression) is var info
            && SpanTypes.IsCharReadOnly(info.ConvertedType)
            && !IsStringValued(info.Type)
            && !IsNullOrDefaultLiteral(argument.Expression)
        );

    /// <summary><c>string.Equals(left, right)</c>, the ordinal comparison of two strings.</summary>
    private IrCallExpression StringEqualsCall(ExpressionSyntax left, ExpressionSyntax right)
    {
        var equals = StringType
            .GetMembers("Equals")
            .OfType<IMethodSymbol>()
            .First(method =>
                method
                    is {
                        IsStatic: true,
                        Parameters: [
                            { Type.SpecialType: SpecialType.System_String },
                            { Type.SpecialType: SpecialType.System_String },
                        ]
                    }
            );

        return new IrCallExpression(
            new IrMemberAccess(new IrTypeReference("String"), equals.Name),
            [new IrArgument(Extract(left)), new IrArgument(Extract(right))],
            Origin: BuildOrigin(equals)
        );
    }

    /// <summary>
    /// The call of the instance <c>string</c> method <paramref name="name"/> that
    /// takes as many arguments as <paramref name="arguments"/>, on
    /// <paramref name="receiver"/>.
    /// </summary>
    private IrCallExpression StringMemberCall(
        ExpressionSyntax receiver,
        string name,
        IReadOnlyList<ArgumentSyntax> arguments
    ) => StringMemberCall(receiver, StringMethod(name, arguments.Count), arguments);

    private IrCallExpression StringMemberCall(
        ExpressionSyntax receiver,
        IMethodSymbol method,
        IReadOnlyList<ArgumentSyntax> arguments
    ) =>
        new(
            new IrMemberAccess(Extract(receiver), method.Name),
            [.. arguments.Select(argument => ExtractArgument(argument) with { Name = null })],
            Origin: BuildOrigin(method)
        );

    /// <summary>
    /// <c>new string(chars)</c> over the array a <c>Span&lt;char&gt;</c> views: the
    /// string of its chars, a copy as in .NET.
    /// </summary>
    private IrNewExpression StringOfCharArray(ExpressionSyntax chars)
    {
        var constructor = StringType.InstanceConstructors.First(candidate =>
            candidate.Parameters
                is [{ Type: IArrayTypeSymbol { ElementType.SpecialType: SpecialType.System_Char } }]
        );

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

    private INamedTypeSymbol StringType =>
        _semantic.Compilation.GetSpecialType(SpecialType.System_String);

    private static IrUnsupportedExpression ReportUnloweredSpanMember(
        InvocationExpressionSyntax call,
        IMethodSymbol method
    )
    {
        var reason = method.Name is "Slice" or "AsSpan"
            ? " A slice of an array would be a copy that neither sees nor makes the writes "
                + "to the array a span shares."
            : string.Empty;

        ReportUnsupportedFeature(
            MethodNameLocationOf(call),
            $"'{method.ContainingType.ToDisplayString()}.{method.Name}' has no counterpart "
                + $"on the value the span views; the call throws at run time.{reason}"
        );

        return new IrUnsupportedExpression(UnloweredSpanMemberKind);
    }
}
