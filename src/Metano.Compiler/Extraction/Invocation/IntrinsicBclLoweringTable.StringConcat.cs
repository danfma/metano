using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Metano.Compiler.Extraction.Invocation;

/// <summary>
/// Lowers <c>string.Concat</c> to the <c>string.Join("", values)</c> call the targets
/// already map (#879): JavaScript has no static <c>String.concat</c>, so emitting the
/// call by name threw <c>TypeError</c> at run time.
/// </summary>
public sealed partial class IntrinsicBclLoweringTable
{
    /// <summary>
    /// Every <c>string.Concat</c> overload but the ones over <c>ReadOnlySpan&lt;char&gt;</c>
    /// operands, which stay unmapped (<c>MS0001</c>):
    /// <list type="bullet">
    /// <item>the fixed <c>(string, string[, string[, string]])</c> and
    /// <c>(object, object[, object])</c> overloads gather their arguments into an array
    /// literal; an <c>object</c> argument already prints its .NET text, since
    /// <c>Concat</c> formats its arguments (<see cref="BoxingSlots"/>);</item>
    /// <item><c>params</c> elements become an array literal the same way;</item>
    /// <item>an array, a span or an enumerable (<c>Concat(IEnumerable&lt;string&gt;)</c>,
    /// <c>Concat&lt;T&gt;(IEnumerable&lt;T&gt;)</c>) is gathered as <c>string.Join</c> gathers
    /// its values, with each element's .NET text where the target maps it.</item>
    /// </list>
    /// A null operand concatenates as the empty string in .NET, as JavaScript's
    /// <c>join</c> writes a <c>null</c> / <c>undefined</c> element (FR-061).
    /// </summary>
    private void SeedStringConcat(Compilation compilation)
    {
        var stringType = compilation.GetSpecialType(SpecialType.System_String);

        foreach (
            var method in stringType
                .GetMembers("Concat")
                .OfType<IMethodSymbol>()
                .Where(m => m.IsStatic && !m.Parameters.Any(IsCharSpan))
        )
        {
            _entries[method.OriginalDefinition] = BuildStringConcatCall;
        }
    }

    private IrExpression? BuildStringConcatCall(InvocationRewriteContext ctx)
    {
        if (ctx.Symbol is not { } method)
            return null;

        var arguments = ArgumentsInParameterOrder(BoundInvocation(ctx));
        var values = IsSingleCollection(method)
            ? ConcatValuesArray(ctx, arguments[0])
            : new IrArrayLiteral(
                arguments.Select(a => ctx.Recurse((ExpressionSyntax)a.Value.Syntax)).ToList()
            );

        return new IrCallExpression(
            new IrMemberAccess(new IrTypeReference("String"), "Join"),
            [new IrArgument(new IrLiteral("", IrLiteralKind.String)), new IrArgument(values)],
            Origin: _helpers.BuildOrigin(ctx.Symbol) is { } origin
                ? origin with
                {
                    MemberName = "Join",
                }
                : null
        );
    }

    private IrExpression ConcatValuesArray(InvocationRewriteContext ctx, IArgumentOperation values)
    {
        // Expanded `params` elements (an array or a span): every source argument, each
        // already in its formatting slot.
        if (values.ArgumentKind != ArgumentKind.Explicit)
        {
            return new IrArrayLiteral(
                ctx.Invocation.ArgumentList.Arguments.Select(a => ctx.Recurse(a.Expression))
                    .ToList()
            );
        }

        var value = ctx.Recurse((ExpressionSyntax)values.Value.Syntax);
        var valueType = UnconvertedType(values.Value);

        return WithDefaultText(
            ctx,
            valueType is not null && LowersToArray(valueType)
                ? value
                : new IrArrayLiteral([new IrSpreadExpression(value)])
        );
    }

    /// <summary>
    /// Whether <paramref name="method"/> takes its operands as one collection (an array,
    /// a span or an enumerable) rather than as separate <c>string</c> / <c>object</c>
    /// parameters.
    /// </summary>
    private static bool IsSingleCollection(IMethodSymbol method) =>
        method.Parameters is [var only]
        && only.Type.SpecialType is not (SpecialType.System_String or SpecialType.System_Object);

    private static bool IsCharSpan(IParameterSymbol parameter) =>
        parameter.Type
            is INamedTypeSymbol
            {
                Name: "ReadOnlySpan" or "Span",
                ContainingNamespace.Name: "System",
                TypeArguments: [{ SpecialType: SpecialType.System_Char }],
            };
}
