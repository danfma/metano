using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.Extraction.Invocation;

/// <summary>
/// <c>FrozenDictionary.Create([comparer, ]params ReadOnlySpan&lt;KeyValuePair&gt;)</c>:
/// the expanded pairs as one fresh array, an existing array or span unchanged.
/// </summary>
public sealed partial class IntrinsicBclLoweringTable
{
    private void SeedFrozenFactories(Compilation compilation)
    {
        var createOverloads = ParamsMembers(
                compilation.GetTypeByMetadataName(
                    CollectionKindResolver.FrozenDictionaryFactoryName
                )
            )
            .Where(method => method.Name == "Create");

        foreach (var overload in createOverloads)
            _entries[overload] = BuildFrozenCreateCall;
    }

    private IrExpression? BuildFrozenCreateCall(InvocationRewriteContext ctx)
    {
        if (IrExtractionContext.KeepsNativeCollectionsFor(_helpers.Target))
            return null;

        var create = ctx.Symbol!;
        var (leading, pairs) = SplitLeadingComparer(ctx);

        var value = SoleExistingSequence(pairs) is { } sequence
            ? ArgumentValue(ctx, sequence)
            : FreshArrayOf(ctx, pairs);

        return new IrCallExpression(
            new IrMemberAccess(FactoryReceiverOf(ctx), create.Name),
            [.. leading, new IrArgument(value)],
            [.. create.TypeArguments.Select(_helpers.MapTypeRef)],
            _helpers.BuildOrigin(create)
        );
    }
}
