using Metano.Compiler;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.TypeScript.Transformation.Json;

/// <summary>
/// Tells whether a <c>[JsonConverter]</c> is System.Text.Json's own
/// <c>JsonStringEnumConverter</c> (or <c>JsonStringEnumConverter&lt;TEnum&gt;</c>)
/// over a <c>[StringEnum]</c>: the attribute cannot pass a naming policy or
/// <c>allowIntegerValues</c>, so the converter is always the default one,
/// which writes the member names (or <c>[JsonStringEnumMemberName]</c> text)
/// the string-enum descriptor writes when both sides agree. The
/// descriptor reads only the exact names, while the converter also reads a
/// name in another case, an integer and a comma-separated list: a payload
/// the descriptor writes always reads on both sides, so nothing is reported.
/// The match checks that every member is written as the same text on both
/// sides: <c>[JsonStringEnumMemberName]</c> sets what the converter writes
/// and <c>[Name]</c> sets what the descriptor writes, so a one-sided rename
/// keeps the converter reported while matching overrides suppress it. A
/// numeric enum, whose descriptor writes numbers, and any other converter
/// type, including a subclass, are not matched.
/// </summary>
internal static class BuiltinStringEnumConverter
{
    private const string ConverterName = "JsonStringEnumConverter";

    private const string ConverterNamespace = "System.Text.Json.Serialization";

    /// <summary>True when <paramref name="attribute"/> is the built-in converter over <paramref name="target"/>, a <c>[StringEnum]</c>.</summary>
    public static bool Matches(AttributeData attribute, ITypeSymbol target)
    {
        if (UnwrapNullable(target) is not { TypeKind: TypeKind.Enum } enumType)
            return false;

        if (!WritesStringEnumNames(enumType))
            return false;

        return attribute.ConstructorArguments is [{ Value: INamedTypeSymbol converter }]
            && IsBuiltinConverterOver(converter, enumType);
    }

    public static bool MatchesContextConverter(TypedConstant converter, bool mirrorsStringEnums)
    {
        if (
            converter.Value is not INamedTypeSymbol type
            || type.ContainingNamespace.ToDisplayString() != ConverterNamespace
            || type.Name != ConverterName
        )
            return false;

        return type.TypeArguments.Length switch
        {
            0 => mirrorsStringEnums,
            1 => type.TypeArguments[0].TypeKind == TypeKind.Enum
                && WritesStringEnumNames(type.TypeArguments[0]),
            _ => false,
        };
    }

    public static bool WritesStringEnumNames(ITypeSymbol enumType) =>
        SymbolHelper.HasStringEnum(enumType) && WritesMemberNamesOnBothSides(enumType);

    private static bool WritesMemberNamesOnBothSides(ITypeSymbol enumType) =>
        enumType
            .GetMembers()
            .OfType<IFieldSymbol>()
            .Where(member => member.HasConstantValue)
            .All(WritesItsNameOnBothSides);

    private static bool WritesItsNameOnBothSides(IFieldSymbol member) =>
        StjWireNameOf(member) == SymbolHelper.StringEnumValueOf(member);

    private static string StjWireNameOf(IFieldSymbol member) =>
        JsonSerializationAttributes.Find(member, JsonSerializationAttributes.StringEnumMemberName)
            is { ConstructorArguments: [{ Value: string customName }] }
            ? customName
            : member.Name;

    private static ITypeSymbol UnwrapNullable(ITypeSymbol type) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } n
            ? n.TypeArguments[0]
            : type;

    private static bool IsBuiltinConverterOver(INamedTypeSymbol converter, ITypeSymbol enumType)
    {
        if (converter.ContainingNamespace.ToDisplayString() != ConverterNamespace)
            return false;

        if (converter.Name != ConverterName)
            return false;

        return converter.TypeArguments.Length switch
        {
            0 => true,
            1 => SymbolEqualityComparer.Default.Equals(converter.TypeArguments[0], enumType),
            _ => false,
        };
    }
}
