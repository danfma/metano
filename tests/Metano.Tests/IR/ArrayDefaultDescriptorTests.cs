using Metano.Compiler.Diagnostics;
using Metano.Compiler.Extraction;
using Metano.Compiler.IR;
using Metano.Compiler.TypeScript.Bridge;

namespace Metano.Tests.IR;

public class ArrayDefaultDescriptorTests
{
    [Test]
    public async Task UnresolvedDescriptor_DiagnosesAndThrows()
    {
        var parameter = new IrTypeParameterRef("T");

        var creation = new IrArrayCreation(
            parameter,
            new IrLiteral(2, IrLiteralKind.Int32),
            new IrReifiedDefaultExpression(parameter),
            LengthIsNonNegativeConstant: true
        );

        var diagnostics = new List<MetanoDiagnostic>();
        using var recording = ExtractionDiagnostics.Open(diagnostics.Add);
        var mapped = IrToTsExpressionBridge.Map(creation, IrToTsBridgeContext.For(null));

        var emitted = Metano.Compiler.TypeScript.DeferredHelperNames.Resolve(
            new Metano.Compiler.TypeScript.Printer().PrintExpressionFragment(mapped),
            null
        );

        await Assert.That(diagnostics.Count).IsEqualTo(1);
        await Assert.That(diagnostics[0].Code).IsEqualTo(DiagnosticCodes.UnsupportedFeature);
        await Assert.That(diagnostics[0].Severity).IsEqualTo(MetanoDiagnosticSeverity.Error);

        await Assert
            .That(emitted)
            .IsEqualTo(
                "throwError(new Error(\"Unsupported expression: ArrayCreationDefaultDescriptor\"))"
            );

        await Assert.That(emitted).DoesNotContain("UnknownType");
    }
}
