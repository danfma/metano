using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Extraction;

public sealed partial class IrExpressionExtractor
{
    /// <summary>
    /// Reject an unmapped read-only/frozen runtime dictionary call before extracting
    /// its arguments. A call that cannot run must not also diagnose a span argument,
    /// an out default or an out-return shape that it will never evaluate.
    /// </summary>
    private IrExpression? UnsupportedRuntimeDictionaryCall(InvocationExpressionSyntax invocation)
    {
        if (_context.KeepsNativeCollections || _context.LowersByDeclarativeMapping is not { } maps)
            return null;

        if (
            _semantic.GetSymbolInfo(invocation).Symbol
                is not IMethodSymbol { IsStatic: false } method
            || !IsReadOnlyOrFrozenDictionary(method.ContainingType)
        )
            return null;

        return maps(method, invocation.ArgumentList.Arguments.Count)
            ? null
            : ReportUnsupported(
                invocation,
                "RuntimeDictionaryMember",
                $"'{method.ContainingType.GetStableFullName()}.{method.Name}' is not supported by the metano-runtime collection: the call has no JavaScript counterpart."
            );
    }
}
