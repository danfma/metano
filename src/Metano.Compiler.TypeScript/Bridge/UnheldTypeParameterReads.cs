using Metano.Compiler.Diagnostics;
using Metano.Compiler.Extraction;
using Metano.Compiler.IR;
using Metano.Compiler.TypeScript.AST;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// The MS0054 of code that reads a type parameter whose descriptor it does not hold
/// (<see cref="IrTypeParameterRef.Unheld"/>): a nested type holds none of its container's
/// type arguments, an extension block's member none of the block's, and a
/// <c>[PlainObject]</c>'s member none at all.
/// </summary>
internal static class UnheldTypeParameterReads
{
    /// <summary>
    /// Reports the read of <paramref name="typeParameter"/> and returns what stands in for
    /// it in a file the error keeps from being written.
    /// </summary>
    public static TsExpression Report(string typeParameter, IrUnheldTypeParameter read)
    {
        ExtractionDiagnostics.Report(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Error,
                DiagnosticCodes.UnreifiableTypeParameter,
                $"{read.Reader} cannot read '{typeParameter}', {Reason(read)}, "
                    + "or pass the descriptor explicitly.",
                read.Location is { } span ? IrSourceSpanLocations.ToLocation(span) : null
            )
            {
                OncePerLocation = true,
            }
        );

        return new TsRuntimeHelperReference("UnknownType");
    }

    private static string Reason(IrUnheldTypeParameter read) =>
        read.Cause switch
        {
            IrUnheldTypeParameterCause.ContainingType =>
                $"a type parameter of its containing type '{read.DeclaringType}': a nested type "
                    + "holds no descriptor of its container's type arguments. Declare a type "
                    + "parameter on the nested type",
            IrUnheldTypeParameterCause.ExtensionBlock =>
                "a type parameter of its extension block: an extension member holds no "
                    + "descriptor of the block's type arguments. Declare a type parameter on the "
                    + "member",
            IrUnheldTypeParameterCause.PlainObject =>
                $"a type parameter of the [PlainObject] '{read.DeclaringType}': a plain object "
                    + "holds no descriptor of its type arguments. Declare a type parameter on the "
                    + "member",
            _ => throw new InvalidOperationException($"Unknown cause '{read.Cause}'."),
        };
}
