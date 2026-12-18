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
    /// Every static <c>string.Concat</c> overload. A <c>ReadOnlySpan&lt;char&gt;</c>
    /// operand is the string it views (spec 011 FR-059); one over chars that are not
    /// a string (a <c>Span&lt;char&gt;</c>, a <c>char[]</c>) reports where C# converts
    /// it:
    /// <list type="bullet">
    /// <item>the fixed <c>(string, string[, string[, string]])</c> and
    /// <c>(object[, object[, object]])</c> overloads, and expanded <c>params</c> elements,
    /// gather their operands into an array literal, each printed as its static type prints
    /// (a <c>bool</c> operand writes <c>"True"</c>, not <c>"true"</c>);</item>
    /// <item>an array, a span or an enumerable (<c>Concat(IEnumerable&lt;string&gt;)</c>,
    /// <c>Concat&lt;T&gt;(IEnumerable&lt;T&gt;)</c>) is gathered as <c>string.Join</c> gathers
    /// its values, with each element's .NET text where the target maps it.</item>
    /// </list>
    /// A null operand concatenates as the empty string, as JavaScript's <c>join</c> writes a
    /// <c>null</c> element (FR-061). Named operands are evaluated in parameter order, as for
    /// every entry of this table (<see cref="ArgumentValues"/>).
    /// </summary>
    private void SeedStringConcat(Compilation compilation)
    {
        var stringType = compilation.GetSpecialType(SpecialType.System_String);

        foreach (
            var method in stringType
                .GetMembers("Concat")
                .OfType<IMethodSymbol>()
                .Where(m => m.IsStatic)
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

        var values = TakesOperandsAsOneCollection(method)
            ? GatherValuesArray(ctx, arguments[0], leadingArguments: 0)
            : OperandsArray(ctx, arguments);

        var origin = _helpers.BuildOrigin(method) is { } concatOrigin
            ? concatOrigin with
            {
                MemberName = "Join",
            }
            : null;

        return StringJoinCall(new IrLiteral("", IrLiteralKind.String), values, "Join", origin);
    }

    private IrArrayLiteral OperandsArray(
        InvocationRewriteContext ctx,
        IEnumerable<IArgumentOperation> operands
    ) => new(operands.Select(o => ExpandedElement(ctx, (ExpressionSyntax)o.Value.Syntax)).ToList());

    /// <summary>
    /// Whether <paramref name="method"/> takes its operands as one collection (an array,
    /// a span or an enumerable) rather than as separate <c>string</c> / <c>object</c>
    /// parameters.
    /// </summary>
    private static bool TakesOperandsAsOneCollection(IMethodSymbol method) =>
        method.Parameters is [var only]
        && only.Type.SpecialType is not (SpecialType.System_String or SpecialType.System_Object);
}
