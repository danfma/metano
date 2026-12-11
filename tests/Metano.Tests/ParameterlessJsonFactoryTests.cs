namespace Metano.Tests;

/// <summary>
/// A <c>SerializerContext</c> factory for a class whose constructor takes no
/// parameters constructs the instance and then assigns the JSON properties, the
/// inherited ones included, instead of passing them as constructor arguments
/// (#421).
/// </summary>
public class ParameterlessJsonFactoryTests
{
    private const string Source = """
        using System.Text.Json.Serialization;

        [Transpile, EmitInFile("probes")]
        public class Media
        {
            public string Name { get; init; } = "";

            public long Size { get; init; }
        }

        [Transpile, EmitInFile("probes")]
        public class Photo : Media
        {
            public string Path { get; init; } = "";
        }

        [Transpile, EmitInFile("probes")]
        [JsonSerializable(typeof(Photo))]
        public partial class JsonContext : JsonSerializerContext
        {
            public JsonContext() : base(new System.Text.Json.JsonSerializerOptions()) { }

            protected override System.Text.Json.JsonSerializerOptions? GeneratedSerializerOptions => null;

            public override System.Text.Json.Serialization.Metadata.JsonTypeInfo? GetTypeInfo(Type type) => null;
        }
        """;

    [Test]
    public async Task Factory_ConstructsThenAssigns()
    {
        var probes = TranspileHelper.Transpile(Source)["probes.ts"];

        await Assert
            .That(probes)
            .Contains(
                "factory: (p: Record<string, unknown>) => Object.assign(new Photo(), { name: p.name as string, size: p.size as bigint, path: p.path as string }),"
            );
    }

    [Test]
    public async Task Output_TypeChecksUnderStrict()
    {
        var files = TranspileHelper.Transpile(Source);

        var (exitCode, output) = await Support.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    [Test]
    public async Task Deserialize_PopulatesInheritedProperties()
    {
        var files = TranspileHelper.Transpile(Source);

        var driver = """
            import { JsonContext, Photo } from "./probes.ts";
            import { JsonSerializer } from "metano-runtime/system/json";

            const photo = JsonSerializer.deserialize({ Name: "cat", Size: 5, Path: "/cat.png" }, JsonContext.default.photo);
            console.log([photo instanceof Photo, photo.name, String(photo.size), photo.path].join(","));
            """;

        await Assert
            .That(await Support.BunTestRunner.Run(files["probes.ts"], driver))
            .IsEqualTo("true,cat,5,/cat.png");
    }
}
