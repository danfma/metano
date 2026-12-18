using System.Globalization;
using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Metano.Compiler.Extraction;

/// <summary>
/// Records on an integer's <c>ToString(format)</c>, <c>Parse</c> and
/// <c>TryParse</c> calls the constant format or <c>NumberStyles</c> they pass
/// (<see cref="IrCallExpression.ConstantTextOption"/>). Roslyn binds the
/// argument to its parameter and folds it, so a named or reordered argument
/// and a <c>const</c> reference count like a literal, and the target reports at
/// the argument without reading positions (spec 012 FR-037, FR-038, FR-061).
/// </summary>
public sealed partial class IrExpressionExtractor
{
    private IrExpression WithConstantTextOption(
        IrExpression expression,
        IMethodSymbol? method,
        InvocationExpressionSyntax invocation
    )
    {
        if (
            expression is not IrCallExpression call
            || method is null
            || _semantic.GetOperation(invocation) is not IInvocationOperation operation
        )
            return expression;

        var option = operation
            .Arguments.Select(argument => ConstantTextOptionOf(method, argument))
            .OfType<IrConstantTextOption>()
            .FirstOrDefault();

        return option is null ? call : call with { ConstantTextOption = option };
    }

    private static IrConstantTextOption? ConstantTextOptionOf(
        IMethodSymbol method,
        IArgumentOperation argument
    )
    {
        if (
            argument is not { ArgumentKind: ArgumentKind.Explicit, Parameter: { } parameter }
            || argument.Value.ConstantValue is not { HasValue: true, Value: { } constant }
        )
            return null;

        var span = SpanOf(argument.Value.Syntax);

        return constant switch
        {
            string format when IsIntegerFormat(method, parameter) => new IrConstantFormatString(
                format,
                span
            ),
            int styles when IsIntegerParserStyles(method, parameter) => new IrConstantNumberStyles(
                (NumberStyles)styles,
                span
            ),
            _ => null,
        };
    }

    private static bool IsIntegerFormat(IMethodSymbol method, IParameterSymbol parameter) =>
        method.Name == nameof(ToString)
        && IsFormatParameter(parameter)
        && IsIntegerType(method.ContainingType);

    private static bool IsIntegerParserStyles(IMethodSymbol method, IParameterSymbol parameter) =>
        IsParserName(method.Name)
        && IsNumberStylesParameter(parameter)
        && HasMappedIntegerParser(method.ContainingType.SpecialType);

    private static bool IsFormatParameter(IParameterSymbol parameter) =>
        parameter.Name == FormatParameterName;

    private static bool IsNumberStylesParameter(IParameterSymbol parameter) =>
        parameter.Type.ToDisplayString() == NumberStylesTypeName;

    /// <summary>An integer, <c>nint</c> / <c>nuint</c> included: they format as the 64-bit ones.</summary>
    private static bool IsIntegerType(ITypeSymbol type) =>
        NumericEndpoints.Of(type) is { IsEnum: false } endpoint && endpoint.Kind.IsInteger();
}
