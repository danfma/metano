using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

public class ClosedFamilyJsonDiscriminantTests
{
    [Test]
    [Arguments("")]
    [Arguments("constructor")]
    [Arguments("tag")]
    public async Task ConstructorWireName_SuppressesUnionWithoutRenaming(string configuredName)
    {
        var configuration =
            configuredName.Length == 0 ? "" : $"[ClosedFamily(\"{configuredName}\")]";

        var (files, diagnostics) = TranspileHelper.TranspileWithJsonSourceGenerator(
            $$"""
            using Metano.Annotations.TypeScript;
            using System.Text.Json.Serialization;
            [assembly: TranspileAssembly]

            {{configuration}}
            [JsonPolymorphic(TypeDiscriminatorPropertyName = "constructor")]
            [JsonDerivedType(typeof(Registered), "registered")]
            public closed record Command;
            public sealed record Registered(int Value) : Command;

            [JsonSerializable(typeof(Command))]
            public partial class WireContext : JsonSerializerContext;
            """ + ClosedFamilyUnionTests.ClosedPolyfill
        );

        var warning = diagnostics.Single(d => d.Code == "MS0073");

        await Assert.That(warning.Severity).IsEqualTo(MetanoDiagnosticSeverity.Warning);
        await Assert.That(warning.Message).Contains("constructor");
        await Assert.That(warning.Message).Contains("class member");

        if (configuredName.Length != 0)
        {
            var configurationWarning = diagnostics.Single(d => d.Code == "MS0075");

            await Assert
                .That(configurationWarning.Severity)
                .IsEqualTo(MetanoDiagnosticSeverity.Warning);

            await Assert.That(configurationWarning.Message).Contains("constructor");

            var configurationLocation = configurationWarning.Location!;

            await Assert
                .That(
                    configurationLocation
                        .SourceTree!.GetText()
                        .ToString(configurationLocation.SourceSpan)
                )
                .IsEqualTo($"ClosedFamily(\"{configuredName}\")");
        }
        else
        {
            await Assert.That(diagnostics.Any(d => d.Code == "MS0075")).IsFalse();
        }

        var location = warning.Location!;

        await Assert
            .That(location.SourceTree!.GetText().ToString(location.SourceSpan))
            .IsEqualTo("Command");

        await Assert.That(files["command.ts"]).Contains("export abstract class Command");
        await Assert.That(files["command.ts"]).DoesNotContain("export type Command =");
        await Assert.That(files["registered.ts"]).DoesNotContain("get constructor()");
        await Assert.That(files["registered.ts"]).DoesNotContain("get kind()");
        await Assert.That(files["registered.ts"]).DoesNotContain("get tag()");
        await Assert.That(files["wire-context.ts"]).Contains("discriminator: \"constructor\"");
        await Assert.That(files["wire-context.ts"]).Contains("tag: \"registered\"");

        var (exitCode, errors) = await Support.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        await Assert.That(errors).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    [Test]
    public async Task EmptyWireName_SuppressesUnionWithoutRenaming()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithJsonSourceGenerator(
            """
            using System.Text.Json.Serialization;
            [assembly: TranspileAssembly]

            [JsonPolymorphic(TypeDiscriminatorPropertyName = "")]
            [JsonDerivedType(typeof(Registered), "registered")]
            public closed record Command;
            public sealed record Registered : Command;

            [JsonSerializable(typeof(Command))]
            public partial class WireContext : JsonSerializerContext;
            """ + ClosedFamilyUnionTests.ClosedPolyfill
        );

        var warning = diagnostics.Single(d => d.Code == "MS0073");

        await Assert.That(warning.Severity).IsEqualTo(MetanoDiagnosticSeverity.Warning);
        await Assert.That(warning.Message).Contains("'' cannot be used");
        await Assert.That(files["command.ts"]).Contains("export abstract class Command");
        await Assert.That(files["command.ts"]).DoesNotContain("export type Command =");
        await Assert.That(files["registered.ts"]).DoesNotContain("get \"\"()");
        await Assert.That(files["registered.ts"]).DoesNotContain("get kind()");
        await Assert.That(files["wire-context.ts"]).Contains("discriminator: \"\"");

        var (exitCode, errors) = await Support.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        await Assert.That(errors).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task PrototypeChainWireName_SuppressesUnionWithoutRenaming(bool configured)
    {
        var configuration = configured ? "[ClosedFamily(\"tag\")]" : "";

        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            using Metano.Annotations.TypeScript;
            using System.Text.Json.Serialization;
            [assembly: TranspileAssembly]

            {{configuration}}
            [JsonPolymorphic(TypeDiscriminatorPropertyName = "__proto__")]
            [JsonDerivedType(typeof(Registered), "registered")]
            public closed record Command;
            public sealed record Registered : Command;
            """ + ClosedFamilyUnionTests.ClosedPolyfill
        );

        var warning = diagnostics.Single(d => d.Code == "MS0073");

        await Assert.That(warning.Severity).IsEqualTo(MetanoDiagnosticSeverity.Warning);
        await Assert.That(warning.Message).Contains("__proto__");

        var location = warning.Location!;

        await Assert
            .That(location.SourceTree!.GetText().ToString(location.SourceSpan))
            .IsEqualTo("Command");

        await Assert.That(diagnostics.Count(d => d.Code == "MS0075")).IsEqualTo(configured ? 1 : 0);
        await Assert.That(files["command.ts"]).Contains("export abstract class Command");
        await Assert.That(files["command.ts"]).DoesNotContain("export type Command =");
        await Assert.That(files["registered.ts"]).DoesNotContain("get __proto__()");
        await Assert.That(files["registered.ts"]).DoesNotContain("get tag()");
        await Assert.That(files["registered.ts"]).DoesNotContain("get kind()");

        var (exitCode, errors) = await Support.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        await Assert.That(errors).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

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
    [Arguments(true)]
    [Arguments(false)]
    public async Task StjDiscriminants_RoundTripThroughBun(bool explicitPolymorphic)
    {
        var annotation = explicitPolymorphic
            ? "[JsonPolymorphic(TypeDiscriminatorPropertyName = \"wire-tag\")]"
            : "";

        var name = explicitPolymorphic ? "wire-tag" : "$type";

        var (files, _) = TranspileHelper.TranspileWithJsonSourceGenerator(
            $$"""
            using System.Text.Json.Serialization;
            [assembly: TranspileAssembly]

            {{annotation}}
            [JsonDerivedType(typeof(TextCase), "monthly")]
            [JsonDerivedType(typeof(IntCase), 7)]
            public closed record Period;
            public sealed record TextCase([property: JsonPropertyName("wire-value")] int Months) : Period;
            public sealed record IntCase(int Years) : Period;

            [JsonSerializable(typeof(Period))]
            public partial class WireContext : JsonSerializerContext;
            """ + ClosedFamilyUnionTests.ClosedPolyfill
        );

        var result = await Support.BunTestRunner.Run(
            files,
            $$"""
            import { Period } from './period.ts';
            import { TextCase } from './text-case.ts';
            import { IntCase } from './int-case.ts';
            import { WireContext } from './wire-context.ts';
            import { JsonSerializer } from 'metano-runtime/system/json';

            const spec = WireContext.default.period;
            const results: string[] = [];
            for (const original of [new TextCase(3), new IntCase(2)]) {
              const wire = JsonSerializer.serialize(original, spec);
              const restored = JsonSerializer.deserialize(wire, spec);
              if (wire['{{name}}'] !== original['{{name}}'] || restored['{{name}}'] !== original['{{name}}']) {
                throw new Error('The discriminant disagrees with the JSON wire tag');
              }
              if (original instanceof TextCase && (wire['wire-value'] !== original.months || restored.months !== original.months)) {
                throw new Error('The quoted JSON property name did not round-trip');
              }
              results.push(`${original['{{name}}']}:${restored['{{name}}']}:${restored instanceof Period}:${restored instanceof original.constructor}`);
            }
            console.log(results.join('|'));
            """
        );

        await Assert.That(result).IsEqualTo("monthly:monthly:true:true|7:7:true:true");
    }

    [Test]
    public async Task DefaultName_NestedCasesAndFallback_AreResolvedAtTheRoot()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System.Text.Json.Serialization;
            [assembly: TranspileAssembly]

            [JsonPolymorphic]
            [JsonDerivedType(typeof(Family.Monthly), "monthly")]
            [JsonDerivedType(typeof(Family.Yearly), 1)]
            public closed record Family
            {
                public closed record Calendar : Family;
                public sealed record Monthly : Calendar;
                public sealed record Yearly : Calendar;
                public sealed record Unregistered : Family;
            }
            """ + ClosedFamilyUnionTests.ClosedPolyfill
        );

        var output = string.Join("\n", files.Values);

        await Assert
            .That(output)
            .Contains("abstract readonly $type: \"monthly\" | 1 | \"Unregistered\";");

        await Assert.That(output).Contains("abstract override readonly $type: \"monthly\" | 1;");
        await Assert.That(diagnostics.Count(d => d.Code == "MS0074")).IsEqualTo(1);

        var (exitCode, typeErrors) = await Support.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        await Assert.That(typeErrors).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    [Test]
    public async Task SerializerAndStrictGuards_KeepTheSameTaggedFamily()
    {
        var (files, _) = TranspileHelper.TranspileWithJsonSourceGenerator(
            """
            using System.Text.Json.Serialization;
            using Metano.Annotations.TypeScript;
            [assembly: TranspileAssembly]

            [JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
            [JsonDerivedType(typeof(Monthly), "monthly")]
            [GenerateGuard, StrictUnionGuard]
            public closed record Period;

            [GenerateGuard]
            public sealed record Monthly(int Months) : Period;

            [JsonSerializable(typeof(Period))]
            public partial class WireContext : JsonSerializerContext;
            """ + ClosedFamilyUnionTests.ClosedPolyfill
        );

        await Assert.That(files["monthly.ts"]).Contains("override get type(): \"monthly\"");
        await Assert.That(files["period.ts"]).Contains("return value instanceof Period$Base;");
        await Assert.That(files["wire-context.ts"]).Contains("discriminator: \"type\"");
        await Assert.That(files["wire-context.ts"]).Contains("tag: \"monthly\"");

        var (exitCode, output) = await Support.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    [Test]
    [Arguments("type", "type")]
    [Arguments("$type", "$type")]
    [Arguments("wire-tag", "\"wire-tag\"")]
    public async Task StjTags_UseTheWireNameAndTypedLiterals(string name, string emittedName)
    {
        var files = TranspileHelper.Transpile(
            $$"""
            using System.Text.Json.Serialization;
            [assembly: TranspileAssembly]

            [JsonPolymorphic(TypeDiscriminatorPropertyName = "{{name}}")]
            [JsonDerivedType(typeof(TextCase), "monthly")]
            [JsonDerivedType(typeof(IntCase), 7)]
            [GenerateGuard]
            public closed record Period;

            [GenerateGuard]
            public sealed record TextCase(int Months) : Period;

            public sealed record IntCase : Period;
            """ + ClosedFamilyUnionTests.ClosedPolyfill
        );

        await Assert
            .That(files["period.ts"])
            .Contains($"abstract readonly {emittedName}: \"monthly\" | 7;");

        await Assert
            .That(files["text-case.ts"])
            .Contains($"override get {emittedName}(): \"monthly\"");

        await Assert.That(files["int-case.ts"]).Contains($"override get {emittedName}(): 7");
        await Assert.That(files["int-case.ts"]).Contains("return 7;");
        await Assert.That(files["period.ts"]).Contains("return value instanceof Period$Base;");

        var (exitCode, output) = await Support.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }
}
