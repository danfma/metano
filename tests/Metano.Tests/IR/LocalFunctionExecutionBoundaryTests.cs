using Metano.Compiler.Diagnostics;
using Metano.Compiler.Extraction;
using Metano.Compiler.IR;
using Metano.Compiler.TypeScript.AST;
using Metano.Compiler.TypeScript.Bridge;

namespace Metano.Tests.IR;

public class LocalFunctionExecutionBoundaryTests
{
    [Test]
    public async Task HoistedVariableCollision_SavesSubjectOutsideItsDeclarationScope()
    {
        var statement = new IrSwitchStatement(
            new IrIdentifier("value"),
            [
                new IrSwitchCase(
                    [new IrConstantCaseLabel(new IrLiteral(1, IrLiteralKind.Int32))],
                    [
                        new IrVariableDeclaration(
                            "value",
                            new IrPrimitiveTypeRef(IrPrimitive.Int32),
                            new IrLiteral(7, IrLiteralKind.Int32)
                        ),
                        new IrBreakStatement(),
                    ]
                ),
                new IrSwitchCase(
                    [new IrConstantCaseLabel(new IrLiteral(2, IrLiteralKind.Int32))],
                    [
                        new IrExpressionStatement(
                            new IrBinaryExpression(
                                new IrIdentifier("value"),
                                IrBinaryOp.Assign,
                                new IrLiteral(9, IrLiteralKind.Int32)
                            )
                        ),
                        new IrBreakStatement(),
                    ]
                ),
            ]
        );

        var result = (TsBlockStatement)
            IrToTsSwitchStatementBridge.Map(statement, IrToTsBridgeContext.For(null));

        await Assert
            .That(((TsVariableDeclaration)result.Statements[0]).Name)
            .StartsWith("$subject");

        await Assert.That(result.Statements[1]).IsTypeOf<TsBlockStatement>();
    }

    [Test]
    public async Task DesignatorFunctionUsedFromAnotherSection_ReportsErrorAtDeclaration()
    {
        // C# rejects this shape (CS0165), so the check is exercised on the IR directly.
        var function = Local([new IrReturnStatement(new IrIdentifier("n"))]) with
        {
            Span = new IrSourceSpan("probe.cs", 0, 5, 0, 0, 0, 5),
        };

        var statement = new IrSwitchStatement(
            new IrIdentifier("value"),
            [
                new IrSwitchCase(
                    [
                        new IrPatternCaseLabel(
                            new IrTypePattern(
                                new IrPrimitiveTypeRef(IrPrimitive.Int32),
                                new IrPatternDesignator(
                                    "n",
                                    new IrPrimitiveTypeRef(IrPrimitive.Int32)
                                )
                            )
                        ),
                    ],
                    [function, new IrBreakStatement()]
                ),
                new IrSwitchCase(
                    [new IrDefaultCaseLabel()],
                    [new IrReturnStatement(new IrCallExpression(new IrIdentifier("read"), []))]
                ),
            ]
        );

        var diagnostics = new List<MetanoDiagnostic>();

        using (ExtractionDiagnostics.Open(diagnostics.Add))
            SwitchSharedLocals.Hoist(statement);

        var error = diagnostics.Single();

        await Assert.That(error.Severity).IsEqualTo(MetanoDiagnosticSeverity.Error);
        await Assert.That(error.Message).Contains("designator");
    }

    [Test]
    public async Task ReturnInsideSectionLocalFunction_DoesNotRetainStandaloneWrapper()
    {
        var section = new IrSwitchStatement(
            new IrLiteral(1, IrLiteralKind.Int32),
            [
                new IrSwitchCase(
                    [new IrConstantCaseLabel(new IrLiteral(1, IrLiteralKind.Int32))],
                    [
                        Local([new IrReturnStatement(new IrLiteral(5, IrLiteralKind.Int32))]),
                        new IrBreakStatement(),
                    ]
                ),
            ]
        );

        var expression = new IrCallExpression(
            new IrLambdaExpression(
                [],
                null,
                [section, new IrReturnStatement(new IrLiteral(7, IrLiteralKind.Int32))]
            ),
            []
        );

        var (value, prelude) = IrToTsStatementBridge.MapStatementValue(
            expression,
            IrToTsBridgeContext.For(null)
        );

        await Assert.That(prelude.Count).IsGreaterThan(0);
        await Assert.That(value).IsTypeOf<TsLiteral>();
    }

    [Test]
    public async Task LocalFunctionLoopContinue_DoesNotAffectOwningDoWhileLowering()
    {
        var condition = new IrOutArgumentCall(
            new IrCallExpression(new IrIdentifier("next"), []),
            [
                new IrOutArgument(
                    0,
                    "value",
                    new IrOutLocalDeclaration("value", new IrPrimitiveTypeRef(IrPrimitive.Int32)),
                    new IrLiteral(0, IrLiteralKind.Int32)
                ),
            ],
            new IrPrimitiveTypeRef(IrPrimitive.Boolean)
        );

        var loop = new IrDoWhileStatement(
            [
                Local([
                    new IrWhileStatement(
                        new IrLiteral(true, IrLiteralKind.Boolean),
                        [new IrContinueStatement("owner")]
                    ),
                    new IrReturnStatement(new IrLiteral(5, IrLiteralKind.Int32)),
                ]),
            ],
            condition
        )
        {
            Label = "owner",
        };

        var lowered = new ExpressionVariableLowering().Lower(loop);

        await Assert.That(lowered.Single()).IsTypeOf<IrWhileStatement>();
    }

    private static IrLocalFunctionStatement Local(IReadOnlyList<IrStatement> body) =>
        new(
            new IrMethodDeclaration(
                "read",
                IrVisibility.Private,
                false,
                [],
                new IrPrimitiveTypeRef(IrPrimitive.Int32),
                body,
                new IrMethodSemantics()
            ),
            false,
            false
        );
}
