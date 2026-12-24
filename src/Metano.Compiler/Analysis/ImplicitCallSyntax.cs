using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Metano.Compiler.Analysis;

/// <summary>A method C# calls with no invocation syntax, and where.</summary>
internal readonly record struct ImplicitCall(IMethodSymbol Method, SyntaxNode Site);

/// <summary>The calls C# makes with no invocation syntax that can bind a generic method.</summary>
internal static class ImplicitCallSyntax
{
    /// <summary>The <c>Add</c> calls of a collection initializer.</summary>
    public static IEnumerable<ImplicitCall> AddsOf(
        InitializerExpressionSyntax initializer,
        SemanticModel model
    )
    {
        foreach (var element in initializer.Expressions)
        {
            if (model.GetCollectionInitializerSymbolInfo(element).Symbol is IMethodSymbol add)
                yield return new ImplicitCall(add, element);
        }
    }

    /// <summary>The <c>Append</c> calls of an interpolated string handler.</summary>
    public static IEnumerable<ImplicitCall> AppendsOf(
        InterpolatedStringExpressionSyntax interpolated,
        SemanticModel model
    )
    {
        if (model.GetOperation(interpolated) is not IInterpolatedStringOperation operation)
            yield break;

        foreach (var append in operation.Parts.OfType<IInterpolatedStringAppendOperation>())
        {
            if (append.AppendCall is IInvocationOperation call)
                yield return new ImplicitCall(call.TargetMethod, append.Syntax);
        }
    }
}
