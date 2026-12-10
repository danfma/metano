using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Extraction;

/// <summary>
/// Constant and relational patterns over <c>decimal</c> (#875). On a target
/// whose <c>decimal</c> is a runtime value with comparison methods
/// (<see cref="NumericLoweringRules.ComputesDecimalByMethods"/>), the pattern
/// records that it compares <c>decimal</c> values, and its input is guarded so
/// the method only ever runs on a <c>decimal</c>: <c>not null</c> for a
/// <c>decimal?</c> input, a <c>decimal</c> type test for any other input that is
/// not a <c>decimal</c> (<c>object</c>, an interface, a type parameter).
/// </summary>
public sealed partial class IrExpressionExtractor
{
    /// <summary>A constant pattern with its value facts and its <c>decimal</c> guard.</summary>
    private IrPattern ExtractConstantPattern(ConstantPatternSyntax constant)
    {
        return GuardedConstantPattern(
            Extract(constant.Expression),
            constant.Expression,
            constant,
            PatternInputSymbol(constant)
        );
    }

    /// <summary>
    /// The constant pattern for <paramref name="value"/>, with its value facts
    /// read from <paramref name="constant"/> and, when it compares <c>decimal</c>
    /// values, the guard <paramref name="input"/> needs.
    /// </summary>
    private IrPattern GuardedConstantPattern(
        IrExpression value,
        ExpressionSyntax constant,
        SyntaxNode pattern,
        ITypeSymbol? input
    )
    {
        var constantPattern = WithConstantFacts(new IrConstantPattern(value), constant, input);

        return constantPattern.ComparesDecimal
            ? GuardDecimalComparison(constantPattern, pattern, input)
            : constantPattern;
    }

    /// <summary>
    /// Whether <paramref name="constant"/> is compared as a <c>decimal</c> by a
    /// target that compares <c>decimal</c> values by method. Both types count:
    /// the converted type catches <c>v is 0</c> on a <c>decimal</c> input, the
    /// natural type catches <c>o is 0m</c> on an <c>object</c> input (whose
    /// constant converts to nothing <c>decimal</c>).
    /// </summary>
    private bool IsDecimalComparand(ExpressionSyntax constant)
    {
        if (!_context.NumericLowering.ComputesDecimalByMethods)
            return false;

        var info = _semantic.GetTypeInfo(constant);

        return IsDecimal(info.Type) || IsDecimal(info.ConvertedType);
    }

    /// <summary>
    /// <paramref name="pattern"/>, a <c>decimal</c> comparison, behind the guard
    /// its input needs: none for a <c>decimal</c> input or an unknown one,
    /// <c>not null</c> for a <c>decimal?</c> input, and a <c>decimal</c> type test
    /// for any other input.
    /// </summary>
    private IrPattern GuardDecimalComparison(
        IrPattern pattern,
        SyntaxNode syntax,
        ITypeSymbol? input
    )
    {
        if (input is null || IsDecimal(input))
            return pattern;

        if (input.IsNullableValueType() && IsDecimal(input.UnderlyingValueType()))
            return new IrLogicalPattern(IrLogicalOp.And, NotNullPattern, pattern);

        return new IrLogicalPattern(
            IrLogicalOp.And,
            ExtractTypePattern(syntax, DecimalTypeRef()),
            pattern
        );
    }

    private IrTypeRef DecimalTypeRef() =>
        IrTypeRefMapper.Map(
            _semantic.Compilation.GetSpecialType(SpecialType.System_Decimal),
            _originResolver,
            _target
        );

    /// <summary>
    /// A constant <c>case</c> label, which becomes a guarded pattern label
    /// when it compares <c>decimal</c> values with a subject that is not a
    /// <c>decimal</c>.
    /// </summary>
    private IrCaseLabel ExtractConstantCaseLabel(CaseSwitchLabelSyntax label)
    {
        var constant = WithConstantFacts(label);
        var subject = SwitchSubjectType(label);

        if (!NeedsDecimalCaseGuard(constant, subject))
            return constant;

        var pattern = new IrConstantPattern(constant.Value) { ComparesDecimal = true };

        return new IrPatternCaseLabel(GuardDecimalComparison(pattern, label.Value, subject));
    }

    private static bool NeedsDecimalCaseGuard(IrConstantCaseLabel label, ITypeSymbol? subject) =>
        label.ComparesDecimal && subject is not null && !IsDecimal(subject);
}
