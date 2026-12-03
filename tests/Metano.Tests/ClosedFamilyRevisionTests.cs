using Metano.Compiler;
using Metano.Compiler.Diagnostics;
using Metano.Compiler.TypeScript;
using Metano.Compiler.TypeScript.AST;

namespace Metano.Tests;

public class ClosedFamilyRevisionTests
{
    [Test]
    public async Task DerivedTypeOnly_UsesDefaultWireNameAndRegisteredTag()
    {
        var files = TranspileHelper.Transpile(
            """
            using System.Text.Json.Serialization;
            [assembly: TranspileAssembly]

            [JsonDerivedType(typeof(Registered), "registered")]
            public closed record Command;
            public sealed record Registered : Command;
            """ + ClosedFamilyUnionTests.ClosedPolyfill
        );

        await Assert.That(files["command.ts"]).Contains("abstract readonly $type: \"registered\";");
        await Assert.That(files["registered.ts"]).Contains("override get $type(): \"registered\"");
    }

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
    [Arguments(false)]
    [Arguments(true)]
    public async Task ConfiguredForeignOpenCase_RejectsInheritedNameCollision(bool stj)
    {
        var configuration = stj
            ? "[JsonPolymorphic(TypeDiscriminatorPropertyName = \"type\")] [JsonDerivedType(typeof(Add), \"add\")]"
            : "[ClosedFamily(\"type\")]";

        var (_, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            $$"""
            using Metano.Annotations.TypeScript;
            using System.Text.Json.Serialization;
            [assembly: TranspileAssembly]
            [assembly: EmitPackage("closed-lib")]

            namespace Lib
            {
                {{configuration}}
                public closed record Op;
                public record Add : Op;
            }
            """ + ClosedFamilyUnionTests.ClosedPolyfill,
            """
            [assembly: TranspileAssembly]

            public sealed record AddMore : Lib.Add
            {
                public string Type => "more";
            }
            """
        );

        var conflict = diagnostics.Single(d => d.Code == DiagnosticCodes.ClosedFamilyTagSuppressed);

        await Assert.That(conflict.Severity).IsEqualTo(MetanoDiagnosticSeverity.Error);
        await Assert.That(conflict.Message).Contains("'AddMore' declares a 'type' member");

        var location = conflict.Location!;

        await Assert
            .That(location.SourceTree!.GetText().ToString(location.SourceSpan))
            .IsEqualTo("AddMore");
    }

    [Test]
    public async Task TypedTags_DistinguishNumberOneFromStringOne()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System.Text.Json.Serialization;
            [assembly: TranspileAssembly]

            [JsonPolymorphic]
            [JsonDerivedType(typeof(TextCase), "1")]
            [JsonDerivedType(typeof(IntCase), 1)]
            public closed record Command;
            public sealed record TextCase : Command;
            public sealed record IntCase : Command;
            """ + ClosedFamilyUnionTests.ClosedPolyfill
        );

        await Assert.That(files["command.ts"]).Contains("abstract readonly $type: \"1\" | 1;");

        await Assert
            .That(diagnostics.Any(d => d.Code == DiagnosticCodes.ClosedFamilyTagSuppressed))
            .IsFalse();
    }

    [Test]
    public async Task RegisteredTag_CollidingWithFallback_SuppressesTheFamily()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System.Text.Json.Serialization;
            [assembly: TranspileAssembly]

            [JsonPolymorphic]
            [JsonDerivedType(typeof(Registered), "Fallback")]
            public closed record Command;
            public sealed record Registered : Command;
            public sealed record Fallback : Command;
            """ + ClosedFamilyUnionTests.ClosedPolyfill
        );

        var warning = diagnostics.Single(d => d.Code == DiagnosticCodes.ClosedFamilyTagSuppressed);

        await Assert.That(warning.Severity).IsEqualTo(MetanoDiagnosticSeverity.Warning);
        await Assert.That(warning.Message).Contains("JSON discriminant");
        await Assert.That(files["command.ts"]).Contains("export abstract class Command");
    }

    [Test]
    public async Task MissingRegistration_WarnsOnTheFallbackCaseWithMs0074()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System.Text.Json.Serialization;
            [assembly: TranspileAssembly]

            [JsonPolymorphic]
            [JsonDerivedType(typeof(Registered), "registered")]
            public closed record Command;
            public sealed record Registered : Command;
            public sealed record Fallback : Command;
            """ + ClosedFamilyUnionTests.ClosedPolyfill
        );

        var warning = diagnostics.Single(d => d.Code == "MS0074");

        await Assert.That(warning.Severity).IsEqualTo(MetanoDiagnosticSeverity.Warning);
        await Assert.That(warning.Message).Contains("case 'Fallback'");
        await Assert.That(warning.Message).Contains("'$type'");

        var location = warning.Location!;

        await Assert
            .That(location.SourceTree!.GetText().ToString(location.SourceSpan))
            .IsEqualTo("Fallback");
    }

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
}
