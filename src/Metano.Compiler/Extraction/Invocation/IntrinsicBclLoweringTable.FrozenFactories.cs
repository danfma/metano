using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.Extraction.Invocation;

/// <summary>
/// <c>FrozenDictionary.Create([comparer, ]params ReadOnlySpan&lt;KeyValuePair&gt;)</c>:
/// the expanded pairs as one fresh array, an existing array or span unchanged.
/// </summary>
public sealed partial class IntrinsicBclLoweringTable
{
    private const string FrozenDictionaryFactory = "System.Collections.Frozen.FrozenDictionary";

    private void SeedFrozenFactories(Compilation compilation)
    {
        var creates = ParamsMembers(compilation.GetTypeByMetadataName(FrozenDictionaryFactory))
            .Where(method => method.Name == "Create");

        foreach (var create in creates)
            _entries[create] = BuildFrozenCreateCall;
    }

    private IrExpression? BuildFrozenCreateCall(InvocationRewriteContext ctx)
    {
        if (IrExtractionContext.KeepsNativeCollectionsFor(_helpers.Target))
            return null;

        var create = ctx.Symbol!;
        var (leading, pairs) = SplitLeadingComparer(ctx);

        var value =
            pairs is [var sequence] && IsExistingSequence(sequence)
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
