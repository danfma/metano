using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.Extraction.Invocation;

/// <summary>
/// <c>source.AsReadOnly()</c> over <c>CollectionExtensions</c> → the static
/// call <c>CollectionExtensions.AsReadOnly(source)</c>. A mapping filters an
/// overload by its parameter types, which leave the receiver out of an
/// extension call, so the <c>IList</c> and <c>IDictionary</c> overloads are
/// only told apart in the static form.
/// </summary>
public sealed partial class IntrinsicBclLoweringTable
{
    private const string CollectionExtensionsClass =
        "System.Collections.Generic.CollectionExtensions";

    private void SeedAsReadOnly(Compilation compilation)
    {
        var views = compilation
            .GetTypeByMetadataName(CollectionExtensionsClass)
            ?.GetMembers("AsReadOnly")
            .OfType<IMethodSymbol>();

        foreach (var view in views ?? [])
            _entries[view.OriginalDefinition] = BuildStaticAsReadOnlyCall;
    }

    private IrExpression? BuildStaticAsReadOnlyCall(InvocationRewriteContext ctx)
    {
        if (IrExtractionContext.KeepsNativeCollectionsFor(_helpers.Target))
            return null;

        var operation = BoundInvocation(ctx);

        // The constructed static method, so the view is described by the call's
        // type arguments and not by the declaration's type parameters.
        var method = operation.TargetMethod.GetConstructedReducedFrom() ?? operation.TargetMethod;
        var source = ArgumentValues(ctx, operation)[0];

        return new IrCallExpression(
            new IrMemberAccess(new IrTypeReference(method.ContainingType.Name), method.Name),
            [new IrArgument(source)],
            [.. operation.TargetMethod.TypeArguments.Select(_helpers.MapTypeRef)],
            _helpers.BuildOrigin(method)
        );
    }
}
