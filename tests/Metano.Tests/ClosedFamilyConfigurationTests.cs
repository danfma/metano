namespace Metano.Tests;

public class ClosedFamilyConfigurationTests
{
    [Test]
    [Arguments("type", "type")]
    [Arguments("wire-tag", "\"wire-tag\"")]
    public async Task ConfiguredName_AvoidsKindCollision(string name, string emittedName)
    {
        var files = TranspileHelper.Transpile(
            $$"""
            using Metano.Annotations.TypeScript;
            [assembly: TranspileAssembly]

            [ClosedFamily("{{name}}")]
            public closed record Command;

            public sealed record Registered(string Kind) : Command;

            """ + ClosedFamilyUnionTests.ClosedPolyfill
        );

        await Assert.That(files["command.ts"]).Contains("export type Command = Registered;");

        await Assert
            .That(files["registered.ts"])
            .Contains($"override get {emittedName}(): \"Registered\"");

        await Assert.That(files["registered.ts"]).Contains("kind: string;");

        var (exitCode, output) = await TreeShaking.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    [Test]
    public async Task ConfiguredName_StillReportsARealCollision()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using Metano.Annotations.TypeScript;
            [assembly: TranspileAssembly]

            [ClosedFamily("type")]
            public closed record Command;
            public sealed record Registered(string Type) : Command;
            """ + ClosedFamilyUnionTests.ClosedPolyfill
        );

        await Assert.That(files["command.ts"]).Contains("export abstract class Command");

        await Assert
            .That(diagnostics.Single(d => d.Code == "MS0073").Message)
            .Contains("already emits a 'type' member");
    }

    [Test]
    public async Task StjName_TakesPrecedenceOverConfigurationAndAvoidsKindCollision()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using Metano.Annotations.TypeScript;
            using System.Text.Json.Serialization;
            [assembly: TranspileAssembly]

            [ClosedFamily("kind")]
            [JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
            [JsonDerivedType(typeof(Registered), "registered")]
            public closed record Command;
            public sealed record Registered(string Kind) : Command;
            """ + ClosedFamilyUnionTests.ClosedPolyfill
        );

        await Assert.That(files["command.ts"]).Contains("export type Command = Registered;");
        await Assert.That(files["registered.ts"]).Contains("override get type(): \"registered\"");
        await Assert.That(diagnostics.Any(d => d.Code == "MS0073")).IsFalse();
    }

    [Test]
    public async Task ConfiguredName_IsInheritedByIntermediateAndNestedCases()
    {
        var files = TranspileHelper.Transpile(
            """
            using Metano.Annotations.TypeScript;
            [assembly: TranspileAssembly]

            [ClosedFamily("tag")]
            public closed record Command
            {
                public closed record Event : Command;
                public sealed record Registered(string Kind) : Event;
            }
            """ + ClosedFamilyUnionTests.ClosedPolyfill
        );

        await Assert
            .That(files["command.ts"])
            .Contains("abstract override readonly tag: \"Registered\";");

        await Assert.That(files["command.ts"]).Contains("override get tag(): \"Registered\"");
    }
}
