using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Extraction;

/// <summary>
/// Reports the uses of the <see cref="UnmodeledBclCatalog"/> members: a property read, a
/// construction, a call and a method group.
/// </summary>
public sealed partial class IrExpressionExtractor
{
    /// <summary>
    /// Kind of the throwing placeholder a method group over an unmodeled BCL method lowers
    /// to; the targets print it in the emitted error message.
    /// </summary>
    private const string UnmodeledMethodGroupKind = "UnmodeledBclMethodGroup";

    private static void ReportUnmodeledBclMember(SyntaxNode node, ISymbol? symbol)
    {
        if (UnmodeledBclCatalog.MessageFor(symbol) is { } message)
            ReportUnsupportedFeature(node, message);
    }

    private void ReportUnmodeledBclCall(InvocationExpressionSyntax call, IMethodSymbol? method)
    {
        if (UnmodeledMethodMessageOf(call.Expression, method) is { } message)
            ReportUnsupportedFeature(call, message);
    }

    /// <summary>
    /// A method group over an unmodeled method (<c>Func&lt;DateTime&gt; f =
    /// d.ToUniversalTime</c>) reports as a call to it does, and lowers to a function that
    /// throws when invoked: there is no member to bind, and creating the delegate (a static
    /// field initializer) must not fail. Returns <c>null</c> when the method is modeled, or
    /// when the expression is the target of a call (the invocation reports it).
    /// </summary>
    private IrUnsupportedExpression? ReportAndLowerUnmodeledMethodGroup(
        ExpressionSyntax expression,
        IMethodSymbol method
    )
    {
        if (
            IsInvokedExpression(expression)
            || UnmodeledMethodMessageOf(expression, method) is not { } message
        )
            return null;

        ReportUnsupportedFeature(expression, message);

        return new IrUnsupportedExpression(UnmodeledMethodGroupKind)
        {
            ResultType = DelegateTypeOf(expression),
            ThunkArity = method.Parameters.Length,
        };
    }

    private string? UnmodeledMethodMessageOf(ExpressionSyntax callee, IMethodSymbol? method)
    {
        if (UnmodeledBclCatalog.MessageFor(method) is { } message)
            return message;

        if (IsAsyncCursorDisposal(callee, method))
            return UnmodeledBclCatalog.AsyncCursorDisposalMessage;

        return null;
    }

    private bool IsAsyncCursorDisposal(ExpressionSyntax callee, IMethodSymbol? method) =>
        method is { Name: "DisposeAsync" }
        && QualifiedMemberSyntax.From(callee) is { } access
        && _semantic.GetTypeInfo(access.Receiver).Type is INamedTypeSymbol receiver
        && AsyncStreamTypes.IsCursor(receiver);

    private IrTypeRef? DelegateTypeOf(ExpressionSyntax methodGroup) =>
        _semantic.GetTypeInfo(methodGroup).ConvertedType is { } delegateType
            ? MapTypeWithReifiedScope(delegateType, methodGroup)
            : null;
}
