using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Extraction;

/// <summary>
/// The asynchronous stream calls the extraction answers itself (#625).
/// </summary>
public sealed partial class IrExpressionExtractor
{
    private const string ConfigureAwaitName = "ConfigureAwait";

    private const string ConfiguredSourceParameterName = "source";

    /// <summary>
    /// The sequence a <c>ConfigureAwait</c> call configures, or <c>null</c> for any
    /// other call. It only says how .NET resumes, which no target has, so the call
    /// is its sequence, written as <c>xs.ConfigureAwait(false)</c> or in the static
    /// form of the extension.
    /// </summary>
    private IrExpression? TryExtractSequenceConfiguration(
        InvocationExpressionSyntax call,
        IMethodSymbol? method
    )
    {
        if (method is not { Name: ConfigureAwaitName } || !ConfiguresSequence(method))
            return null;

        var source = ConfiguredSourceOf(call, method);
        ReportDroppedEvaluation(call, source);

        return Extract(source);
    }

    /// <summary>
    /// The erased call takes its <c>continueOnCapturedContext</c> argument with it,
    /// so an argument that has to be evaluated reports MS0001.
    /// </summary>
    private void ReportDroppedEvaluation(InvocationExpressionSyntax call, ExpressionSyntax source)
    {
        var isEvaluationDropped = call.ArgumentList.Arguments.Any(argument =>
            argument.Expression != source
            && !_semantic.GetConstantValue(argument.Expression).HasValue
        );

        if (isEvaluationDropped)
            ReportUnsupportedFeature(
                call,
                "'ConfigureAwait' with a computed argument is not supported: the call is "
                    + "erased, so the argument would not run."
            );
    }

    private static bool ConfiguresSequence(IMethodSymbol method) =>
        method.ContainingType.OriginalDefinition.ToDisplayString()
            is AsyncStreamTypes.ExtensionsTypeName
                or AsyncStreamTypes.ConfiguredSequenceTypeName
        && ReturnsConfiguredSequence(method);

    private static bool ReturnsConfiguredSequence(IMethodSymbol method) =>
        method.ReturnType.OriginalDefinition.ToDisplayString()
        == AsyncStreamTypes.ConfiguredSequenceTypeName;

    private static ExpressionSyntax ConfiguredSourceOf(
        InvocationExpressionSyntax call,
        IMethodSymbol method
    )
    {
        var isExtensionFormOnReceiver = method.ReducedFrom is not null || !method.IsStatic;

        if (isExtensionFormOnReceiver && QualifiedMemberSyntax.From(call.Expression) is { } access)
            return access.Receiver;

        var arguments = call.ArgumentList.Arguments;

        var named = arguments.FirstOrDefault(argument =>
            argument.NameColon?.Name.Identifier.ValueText == ConfiguredSourceParameterName
        );

        return (named ?? arguments[0]).Expression;
    }
}
