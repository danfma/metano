using Metano.Compiler.Diagnostics;
using Metano.Compiler.Extraction;
using Metano.Compiler.IR;

namespace Metano.Compiler.Dart.Bridge;

/// <summary>
/// A span is the <c>List</c> it views in Dart (spec 011 FR-059), so a call to a
/// <c>Span&lt;T&gt;</c> / <c>ReadOnlySpan&lt;T&gt;</c> member that no Dart mapping
/// covers (<c>Fill</c>, <c>CopyTo</c>, <c>Clear</c>, <c>Slice</c>, …) has no
/// counterpart on the list: it reports <c>MS0001</c> and lowers to the throwing
/// placeholder instead of a call by name.
/// </summary>
internal static class DartSpanMembers
{
    private const string Kind = "UnloweredSpanMember";

    public static bool IsSpanMember(IrMemberOrigin? origin) =>
        origin?.DeclaringTypeFullName is SpanTypes.SpanTypeName or SpanTypes.ReadOnlySpanTypeName;

    public static IrExpression Unlowered(IrMemberOrigin member)
    {
        ExtractionDiagnostics.Report(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Warning,
                DiagnosticCodes.UnsupportedFeature,
                $"'{member.DeclaringTypeFullName}.{member.MemberName}' has no Dart counterpart "
                    + "on the list the span views; the call throws at run time.",
                member.Span is null ? null : IrSourceSpanLocations.ToLocation(member.Span)
            )
        );

        return new IrUnsupportedExpression(Kind);
    }
}
