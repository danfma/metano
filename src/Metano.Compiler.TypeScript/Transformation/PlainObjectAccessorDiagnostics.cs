using Metano.Compiler.Diagnostics;
using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.TypeScript.Transformation;

/// <summary>
/// Diagnostics for a field-backed property of a <c>[PlainObject]</c> type: the object
/// literal holds an instance value itself, so no accessor body runs, and a static
/// property is not emitted at all.
/// </summary>
internal static class PlainObjectAccessorDiagnostics
{
    /// <summary>Reports MS0001 (warning) at each such property.</summary>
    public static void Report(
        INamedTypeSymbol type,
        IrClassDeclaration ir,
        Action<MetanoDiagnostic> report
    )
    {
        var fieldBackedProperties = (ir.Members ?? [])
            .OfType<IrPropertyDeclaration>()
            .Where(property => property.Semantics?.IsFieldBacked == true);

        foreach (var property in fieldBackedProperties)
        {
            report(
                new MetanoDiagnostic(
                    MetanoDiagnosticSeverity.Warning,
                    DiagnosticCodes.UnsupportedFeature,
                    $"'{type.Name}.{property.Name}' has a compiler-synthesized backing field "
                        + $"(C# 14 'field' or a semi-auto accessor); {LossOf(property)}",
                    type.LocationOfMember(property.Name)
                )
            );
        }
    }

    private static string LossOf(IrPropertyDeclaration property) =>
        property.IsStatic
            ? "a [PlainObject] type emits no static property, so it is left out."
            : "its accessor bodies do not run on a [PlainObject]: the object literal holds "
                + "the assigned value as it is.";
}
