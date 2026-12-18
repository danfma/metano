using Metano.Compiler.Diagnostics;
using Metano.Compiler.IR;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Extraction;

/// <summary>
/// <c>lock</c> statements (#783). The generated code runs on a single thread, so no lock is
/// taken: <c>lock (gate) body</c> → the check C# runs on <c>gate</c>, then <c>{ body }</c>.
/// The check precedes the block, in the enclosing scope, because a variable the gate
/// expression declares (<c>lock (Find(out var x))</c>) stays in scope after the statement.
/// </summary>
public sealed partial class IrStatementExtractor
{
    private IEnumerable<IrStatement> ExtractLock(LockStatementSyntax locked)
    {
        ReportErasedLock(locked);

        var gateCheck = LockGateCheckOf(locked.Expression);
        var body = new IrBlockStatement(ExtractEmbedded(locked.Statement));
        var statements = gateCheck is null ? new IrStatement[] { body } : [gateCheck, body];

        return statements.Select(statement => IrStatementSpans.WithSpanOf(locked, statement));
    }

    /// <summary>
    /// The check of <paramref name="gate"/>; <c>null</c> for <c>this</c> and
    /// <c>typeof</c>, which are never <c>null</c> and have no effect to keep.
    /// <c>Monitor.Enter</c> throws <c>ArgumentNullException</c> naming its parameter
    /// <c>obj</c>; a <c>System.Threading.Lock</c> gate calls <c>EnterScope</c> on the
    /// <c>null</c> itself.
    /// </summary>
    private IrLockGateCheckStatement? LockGateCheckOf(ExpressionSyntax gate)
    {
        if (gate is ThisExpressionSyntax or TypeOfExpressionSyntax)
            return null;

        var value = _expressions.Extract(gate);

        return ThreadingLockType.Is(_semantic.GetTypeInfo(gate).Type)
            ? new IrLockGateCheckStatement(value, "System.NullReferenceException", null)
            : new IrLockGateCheckStatement(value, "System.ArgumentNullException", "obj");
    }

    private static void ReportErasedLock(LockStatementSyntax locked) =>
        ExtractionDiagnostics.Report(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Info,
                DiagnosticCodes.LockStatementErased,
                "'lock' takes no lock: the generated code runs on a single thread, so only the "
                    + "null check of its gate and its body remain.",
                locked.LockKeyword.GetLocation()
            )
        );
}
