using Metano.Compiler.IR;
using Metano.Compiler.TypeScript.AST;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// The <c>async</c> and generator (<c>*</c>) markers a function that holds a C#
/// body takes from that body's semantics. Both are set together, so no emission
/// path keeps one and drops the other (#808).
/// </summary>
internal static class TsFunctionMarkers
{
    public static TsMethodMember MarkedBy(
        this TsMethodMember member,
        IrMethodSemantics semantics
    ) =>
        member with
        {
            Async = semantics.IsAsync && !member.Abstract,
            Generator = semantics.IsGenerator,
        };

    public static TsFunction MarkedBy(this TsFunction function, IrMethodSemantics semantics) =>
        function with
        {
            Async = semantics.IsAsync,
            Generator = semantics.IsGenerator,
        };
}
