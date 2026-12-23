using Metano.Compiler.Diagnostics;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.Analysis;

/// <summary>
/// The MS0054 of a nested type's member reading a type parameter of a type containing
/// it, whose descriptor the nested type does not hold.
/// </summary>
internal static class ContainerTypeParameterRead
{
    public static MetanoDiagnostic Diagnostic(
        ITypeParameterSymbol parameter,
        ISymbol reader,
        Location location
    )
    {
        var member = ReifiedSymbols.MemberOf(reader);

        return new MetanoDiagnostic(
            MetanoDiagnosticSeverity.Error,
            DiagnosticCodes.UnreifiableTypeParameter,
            $"'{member.ContainingType.Name}.{member.Name}' cannot read '{parameter.Name}', a "
                + $"type parameter of its containing type '{parameter.DeclaringType!.Name}': a "
                + "nested type holds no descriptor of its container's type arguments. Declare a "
                + "type parameter on the nested type, or pass the descriptor explicitly.",
            location
        );
    }
}
