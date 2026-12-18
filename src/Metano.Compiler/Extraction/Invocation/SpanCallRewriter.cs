using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Extraction.Invocation;

/// <summary>
/// Lowers the calls that make or use a <c>Span&lt;T&gt;</c> /
/// <c>ReadOnlySpan&lt;T&gt;</c> (spec 011 FR-059, #730): <c>value.AsSpan(…)</c> as the
/// value it views, a <c>ReadOnlySpan&lt;char&gt;</c> member as the string member it
/// mirrors, and a span member the target does not lower to the reported throwing
/// placeholder.
/// <para>
/// Thin adapter over the extractor-owned
/// <see cref="IrExpressionExtractor.RewriteSpanCall"/>.
/// </para>
/// <para>
/// Slot order: after every rewriter that lowers a call, so a call one of them
/// lowers is never reported.
/// </para>
/// </summary>
public sealed class SpanCallRewriter(
    Func<InvocationExpressionSyntax, IMethodSymbol?, IrExpression?> rewriteSpanCall
) : IInvocationRewriter
{
    private readonly Func<
        InvocationExpressionSyntax,
        IMethodSymbol?,
        IrExpression?
    > _rewriteSpanCall = rewriteSpanCall;

    public IrExpression? Rewrite(InvocationRewriteContext context) =>
        _rewriteSpanCall(context.Invocation, context.Symbol);
}
