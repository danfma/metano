using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.Extraction.Invocation;

/// <summary>
/// <c>Convert.ToDecimal</c> of a <c>long</c> or <c>ulong</c> (spec 012 FR-039)
/// is the conversion of the cast <c>(decimal)x</c>: a declarative template
/// cannot import the runtime <c>decimal</c> type the target constructs. The
/// entry is absent, and the call kept as written, when the target does not
/// compute a <c>decimal</c> as a runtime value; it is skipped for an overload
/// the target maps declaratively.
/// </summary>
public sealed partial class IntrinsicBclLoweringTable
{
    private void SeedConvertToDecimal(Compilation compilation)
    {
        if (!NumericLoweringRules.For(_helpers.Target).ComputesDecimalByMethods)
            return;

        var overloads = compilation
            .GetTypeByMetadataName("System.Convert")
            ?.GetMembers(nameof(Convert.ToDecimal))
            .OfType<IMethodSymbol>();

        foreach (var method in overloads ?? [])
        {
            if (SixtyFourBitSourceOf(method) is not { } from || IsMappedByTarget(method))
                continue;

            _entries[method] = context => ToDecimalConversion(context, from);
        }
    }

    private bool IsMappedByTarget(IMethodSymbol method) =>
        _lowersByDeclarativeMapping?.Invoke(method, method.Parameters.Length) is true;

    private static IrNumericEndpoint? SixtyFourBitSourceOf(IMethodSymbol method) =>
        method.Parameters is [{ Type: var source }]
        && NumericEndpoints.Of(source) is { } from
        && from.IsSixtyFourBitValue()
            ? from
            : null;

    private static IrExpression ToDecimalConversion(
        InvocationRewriteContext context,
        IrNumericEndpoint from
    ) =>
        new IrNumericConversion(
            context.Recurse(context.Invocation.ArgumentList.Arguments[0].Expression),
            from,
            new IrNumericEndpoint(IrNumericKind.Decimal),
            IsChecked: false,
            IsLifted: false
        );
}
