using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Extraction;

/// <summary>
/// Relational patterns over a <c>[StringEnum]</c> value (#876). C# orders enum
/// values by their underlying numbers, while a string enum's emitted values
/// compare as text, so <c>l is &gt; Level.Low</c> cannot compare the emitted
/// strings. A relational pattern always compares against a constant, so the
/// members it matches are known here: the pattern becomes a test for those
/// members (<c>l is Level.Mid or Level.High</c>), in declaration order, and
/// a pattern no member satisfies never matches. An <c>and</c> / <c>or</c> /
/// <c>not</c> combination of such relational patterns and member constants
/// folds into one member test, so a later operand never tests a member that
/// an earlier one already excluded.
/// </summary>
public sealed partial class IrExpressionExtractor
{
    private static readonly IrPattern NeverMatches = new IrLogicalPattern(
        IrLogicalOp.Not,
        new IrDiscardPattern(),
        null
    );

    /// <summary>
    /// The member test that replaces <paramref name="rel"/> when it compares a
    /// <c>[StringEnum]</c> constant; <c>null</c> for any other comparand.
    /// </summary>
    private IrPattern? StringEnumRelationalPattern(RelationalPatternSyntax rel) =>
        StringEnumMemberTest(rel, rel);

    /// <summary>
    /// The member test that replaces <paramref name="bin"/> when it combines
    /// relational patterns over a <c>[StringEnum]</c> with constants of the
    /// same enum; <c>null</c> for any other combination.
    /// </summary>
    private IrPattern? StringEnumCombinedPattern(BinaryPatternSyntax bin) =>
        FirstRelationalPattern(bin) is { } anchor ? StringEnumMemberTest(bin, anchor) : null;

    /// <summary>
    /// The member test for <paramref name="pattern"/>; <paramref name="anchor"/>
    /// is its first relational pattern, which supplies the enum, the type test
    /// a reference input needs and the constant facts.
    /// </summary>
    private IrPattern? StringEnumMemberTest(PatternSyntax pattern, RelationalPatternSyntax anchor)
    {
        if (StringEnumTypeOf(anchor.Expression) is not { } enumType)
            return null;

        if (UnderlyingValuePredicate(pattern, enumType, FoldsNegation(pattern)) is not { } matches)
            return null;

        var typeTest = RelationalTypeTest(anchor);
        var memberInput = typeTest is null ? PatternInputSymbol(pattern) : enumType;
        var enumTypeRef = IrTypeRefMapper.Map(enumType, _originResolver, _target);

        var members = enumType
            .GetMembers()
            .OfType<IFieldSymbol>()
            .Where(field => field.HasConstantValue)
            .Where(field => matches(Convert.ToDecimal(field.ConstantValue)))
            .Select(field =>
                (IrPattern)(
                    MemberConstantPattern(field, anchor.Expression, memberInput) with
                    {
                        WidenInputTo = enumTypeRef,
                    }
                )
            )
            .ToList();

        var membership = AnyOf(members);

        return typeTest is null
            ? membership
            : new IrLogicalPattern(IrLogicalOp.And, typeTest, membership);
    }

    /// <summary>
    /// Whether a <c>not</c> inside <paramref name="pattern"/> may fold into the
    /// member set: only over a non-nullable enum input, where the negation of a
    /// member test is the test of the other members. Over a nullable or
    /// reference input <c>not</c> also matches <c>null</c> or a value of
    /// another type, which no member test covers.
    /// </summary>
    private bool FoldsNegation(PatternSyntax pattern) =>
        PatternInputSymbol(pattern) is { TypeKind: TypeKind.Enum };

    /// <summary>
    /// Which underlying values <paramref name="pattern"/> matches, when it is
    /// built only from relational and constant patterns over
    /// <paramref name="enumType"/> joined by <c>and</c> / <c>or</c> (and
    /// <c>not</c>, when <paramref name="foldsNegation"/>); <c>null</c>
    /// otherwise.
    /// </summary>
    private Func<decimal, bool>? UnderlyingValuePredicate(
        PatternSyntax pattern,
        INamedTypeSymbol enumType,
        bool foldsNegation
    ) =>
        pattern switch
        {
            ParenthesizedPatternSyntax paren => UnderlyingValuePredicate(
                paren.Pattern,
                enumType,
                foldsNegation
            ),
            BinaryPatternSyntax bin => CombinedPredicate(bin, enumType, foldsNegation),
            UnaryPatternSyntax negation when foldsNegation => NegatedPredicate(negation, enumType),
            RelationalPatternSyntax rel => RelationalPredicate(rel, enumType),
            ConstantPatternSyntax constant => ConstantPredicate(constant.Expression, enumType),
            _ => null,
        };

    private Func<decimal, bool>? CombinedPredicate(
        BinaryPatternSyntax bin,
        INamedTypeSymbol enumType,
        bool foldsNegation
    )
    {
        if (
            UnderlyingValuePredicate(bin.Left, enumType, foldsNegation) is not { } left
            || UnderlyingValuePredicate(bin.Right, enumType, foldsNegation) is not { } right
        )
            return null;

        return bin.IsKind(SyntaxKind.AndPattern)
            ? value => left(value) && right(value)
            : value => left(value) || right(value);
    }

    private Func<decimal, bool>? NegatedPredicate(
        UnaryPatternSyntax negation,
        INamedTypeSymbol enumType
    ) =>
        UnderlyingValuePredicate(negation.Pattern, enumType, foldsNegation: true) is { } inner
            ? value => !inner(value)
            : null;

    private Func<decimal, bool>? RelationalPredicate(
        RelationalPatternSyntax rel,
        INamedTypeSymbol enumType
    )
    {
        if (EnumConstant(rel.Expression, enumType) is not { } limit)
            return null;

        return RelationalOpOf(rel) switch
        {
            IrRelationalOp.LessThan => value => value < limit,
            IrRelationalOp.LessThanOrEqual => value => value <= limit,
            IrRelationalOp.GreaterThan => value => value > limit,
            IrRelationalOp.GreaterThanOrEqual => value => value >= limit,
            _ => throw new InvalidOperationException($"Unexpected relational operator in '{rel}'."),
        };
    }

    private Func<decimal, bool>? ConstantPredicate(
        ExpressionSyntax constant,
        INamedTypeSymbol enumType
    ) => EnumConstant(constant, enumType) is { } member ? value => value == member : null;

    /// <summary>
    /// The underlying value of <paramref name="constant"/> when it is a
    /// constant of <paramref name="enumType"/>; <c>null</c> otherwise.
    /// </summary>
    private decimal? EnumConstant(ExpressionSyntax constant, INamedTypeSymbol enumType)
    {
        var value = _semantic.GetConstantValue(constant);

        return value is { HasValue: true, Value: { } underlying } && IsOfType(constant, enumType)
            ? Convert.ToDecimal(underlying)
            : null;
    }

    private bool IsOfType(ExpressionSyntax expression, INamedTypeSymbol type) =>
        SymbolEqualityComparer.Default.Equals(_semantic.GetTypeInfo(expression).Type, type);

    private INamedTypeSymbol? StringEnumTypeOf(ExpressionSyntax constant) =>
        _semantic.GetTypeInfo(constant).Type is INamedTypeSymbol { TypeKind: TypeKind.Enum } type
        && type.HasStringEnum()
            ? type
            : null;

    private IrConstantPattern MemberConstantPattern(
        IFieldSymbol member,
        ExpressionSyntax comparand,
        ITypeSymbol? input
    ) =>
        WithConstantFacts(
            new IrConstantPattern(
                new IrMemberAccess(
                    TypeReferenceTo(member.ContainingType),
                    member.Name,
                    BuildOrigin(member)
                )
            ),
            comparand,
            input
        );

    private static RelationalPatternSyntax? FirstRelationalPattern(PatternSyntax pattern) =>
        pattern
            .DescendantNodesAndSelf(node => node is PatternSyntax)
            .OfType<RelationalPatternSyntax>()
            .FirstOrDefault();

    private static IrPattern AnyOf(IReadOnlyList<IrPattern> members) =>
        members.Count == 0
            ? NeverMatches
            : members.Aggregate((left, right) => new IrLogicalPattern(IrLogicalOp.Or, left, right));
}
