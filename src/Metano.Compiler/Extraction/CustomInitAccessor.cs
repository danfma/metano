using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Extraction;

/// <summary>
/// An <c>init</c> accessor that has a body (<c>init =&gt; _x = value;</c> /
/// <c>init { … }</c>) is transpiled like a custom <c>set</c> body, as the target's
/// setter. Over a <see cref="FieldBackedProperty">field-backed</see> property the
/// body writes the backing field the class declares.
/// </summary>
internal static class CustomInitAccessor
{
    /// <summary>
    /// The property's <c>init</c> accessor has a body that is transpiled as a setter.
    /// </summary>
    public static bool HasTranspiledBody(IPropertySymbol property) =>
        property.SetMethod is { IsInitOnly: true } init && AccessorBodies.HasBody(init);

    /// <summary>
    /// A transpiled <c>init</c> accessor of <paramref name="field"/>'s type assigns
    /// it. C# lets an <c>init</c> accessor write a <c>readonly</c> field; a target
    /// setter it lowers to may not, so the fact is recorded on the field
    /// (<see cref="IR.IrFieldDeclaration.IsAssignedByInitAccessor"/>).
    /// </summary>
    public static bool WritesField(IFieldSymbol field, Compilation compilation) =>
        field
            .ContainingType.GetMembers()
            .OfType<IPropertySymbol>()
            .Where(HasTranspiledBody)
            .SelectMany(property => property.SetMethod!.DeclaringSyntaxReferences)
            .Select(reference => reference.GetSyntax())
            .Any(accessor =>
                MemberWrites.Within(
                    accessor,
                    field,
                    compilation.GetSemanticModel(accessor.SyntaxTree)
                )
            );
}
