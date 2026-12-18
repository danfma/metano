using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Extraction.Invocation;

/// <summary>
/// Lowers a call to an instance method of <c>Span&lt;T&gt;</c> /
/// <c>ReadOnlySpan&lt;T&gt;</c> that the target's mappings of the span types do not
/// (spec 011 FR-059, #730): a <c>ReadOnlySpan&lt;char&gt;</c> member as the string
/// member it mirrors, any other one to the reported throwing placeholder.
/// <para>
/// Thin adapter over the extractor-owned
/// <see cref="IrExpressionExtractor.RewriteSpanMemberCall"/>, which shares the
/// declarative-mapping port with the <c>MemoryExtensions</c> report.
/// </para>
/// <para>
/// Slot order: after every rewriter that lowers a call, so a call one of them
/// lowers is never reported.
/// </para>
/// </summary>
public sealed class SpanMemberCallRewriter(
    Func<InvocationExpressionSyntax, IMethodSymbol?, IrExpression?> rewriteSpanMemberCall
) : IInvocationRewriter
{
    private readonly Func<
        InvocationExpressionSyntax,
        IMethodSymbol?,
        IrExpression?
    > _rewriteSpanMemberCall = rewriteSpanMemberCall;

    public IrExpression? Rewrite(InvocationRewriteContext context) =>
        _rewriteSpanMemberCall(context.Invocation, context.Symbol);
}
