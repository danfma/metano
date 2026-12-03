using Metano.Compiler;
using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

public class ClosedFamilyConfigurationTests
{
    [Test]
    [Arguments("\"\"", "public closed record Command;", "Command", "empty")]
    [Arguments("null", "public closed record Command;", "Command", "null")]
    [Arguments("\"tag\"", "public abstract record Command;", "Command", "root")]
    [Arguments("\"tag\"", "public closed record Middle : Command;", "Middle", "root")]
    [Arguments("\"tag\"", "public sealed record Registered : Command;", "Registered", "root")]
    public async Task InvalidConfiguration_WarnsAtItsApplication(
        string argument,
        string declaration,
        string typeName,
        string reason
    )
    {
        var prefix = typeName == "Command" ? "" : "public closed record Command;";

        var suffix =
            typeName == "Registered" ? "" : $"public sealed record Registered : {typeName};";

        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            using Metano.Annotations.TypeScript;
            [assembly: TranspileAssembly]

            {{prefix}}
            [ClosedFamily({{argument}})]
            {{declaration}}
            {{suffix}}
            """ + ClosedFamilyUnionTests.ClosedPolyfill
        );

        var warning = diagnostics.Single(d => d.Code == "MS0075");

        await Assert.That(warning.Severity).IsEqualTo(MetanoDiagnosticSeverity.Warning);
        await Assert.That(warning.Message).Contains(typeName);
        await Assert.That(warning.Message).Contains(reason);
        await Assert.That(warning.Location).IsNotNull();

        var location = warning.Location!;

        await Assert
            .That(location.SourceTree!.GetText().ToString(location.SourceSpan))
            .IsEqualTo($"ClosedFamily({argument})");

        if (argument is "\"\"" or "null")
            await Assert
                .That(files["command.ts"])
                .Contains("abstract readonly kind: \"Registered\";");
    }

    [Test]
    [Arguments("[JsonPolymorphic(TypeDiscriminatorPropertyName = \"type\")]")]
    [Arguments("")]
    public async Task ConflictingStjConfiguration_WarnsAndUsesWireName(string polymorphic)
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            using Metano.Annotations.TypeScript;
            using System.Text.Json.Serialization;
            [assembly: TranspileAssembly]

            [ClosedFamily("tag")]
            {{polymorphic}}
            [JsonDerivedType(typeof(Registered), "registered")]
            public closed record Command;
            public sealed record Registered : Command;
            """ + ClosedFamilyUnionTests.ClosedPolyfill
        );

        var warning = diagnostics.Single(d => d.Code == "MS0075");
        var name = polymorphic.Length == 0 ? "$type" : "type";

        await Assert.That(warning.Severity).IsEqualTo(MetanoDiagnosticSeverity.Warning);
        await Assert.That(warning.Message).Contains("System.Text.Json");

        await Assert
            .That(files["registered.ts"])
            .Contains($"override get {name}(): \"registered\"");

        var location = warning.Location!;

        await Assert
            .That(location.SourceTree!.GetText().ToString(location.SourceSpan))
            .IsEqualTo("ClosedFamily(\"tag\")");
    }

    [Test]
    [Arguments("[JsonPolymorphic(TypeDiscriminatorPropertyName = \"type\")]", "type")]
    [Arguments("", "$type")]
    public async Task MatchingStjConfiguration_DoesNotWarn(string polymorphic, string name)
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            using Metano.Annotations.TypeScript;
            using System.Text.Json.Serialization;
            [assembly: TranspileAssembly]

            [ClosedFamily("{{name}}")]
            {{polymorphic}}
            [JsonDerivedType(typeof(Registered), "registered")]
            public closed record Command;
            public sealed record Registered : Command;
            """ + ClosedFamilyUnionTests.ClosedPolyfill
        );

        await Assert.That(diagnostics.Any(d => d.Code == "MS0075")).IsFalse();

        await Assert
            .That(files["registered.ts"])
            .Contains($"override get {name}(): \"registered\"");
    }

    [Test]
    public async Task ClosedFamilyAccessor_IgnoresUnrelatedAttributes()
    {
        var compilation = TranspileHelper.CompileLibrary(
            """
            [Other.ClosedFamily("tag")]
            public closed record Command;
            public sealed record Registered : Command;

            namespace Other
            {
                public sealed class ClosedFamilyAttribute(string name) : Attribute;
            }
            """ + ClosedFamilyUnionTests.ClosedPolyfill
        );

        var type = compilation.GetTypeByMetadataName("Command")!;

        await Assert.That(type.GetClosedFamilyDiscriminantName()).IsNull();
        await Assert.That(type.FindClosedFamilyAttribute()).IsNull();
    }

    [Test]
    [Arguments("constructor")]
    [Arguments("prototype")]
    public async Task UnusableClassMemberName_WarnsAndFallsBackToKind(string name)
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            using Metano.Annotations.TypeScript;
            [assembly: TranspileAssembly]

            [ClosedFamily("{{name}}")]
            public closed record Command;
            public sealed record Registered : Command;
            """ + ClosedFamilyUnionTests.ClosedPolyfill
        );

        var warning = diagnostics.Single(d => d.Code == "MS0075");

        await Assert.That(warning.Severity).IsEqualTo(MetanoDiagnosticSeverity.Warning);
        await Assert.That(warning.Message).Contains(name);
        await Assert.That(warning.Message).Contains("class member");

        var location = warning.Location!;

        await Assert
            .That(location.SourceTree!.GetText().ToString(location.SourceSpan))
            .IsEqualTo($"ClosedFamily(\"{name}\")");

        await Assert.That(files["command.ts"]).Contains("abstract readonly kind: \"Registered\";");
        await Assert.That(files["registered.ts"]).Contains("override get kind(): \"Registered\"");

        var (exitCode, errors) = await TreeShaking.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        await Assert.That(errors).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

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
