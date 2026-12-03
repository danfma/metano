namespace Metano.Annotations.TypeScript;

/// <summary>
/// Configures the prototype discriminant of a C# <c>closed</c> family in TypeScript.
/// Apply to the family root; STJ metadata (<c>[JsonPolymorphic]</c> or
/// <c>[JsonDerivedType]</c>) takes precedence. This does not
/// create a JSON wire registration or change the Dart abstract-class shape.
/// </summary>
/// <example><c>[ClosedFamily("type")] public closed record Command;</c></example>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ClosedFamilyAttribute(string discriminantPropertyName) : Attribute
{
    public string DiscriminantPropertyName { get; } = discriminantPropertyName;
}
