using Metano.Compiler.Diagnostics;
using Metano.Compiler.Extraction;
using Metano.Compiler.IR;
using Metano.Compiler.TypeScript.AST;

namespace Metano.Compiler.TypeScript.Bridge;

internal static class IrToTsLocalFunctionBridge
{
    public static TsStatement Map(IrLocalFunctionStatement local, IrToTsBridgeContext context)
    {
        var function = OutParameterLowering.Lower(local.Function);

        if (
            local.UsesContainingInstance
            && (local.IsReferencedBeforeDeclaration || function.Semantics?.IsGenerator == true)
        )
        {
            DroppedCodeDiagnostics.Report(
                $"Local function '{function.Name}' captures the enclosing instance and "
                    + (
                        local.IsReferencedBeforeDeclaration
                            ? "is referenced before its declaration."
                            : "is an iterator; lexical-this generator lowering is not supported."
                    ),
                local.Span is { } span ? IrSourceSpanLocations.ToLocation(span) : null
            );

            return new TsThrowStatement(
                new TsNewExpression(
                    new TsIdentifier("Error"),
                    [new TsStringLiteral("Unsupported local function: " + function.Name)]
                )
            );
        }

        var scope = TsTypeParameterScope.FromBindings(
            (function.ReifiedTypeParameters ?? []).Select(
                (parameter, index) =>
                    new TsTypeParameterBinding(
                        parameter.Name,
                        TsTypeParameterScopeKind.Method,
                        index
                    )
            ),
            context.TypeParameters
        );

        var lowering = context.WithTypeParameters(scope) with { Temporaries = null };
        var parameters = IrToTsOverloadDispatcherBridge.FastPathParameters(function, lowering);
        var body = IrToTsStatementBridge.MapBody(function.Body ?? [], lowering);

        return new TsLocalFunctionStatement(
            new TsFunction(
                IrToTsNamingPolicy.ToLocalName(function.Name),
                parameters,
                IrToTsTypeMapper.Map(function.ReturnType, context.TypeOverrides),
                body,
                Exported: false,
                Async: function.Semantics?.IsAsync == true,
                Generator: function.Semantics?.IsGenerator == true,
                TypeParameters: IrToTsOverloadDispatcherBridge.MapTypeParameters(
                    function.TypeParameters
                )
            ),
            LexicalThis: local.UsesContainingInstance
        );
    }
}
