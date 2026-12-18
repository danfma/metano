using Metano.Compiler.Diagnostics;
using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.Extraction.Invocation;

/// <summary>
/// <c>source.AsReadOnly()</c> over <c>CollectionExtensions</c> → the static
/// call <c>CollectionExtensions.AsReadOnly(source)</c>. A mapping filters an
/// overload by its parameter types, which leave the receiver out of an
/// extension call, so the <c>IList</c> and <c>IDictionary</c> overloads are
/// only told apart in the static form. An overload over another collection
/// (<c>ISet</c>) has no mapping: it keeps its source form and is reported.
/// </summary>
public sealed partial class IntrinsicBclLoweringTable
{
    private const string CollectionExtensionsClass =
        "System.Collections.Generic.CollectionExtensions";

    private void SeedAsReadOnly(Compilation compilation)
    {
        var asReadOnlyOverloads = compilation
            .GetTypeByMetadataName(CollectionExtensionsClass)
            ?.GetMembers("AsReadOnly")
            .OfType<IMethodSymbol>();

        foreach (var overload in asReadOnlyOverloads ?? [])
            _entries[overload.OriginalDefinition] = ViewsAListOrDictionary(overload)
                ? BuildStaticAsReadOnlyCall
                : ReportUnmappedAsReadOnlyExtension;
    }

    /// <summary>
    /// Reports the extension call of an overload without a mapping and declines:
    /// nothing downstream reports an unmapped extension, and the static form is
    /// reported where it is emitted.
    /// </summary>
    private IrExpression? ReportUnmappedAsReadOnlyExtension(InvocationRewriteContext ctx)
    {
        if (
            IrExtractionContext.KeepsNativeCollectionsFor(_helpers.Target)
            || ctx.Symbol?.ReducedFrom is null
        )
            return null;

        ExtractionDiagnostics.Report(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Warning,
                DiagnosticCodes.UnsupportedFeature,
                $"'{ctx.Invocation}': '{CollectionExtensionsClass}.AsReadOnly' has no declarative "
                    + "mapping to TypeScript for this collection: the call is emitted by name and "
                    + "has no JavaScript counterpart.",
                ctx.Invocation.GetLocation()
            )
        );

        return null;
    }

    private IrExpression? BuildStaticAsReadOnlyCall(InvocationRewriteContext ctx)
    {
        if (IrExtractionContext.KeepsNativeCollectionsFor(_helpers.Target))
            return null;

        var operation = BoundInvocation(ctx);

        // The constructed static method, so the view is described by the call's
        // type arguments and not by the declaration's type parameters.
        var staticForm = operation.TargetMethod.GetConstructedReducedFrom()
            ?? operation.TargetMethod;

        var source = ArgumentValues(ctx, operation)[0];

        return new IrCallExpression(
            new IrMemberAccess(
                new IrTypeReference(staticForm.ContainingType.Name),
                staticForm.Name
            ),
            [new IrArgument(source)],
            [.. operation.TargetMethod.TypeArguments.Select(_helpers.MapTypeRef)],
            _helpers.BuildOrigin(staticForm)
        );
    }

    private static bool ViewsAListOrDictionary(IMethodSymbol overload) =>
        overload.Parameters[0].Type is INamedTypeSymbol source
        && CollectionKindResolver.KindOf(source)
            is IrCollectionKind.IList
                or IrCollectionKind.IDictionary;
}
