namespace Metano.Tests;

public class ClosedFamilyJsonDiscriminantTests
{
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

        var result = await ShadowedDispatchOverloadTests.RunWithBun(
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

        var (exitCode, typeErrors) = await TreeShaking.StrictTypeCheck.Run(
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

        var (exitCode, output) = await TreeShaking.StrictTypeCheck.Run(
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

        var (exitCode, output) = await TreeShaking.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }
}
