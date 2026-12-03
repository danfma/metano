using Metano.Compiler.TypeScript;
using Metano.Compiler.TypeScript.AST;

namespace Metano.Tests;

public class PrinterPropertyNameTests
{
    [Test]
    public async Task ObjectLiteralPropertyName_QuotesHyphensAndEscapesQuotes()
    {
        var expression = new TsObjectLiteral([
            new TsObjectProperty("wire-tag", new TsStringLiteral("registered")),
            new TsObjectProperty("quote\"tag", new TsLiteral("1")),
            new TsObjectProperty("\"tag", new TsLiteral("2")),
            new TsObjectProperty("[tag]", new TsLiteral("3")),
            new TsObjectProperty("tag\n", new TsLiteral("4")),
            new TsObjectProperty("tag²", new TsLiteral("5")),
        ]);

        var output = new Printer().PrintExpressionFragment(expression);

        await Assert.That(output).Contains("\"wire-tag\": \"registered\"");
        await Assert.That(output).Contains("\"quote\\\"tag\": 1");
        await Assert.That(output).Contains("\"\\\"tag\": 2");
        await Assert.That(output).Contains("\"[tag]\": 3");
        await Assert.That(output).Contains("\"tag\\n\": 4");
        await Assert.That(output).Contains("\"tag²\": 5");
    }

    [Test]
    public async Task ConstObject_QuotesShapeAndValuePropertyNames()
    {
        var declaration = new TsConstObject(
            "Wire",
            [
                new TsConstObjectEntry("wire-tag", new TsStringLiteral("registered")),
                new TsConstObjectEntry("quote\"tag", new TsLiteral("1")),
            ],
            Shape: new TsObjectType([
                new TsObjectTypeField("wire-tag", new TsNamedType("string")),
                new TsObjectTypeField("quote\"tag", new TsNamedType("number")),
            ])
        );

        var output = new Printer().Print(new TsSourceFile("wire.ts", [declaration]));

        await Assert.That(output).Contains("\"wire-tag\": string;");
        await Assert.That(output).Contains("\"quote\\\"tag\": number;");
        await Assert.That(output).Contains("\"wire-tag\": \"registered\",");
        await Assert.That(output).Contains("\"quote\\\"tag\": 1,");

        var (exitCode, errors) = await TreeShaking.StrictTypeCheck.Run(
            new Dictionary<string, string> { ["wire.ts"] = output },
            new Dictionary<string, string>()
        );

        await Assert.That(errors).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }
}
