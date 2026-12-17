using Metano.Compiler.Diagnostics;
using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.Dart.Transformation;

/// <summary>
/// Diagnostics for a property with a compiler-synthesized backing field (C# 14
/// <c>field</c>, or a semi-auto accessor): the Dart class declares no such field, so a
/// getter body is emitted as a stub that throws and a setter body is dropped.
/// </summary>
internal static class DartFieldBackedPropertyDiagnostics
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
                    $"Dart target: the property '{type.Name}.{property.Name}' has a compiler-"
                        + "synthesized backing field (C# 14 'field' or a semi-auto accessor), "
                        + "which is not supported; a getter body is replaced by a stub that "
                        + "throws, and a setter body is dropped.",
                    type.LocationOfMember(property.Name)
                )
            );
        }
    }
}
