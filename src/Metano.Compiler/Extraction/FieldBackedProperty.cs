using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Extraction;

/// <summary>
/// A property the C# compiler synthesizes a backing field for and that declares an
/// accessor body: the accessors stay accessors, over a field of their own (C# 14's
/// <c>field</c> keyword, or an auto accessor beside a written one). A referenced
/// assembly has no syntax, so there only the mixed auto and written pair is
/// recognizable, from the <c>[CompilerGenerated]</c> attribute of the auto accessor:
/// two written accessors over <c>field</c> read as a computed property.
/// </summary>
internal static class FieldBackedProperty
{
    public static bool Is(IPropertySymbol property) =>
        property.DeclaringSyntaxReferences.IsEmpty
            ? MixesGeneratedAndWrittenAccessors(property)
            : IsWrittenOverSynthesizedField(property);

    private static bool IsWrittenOverSynthesizedField(IPropertySymbol property) =>
        property.DeclaringSyntaxReferences[0].GetSyntax() is PropertyDeclarationSyntax declaration
        && !PrimaryConstructorPropertyAlias.IsAutoProperty(declaration)
        && property.HasSynthesizedBackingField();

    private static bool MixesGeneratedAndWrittenAccessors(IPropertySymbol property) =>
        property is { GetMethod: { } getter, SetMethod: { } setter }
        && getter.IsCompilerGenerated() != setter.IsCompilerGenerated();
}
