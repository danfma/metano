using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Metano.Compiler.Extraction;

/// <summary>
/// Constant and relational patterns over <c>decimal</c> (#875). The pattern
/// records that it compares <c>decimal</c> values, so a target whose
/// <c>decimal</c> is a runtime object compares by value. A constant pattern
/// over a <c>decimal?</c> input is guarded by <c>not null</c>, and one over a
/// reference input by a <c>decimal</c> type test, as a relational pattern
/// already is: the by-value comparison is a method of the tested value.
/// </summary>
public sealed partial class IrExpressionExtractor
{
    /// <summary>
    /// A constant pattern with its value facts, guarded for a by-value
    /// <c>decimal</c> comparison.
    /// </summary>
    private IrPattern ExtractConstantPattern(ConstantPatternSyntax constant)
    {
        var input = _semantic.GetOperation(constant) is IPatternOperation { InputType: var type }
            ? type
            : null;

        var pattern = WithConstantFacts(
            new IrConstantPattern(Extract(constant.Expression)),
            constant.Expression,
            input
        );

        return GuardDecimalConstant(pattern, constant, input);
    }

    /// <summary>Whether <paramref name="constant"/> is compared as a <c>decimal</c>.</summary>
    private bool ComparesDecimal(ExpressionSyntax constant)
    {
        var info = _semantic.GetTypeInfo(constant);

        return IsDecimal(info.Type) || IsDecimal(info.ConvertedType);
    }

    /// <summary>
    /// <paramref name="pattern"/> behind the guard its input needs before a
    /// by-value <c>decimal</c> comparison; unchanged when it compares no
    /// <c>decimal</c> or the input is a non-nullable <c>decimal</c>.
    /// </summary>
    private IrPattern GuardDecimalConstant(
        IrConstantPattern pattern,
        SyntaxNode constant,
        ITypeSymbol? input
    )
    {
        if (!pattern.ComparesDecimal || input is null)
            return pattern;

        if (input.IsNullableValueType())
            return new IrLogicalPattern(IrLogicalOp.And, NotNullPattern, pattern);

        if (input.IsValueType)
            return pattern;

        return new IrLogicalPattern(
            IrLogicalOp.And,
            ExtractTypePattern(constant, DecimalTypeRef()),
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
    /// when it compares a <c>decimal</c> with a <c>decimal?</c> or reference
    /// subject.
    /// </summary>
    private IrCaseLabel ExtractConstantCaseLabel(CaseSwitchLabelSyntax label)
    {
        var constant = WithConstantFacts(label);
        var subject = SwitchSubjectType(label);

        if (!constant.ComparesDecimal || subject is null || IsDecimal(subject))
            return constant;

        var pattern = new IrConstantPattern(constant.Value) { ComparesDecimal = true };

        return new IrPatternCaseLabel(GuardDecimalConstant(pattern, label.Value, subject));
    }
}
