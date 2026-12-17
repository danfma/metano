using Metano.Annotations;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.Extraction;

/// <summary>
/// Which properties the emitted classes declare a backing field for: the one decision
/// the core and the backends apply. A property needs one when it is
/// <see cref="FieldBackedProperty">field-backed</see>, or an auto-property that
/// <see cref="OverrideChains.OwnsPerClassStorage">owns per-class storage</see>.
/// </summary>
internal static class BackingFieldDeclarations
{
    /// <summary>
    /// Whether the emitted class declares a backing field for the property: it is not
    /// <c>[Ignore]</c>d for <paramref name="target"/>, and it is field-backed (static or
    /// not: its accessors need the field whatever its visibility) or an auto-property
    /// that owns storage and is not <c>private protected</c>.
    /// </summary>
    public static bool Declares(IPropertySymbol property, TargetLanguage? target) =>
        !SymbolHelper.HasIgnore(property, target)
        && (FieldBackedProperty.Is(property) || DeclaresAutoPropertyStorage(property));

    /// <summary>
    /// Whether a class the toolchain emits, among the ancestors of
    /// <paramref name="type"/>, declares a backing field for an instance property.
    /// </summary>
    public static bool AncestorDeclares(
        INamedTypeSymbol type,
        Compilation? compilation,
        TargetLanguage? target
    ) =>
        compilation is not null
        && OverrideChains
            .AncestorsOf(type)
            .Any(ancestor =>
                OverrideChains.IsEmittedByToolchain(ancestor, compilation)
                && ancestor
                    .GetMembers()
                    .OfType<IPropertySymbol>()
                    .Any(property => !property.IsStatic && Declares(property, target))
            );

    /// <summary>
    /// An auto-property with per-class storage that a backend declares: a
    /// <c>private protected</c> one has no member in the output.
    /// </summary>
    private static bool DeclaresAutoPropertyStorage(IPropertySymbol property) =>
        OverrideChains.OwnsPerClassStorage(property)
        && property.DeclaredAccessibility is not Accessibility.ProtectedAndInternal;
}
