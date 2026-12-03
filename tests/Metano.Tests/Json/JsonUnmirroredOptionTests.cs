using Metano.Compiler.Diagnostics;

namespace Metano.Tests.Json;

/// <summary>
/// <c>MS0037</c> (<c>UnmirroredJsonOption</c>, Warning) for every
/// <c>[JsonSourceGenerationOptions]</c> option and System.Text.Json attribute
/// the generated context does not mirror (spec 009 FR-046, DECIDED-25, slice
/// S6b, #268), and its absence for what it mirrors or what does not change
/// the JSON value.
///
/// The classification covers every writable property of
/// <c>JsonSourceGenerationOptionsAttribute</c> and every attribute of
/// <c>System.Text.Json.Serialization</c> on .NET 10 (SDK 10.0.401, read by
/// reflection): <c>AllowDuplicateProperties</c>,
/// <c>AllowOutOfOrderMetadataProperties</c>, <c>AllowTrailingCommas</c>,
/// <c>Converters</c>, <c>DefaultBufferSize</c>, <c>DefaultIgnoreCondition</c>,
/// <c>DictionaryKeyPolicy</c>, <c>GenerationMode</c>,
/// <c>IgnoreReadOnlyFields</c>, <c>IgnoreReadOnlyProperties</c>,
/// <c>IncludeFields</c>, <c>IndentCharacter</c>, <c>IndentSize</c>,
/// <c>MaxDepth</c>, <c>NewLine</c>, <c>NumberHandling</c>,
/// <c>PreferredObjectCreationHandling</c>, <c>PropertyNameCaseInsensitive</c>,
/// <c>PropertyNamingPolicy</c>, <c>ReadCommentHandling</c>,
/// <c>ReferenceHandler</c>, <c>RespectNullableAnnotations</c>,
/// <c>RespectRequiredConstructorParameters</c>, <c>UnknownTypeHandling</c>,
/// <c>UnmappedMemberHandling</c>, <c>UseStringEnumConverter</c>,
/// <c>WriteIndented</c>; and <c>[JsonConstructor]</c>, <c>[JsonConverter]</c>,
/// <c>[JsonDerivedType]</c>, <c>[JsonExtensionData]</c>, <c>[JsonIgnore]</c>,
/// <c>[JsonInclude]</c>, <c>[JsonNumberHandling]</c>,
/// <c>[JsonObjectCreationHandling]</c>, <c>[JsonPolymorphic]</c>,
/// <c>[JsonPropertyName]</c>, <c>[JsonPropertyOrder]</c>,
/// <c>[JsonRequired]</c>, <c>[JsonSerializable]</c>,
/// <c>[JsonSourceGenerationOptions]</c>, <c>[JsonStringEnumMemberName]</c>,
/// <c>[JsonUnmappedMemberHandling]</c>. Measured: a nullable
/// <c>[JsonRequired]</c> member missing from the payload throws
/// <c>JsonException</c> "JSON deserialization for type 'TestApp.Req1' was
/// missing required properties including: 'Note'."; <c>JsonIgnoreCondition</c>
/// has <c>Never</c>, <c>Always</c>, <c>WhenWritingDefault</c>,
/// <c>WhenWritingNull</c>, <c>WhenWriting</c> and <c>WhenReading</c>.
/// </summary>
public class JsonUnmirroredOptionTests
{
    [Test]
    [Arguments("Item", "UseStringEnumConverter = true")]
    [Arguments("int", "UseStringEnumConverter = true")]
    [Arguments("Item", "Converters = new[] { typeof(JsonStringEnumConverter) }")]
    [Arguments(
        "Item",
        "Converters = new[] { typeof(Metano.Interop.ReadOnlyJsArrayJsonConverter<int>), typeof(JsonStringEnumConverter) }"
    )]
    public async Task StringEnumOption_WithNoReachedEnums_IsMirrored(string root, string option)
    {
        var diagnostics = UnmirroredOf(
            $$"""
            [Transpile]
            public enum Unrelated { A, B }

            {{Item}}

            [Transpile]
            [JsonSourceGenerationOptions({{option}})]
            [JsonSerializable(typeof({{root}}))]
            """
        );

        await Assert.That(diagnostics).IsEmpty();
    }

    private const string ContextPath = "test-app/json-context.ts";

    private const string ContextBoilerplate = """
        public partial class JsonContext : JsonSerializerContext
        {
            public JsonContext() : base(new System.Text.Json.JsonSerializerOptions()) { }
            protected override System.Text.Json.JsonSerializerOptions? GeneratedSerializerOptions => null;
            public override System.Text.Json.Serialization.Metadata.JsonTypeInfo? GetTypeInfo(Type type) => null;
        }
        """;

    private const string Item = """
        [Transpile]
        public sealed record Item(string Name, int Count);
        """;

    [Test]
    [Arguments(
        "DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault",
        "DefaultIgnoreCondition"
    )]
    [Arguments("IgnoreReadOnlyProperties = true", "IgnoreReadOnlyProperties")]
    [Arguments("IgnoreReadOnlyFields = true", "IgnoreReadOnlyFields")]
    [Arguments("IncludeFields = true", "IncludeFields")]
    [Arguments("ReferenceHandler = JsonKnownReferenceHandler.Preserve", "ReferenceHandler")]
    [Arguments("DictionaryKeyPolicy = JsonKnownNamingPolicy.CamelCase", "DictionaryKeyPolicy")]
    [Arguments("ReadCommentHandling = JsonCommentHandling.Skip", "ReadCommentHandling")]
    [Arguments("AllowTrailingCommas = true", "AllowTrailingCommas")]
    [Arguments("AllowDuplicateProperties = false", "AllowDuplicateProperties")]
    [Arguments(
        "UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow",
        "UnmappedMemberHandling"
    )]
    [Arguments("UnknownTypeHandling = JsonUnknownTypeHandling.JsonNode", "UnknownTypeHandling")]
    [Arguments(
        "PreferredObjectCreationHandling = JsonObjectCreationHandling.Populate",
        "PreferredObjectCreationHandling"
    )]
    [Arguments("RespectNullableAnnotations = true", "RespectNullableAnnotations")]
    [Arguments(
        "RespectRequiredConstructorParameters = true",
        "RespectRequiredConstructorParameters"
    )]
    [Arguments("MaxDepth = 8", "MaxDepth")]
    [Arguments("NumberHandling = JsonNumberHandling.WriteAsString", "NumberHandling.WriteAsString")]
    [Arguments(
        "NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals",
        "NumberHandling.AllowNamedFloatingPointLiterals"
    )]
    [Arguments(
        "NumberHandling = JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.WriteAsString",
        "NumberHandling.WriteAsString"
    )]
    public async Task UnmirroredContextOption_IsReportedAtTheOption(string options, string setting)
    {
        var diagnostics = UnmirroredOf(ContextWith(options));

        await Assert.That(diagnostics).Count().IsEqualTo(1);
        await Assert.That(diagnostics[0].Severity).IsEqualTo(MetanoDiagnosticSeverity.Warning);

        await Assert
            .That(diagnostics[0].Message)
            .IsEqualTo(
                $"'{setting}' changes the JSON wire format, but the generated TypeScript "
                    + "context does not mirror it."
            );

        await Assert.That(SourceTextOf(diagnostics[0])).IsEqualTo(options);
    }

    [Test]
    public async Task EveryUnmirroredFlag_IsReportedOnce()
    {
        var diagnostics = UnmirroredOf(
            ContextWith(
                "NumberHandling = JsonNumberHandling.WriteAsString | JsonNumberHandling.AllowNamedFloatingPointLiterals"
            )
        );

        await Assert
            .That(string.Join(", ", diagnostics.Select(QuotedNameOf)))
            .IsEqualTo(
                "NumberHandling.WriteAsString, NumberHandling.AllowNamedFloatingPointLiterals"
            );
    }

    // Mirrored options (FR-048, FR-002), formatting and buffering options,
    // and every unmirrored option set to its System.Text.Json default.
    [Test]
    [Arguments("JsonSerializerDefaults.Web")]
    [Arguments("PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower")]
    [Arguments("PropertyNameCaseInsensitive = true")]
    [Arguments("NumberHandling = JsonNumberHandling.AllowReadingFromString")]
    [Arguments("NumberHandling = JsonNumberHandling.Strict")]
    [Arguments("AllowOutOfOrderMetadataProperties = true")]
    [Arguments("WriteIndented = true")]
    [Arguments("IndentCharacter = '\\t'")]
    [Arguments("IndentSize = 4")]
    [Arguments("NewLine = \"\\n\"")]
    [Arguments("DefaultBufferSize = 1024")]
    [Arguments("GenerationMode = JsonSourceGenerationMode.Metadata")]
    [Arguments("DefaultIgnoreCondition = JsonIgnoreCondition.Never")]
    [Arguments("DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull")]
    [Arguments("IncludeFields = false")]
    [Arguments("AllowDuplicateProperties = true")]
    [Arguments("ReferenceHandler = JsonKnownReferenceHandler.Unspecified")]
    [Arguments("Converters = new System.Type[0]")]
    [Arguments("Converters = new[] { typeof(Metano.Interop.ReadOnlyJsArrayJsonConverter<int>) }")]
    [Arguments("MaxDepth = 64")]
    [Arguments("MaxDepth = 0")]
    public async Task MirroredOrDefaultOption_IsNotReported(string options)
    {
        await Assert.That(UnmirroredOf(ContextWith(options))).IsEmpty();
    }

    [Test]
    public async Task MemberConverter_IsReportedAtTheAttribute()
    {
        await AssertSingleWarning(
            """
            public sealed class Upper : JsonConverter<string>
            {
                public override string Read(ref System.Text.Json.Utf8JsonReader reader, Type type, System.Text.Json.JsonSerializerOptions options) => reader.GetString()!.ToUpperInvariant();
                public override void Write(System.Text.Json.Utf8JsonWriter writer, string value, System.Text.Json.JsonSerializerOptions options) => writer.WriteStringValue(value.ToUpperInvariant());
            }

            [Transpile]
            public sealed class Doc
            {
                [JsonConverter(typeof(Upper))]
                public string Title { get; set; } = "";
            }

            [Transpile]
            [JsonSerializable(typeof(Doc))]
            """,
            "'Doc.Title' has [JsonConverter]: the TypeScript context converts it as its type, "
                + "without the custom converter.",
            "JsonConverter(typeof(Upper))"
        );
    }

    [Test]
    public async Task TypeConverter_IsReportedOnAReachedType()
    {
        await AssertSingleWarning(
            """
            [Transpile]
            [JsonConverter(typeof(JsonStringEnumConverter<Mood>))]
            public enum Mood { Calm, Loud }

            [Transpile]
            public sealed record Song(string Title, List<Mood> Moods);

            [Transpile]
            [JsonSerializable(typeof(Song))]
            """,
            "'Mood' has [JsonConverter]: the TypeScript context converts it with its built-in "
                + "descriptor, without the custom converter.",
            "JsonConverter(typeof(JsonStringEnumConverter<Mood>))"
        );
    }

    // The built-in converter over a [StringEnum] writes the member names the
    // descriptor writes (#734), so nothing diverges on the wire.
    [Test]
    [Arguments("JsonStringEnumConverter")]
    [Arguments("JsonStringEnumConverter<Mood>")]
    public async Task BuiltinStringEnumConverterOnAStringEnum_IsNotReported(string converter)
    {
        var diagnostics = UnmirroredOf(
            $$"""
            [Transpile, StringEnum]
            [JsonConverter(typeof({{converter}}))]
            public enum Mood { Calm, Loud }

            [Transpile]
            public sealed record Song(string Title, List<Mood> Moods);

            [Transpile]
            [JsonSerializable(typeof(Song))]
            """
        );

        await Assert.That(diagnostics).IsEmpty();
    }

    [Test]
    public async Task BuiltinStringEnumConverterOnAStringEnumMember_IsNotReported()
    {
        var diagnostics = UnmirroredOf(
            """
            [Transpile, StringEnum]
            public enum Mood { Calm, Loud }

            [Transpile]
            public sealed class Song
            {
                [JsonConverter(typeof(JsonStringEnumConverter))]
                public Mood? Mood { get; set; }
            }

            [Transpile]
            [JsonSerializable(typeof(Song))]
            """
        );

        await Assert.That(diagnostics).IsEmpty();
    }

    [Test]
    [Arguments("[StringEnum]", "", false)]
    [Arguments("[StringEnum]", "[Name(\"calm\")]", true)]
    [Arguments("[StringEnum]", "[Name(\"calm\"), JsonStringEnumMemberName(\"calm\")]", false)]
    [Arguments("", "", true)]
    public async Task ContextStringEnumOption_UsesReachedEnumWireNames(
        string annotation,
        string rename,
        bool warns
    )
    {
        var diagnostics = UnmirroredOf(
            $$"""
            [Transpile] {{annotation}}
            public enum Mood { {{rename}} Calm, Loud }

            [Transpile]
            public sealed record Song(List<Mood?> Moods);

            [Transpile]
            [JsonSourceGenerationOptions(UseStringEnumConverter = true)]
            [JsonSerializable(typeof(Song))]
            """
        );

        await Assert.That(diagnostics.Count).IsEqualTo(warns ? 1 : 0);
    }

    [Test]
    [Arguments("JsonStringEnumConverter")]
    [Arguments("JsonStringEnumConverter<AccountKind>")]
    public async Task BuiltinStringEnumConverterWithMatchingMemberRenames_IsNotReported(
        string converter
    )
    {
        var diagnostics = UnmirroredOf(
            $$"""
            [Transpile, StringEnum]
            [JsonConverter(typeof({{converter}}))]
            public enum AccountKind
            {
                [Name("checking")]
                [JsonStringEnumMemberName("checking")]
                Checking,

                [Name("savings")]
                [JsonStringEnumMemberName("savings")]
                Savings,
            }

            [Transpile]
            public sealed record Account(AccountKind Kind);

            [Transpile]
            [JsonSerializable(typeof(Account))]
            """
        );

        await Assert.That(diagnostics).IsEmpty();
    }

    [Test]
    public async Task ContextConvertersOptionWithBuiltinStringEnumConverter_UsesReachedEnumWireNames()
    {
        var clean = UnmirroredOf(
            """
            [Transpile, StringEnum]
            public enum Mood
            {
                [Name("calm")]
                [JsonStringEnumMemberName("calm")]
                Calm,
                Loud,
            }

            [Transpile]
            public sealed record Song(Mood Mood);

            [Transpile]
            [JsonSourceGenerationOptions(Converters = new[] { typeof(JsonStringEnumConverter) })]
            [JsonSerializable(typeof(Song))]
            """
        );

        var mismatched = UnmirroredOf(
            """
            [Transpile, StringEnum]
            public enum Mood { [Name("calm")] Calm, Loud }

            [Transpile]
            public sealed record Song(Mood Mood);

            [Transpile]
            [JsonSourceGenerationOptions(Converters = new[] { typeof(JsonStringEnumConverter<Mood>) })]
            [JsonSerializable(typeof(Song))]
            """
        );

        await Assert.That(clean).IsEmpty();
        await Assert.That(mismatched.Count).IsEqualTo(1);
    }

    // A numeric enum's descriptor writes numbers, the converter names.
    [Test]
    public async Task BuiltinStringEnumConverterOnANumericEnum_IsStillReported()
    {
        await AssertSingleWarning(
            """
            [Transpile]
            [JsonConverter(typeof(JsonStringEnumConverter))]
            public enum Mood { Calm, Loud }

            [Transpile]
            public sealed record Song(string Title, Mood Mood);

            [Transpile]
            [JsonSerializable(typeof(Song))]
            """,
            "'Mood' has [JsonConverter]: the TypeScript context converts it with its built-in "
                + "descriptor, without the custom converter.",
            "JsonConverter(typeof(JsonStringEnumConverter))"
        );
    }

    // A member renamed on one side only writes different text on each side:
    // [JsonStringEnumMemberName] renames what STJ writes, [Name] what the
    // descriptor writes.
    [Test]
    [Arguments("[JsonStringEnumMemberName(\"calm-x\")]")]
    [Arguments("[Name(\"calm\")]")]
    public async Task BuiltinStringEnumConverterOnARenamedStringEnumMember_IsStillReported(
        string rename
    )
    {
        await AssertSingleWarning(
            $$"""
            [Transpile, StringEnum]
            [JsonConverter(typeof(JsonStringEnumConverter))]
            public enum Mood { {{rename}} Calm, Loud }

            [Transpile]
            public sealed record Song(string Title, Mood Mood);

            [Transpile]
            [JsonSerializable(typeof(Song))]
            """,
            "'Mood' has [JsonConverter]: the TypeScript context converts it with its built-in "
                + "descriptor, without the custom converter.",
            "JsonConverter(typeof(JsonStringEnumConverter))"
        );
    }

    // A subclass can fix a naming policy the descriptor does not apply.
    [Test]
    public async Task StringEnumConverterSubclassOnAStringEnum_IsStillReported()
    {
        await AssertSingleWarning(
            """
            public sealed class CamelMood : JsonStringEnumConverter
            {
                public CamelMood() : base(JsonNamingPolicy.CamelCase) { }
            }

            [Transpile, StringEnum]
            [JsonConverter(typeof(CamelMood))]
            public enum Mood { Calm, Loud }

            [Transpile]
            public sealed record Song(string Title, Mood Mood);

            [Transpile]
            [JsonSerializable(typeof(Song))]
            """,
            "'Mood' has [JsonConverter]: the TypeScript context converts it with its built-in "
                + "descriptor, without the custom converter.",
            "JsonConverter(typeof(CamelMood))"
        );
    }

    // A [Branded] type's descriptor writes the wrapped value, as the
    // converters such types carry do (DECIDED-25).
    [Test]
    public async Task ConverterOnABrandedType_IsNotReported()
    {
        var diagnostics = UnmirroredOf(
            """
            public sealed class TitleConverter : JsonConverter<Title>
            {
                public override Title Read(ref System.Text.Json.Utf8JsonReader reader, Type type, System.Text.Json.JsonSerializerOptions options) => new(reader.GetString()!);
                public override void Write(System.Text.Json.Utf8JsonWriter writer, Title value, System.Text.Json.JsonSerializerOptions options) => writer.WriteStringValue(value.Value);
            }

            [Branded]
            [JsonConverter(typeof(TitleConverter))]
            public readonly record struct Title(string Value);

            [Transpile]
            public sealed record Video(Title Title);

            [Transpile]
            [JsonSerializable(typeof(Video))]
            """
        );

        await Assert.That(diagnostics).IsEmpty();
    }

    [Test]
    public async Task MemberNumberHandling_IsReported()
    {
        await AssertSingleWarning(
            """
            [Transpile]
            public sealed class Stats
            {
                [JsonNumberHandling(JsonNumberHandling.WriteAsString)]
                public int Count { get; set; }
            }

            [Transpile]
            [JsonSerializable(typeof(Stats))]
            """,
            "'Stats.Count' has [JsonNumberHandling]: the TypeScript context applies the "
                + "context's number handling.",
            "JsonNumberHandling(JsonNumberHandling.WriteAsString)"
        );
    }

    [Test]
    public async Task TypeNumberHandling_IsReported()
    {
        await AssertSingleWarning(
            """
            [Transpile]
            [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)]
            public sealed record Stats(int Count);

            [Transpile]
            [JsonSerializable(typeof(Stats))]
            """,
            "'Stats' has [JsonNumberHandling]: the TypeScript context applies the context's "
                + "number handling to its members.",
            "JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)"
        );
    }

    [Test]
    public async Task DisallowedUnmappedMembers_AreReported()
    {
        await AssertSingleWarning(
            """
            [Transpile]
            [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
            public sealed record Strict(int A);

            [Transpile]
            [JsonSerializable(typeof(Strict))]
            """,
            "'Strict' has [JsonUnmappedMemberHandling(Disallow)]: the TypeScript context skips "
                + "unmapped JSON properties.",
            "JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)"
        );
    }

    [Test]
    public async Task PopulateOnAMember_IsReported()
    {
        await AssertSingleWarning(
            """
            [Transpile]
            public sealed class Bag
            {
                [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
                public List<int> Items { get; set; } = [];
            }

            [Transpile]
            [JsonSerializable(typeof(Bag))]
            """,
            "'Bag.Items' has [JsonObjectCreationHandling(Populate)]: the TypeScript context "
                + "replaces the value on read.",
            "JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)"
        );
    }

    [Test]
    public async Task PopulateOnAType_IsReported()
    {
        await AssertSingleWarning(
            """
            [Transpile]
            [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
            public sealed class Bag
            {
                public List<int> Items { get; set; } = [];
            }

            [Transpile]
            [JsonSerializable(typeof(Bag))]
            """,
            "'Bag' has [JsonObjectCreationHandling(Populate)]: the TypeScript context replaces "
                + "the value on read.",
            "JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)"
        );
    }

    [Test]
    public async Task RequiredNullableMember_IsReported()
    {
        await AssertSingleWarning(
            """
            [Transpile]
            public sealed class Req
            {
                [JsonRequired]
                public string? Note { get; set; }

                [JsonRequired]
                public string Name { get; set; } = "";
            }

            [Transpile]
            [JsonSerializable(typeof(Req))]
            """,
            "'Req.Note' has [JsonRequired]: System.Text.Json rejects a payload without it, the "
                + "TypeScript context reads a missing nullable member as null.",
            "JsonRequired"
        );
    }

    // STJ enforces the C# `required` modifier like [JsonRequired]: "JSON
    // deserialization for type 'App.Req' was missing required properties
    // including: 'Name'." A non-nullable one is already required on read.
    [Test]
    public async Task RequiredModifierOnANullableMember_IsReported()
    {
        var diagnostics = UnmirroredOf(
            """
            [Transpile]
            public sealed class Req
            {
                public required string? Name { get; set; }

                public required string Title { get; set; }
            }

            [Transpile]
            [JsonSerializable(typeof(Req))]
            """
        );

        await Assert.That(diagnostics).Count().IsEqualTo(1);

        await Assert
            .That(diagnostics[0].Message)
            .IsEqualTo(
                "'Req.Name' is required: System.Text.Json rejects a payload without it, the "
                    + "TypeScript context reads a missing nullable member as null."
            );

        await Assert.That(SourceTextOf(diagnostics[0])).IsEqualTo("Name");
    }

    /// <summary>
    /// A type that constructs through its overload factories calls the
    /// <c>[JsonConstructor]</c> overload's factory (spec 013 DECIDED-25), so
    /// nothing is unmirrored; a <c>[PlainObject]</c> type has no factories and
    /// builds its literal from the primary constructor's shape.
    /// </summary>
    [Test]
    public async Task JsonConstructorOnAnotherConstructor_IsReportedOnlyWithoutFactories()
    {
        var diagnostics = UnmirroredOf(
            """
            [Transpile]
            public sealed class Pair
            {
                public Pair(int a, int b) { A = a; B = b; }

                [JsonConstructor]
                public Pair(int a) : this(a, 0) { }

                public int A { get; }

                public int B { get; }
            }

            [Transpile]
            [PlainObject]
            public sealed record Plain(int A, int B)
            {
                [JsonConstructor]
                public Plain(int a) : this(a, 0) { }
            }

            [Transpile]
            public sealed class Single
            {
                [JsonConstructor]
                public Single(int a) { A = a; }

                public int A { get; }
            }

            [Transpile]
            [JsonSerializable(typeof(Pair))]
            [JsonSerializable(typeof(Plain))]
            [JsonSerializable(typeof(Single))]
            """
        );

        await Assert.That(diagnostics).Count().IsEqualTo(1);

        await Assert
            .That(diagnostics[0].Message)
            .IsEqualTo(
                "'Plain' has [JsonConstructor] on a constructor the TypeScript context does not "
                    + "call: it constructs the type through its primary constructor."
            );
    }

    // Each member is reported once per context, however many contracts reach
    // it (a generic definition shares its constructions' members).
    [Test]
    public async Task SharedMember_IsReportedOnce()
    {
        var diagnostics = UnmirroredOf(
            """
            [Transpile]
            public class Box<T>
            {
                public T Value { get; set; } = default!;

                [JsonNumberHandling(JsonNumberHandling.WriteAsString)]
                public int Size { get; set; }
            }

            [Transpile]
            public sealed class Shelf
            {
                public Box<string> Words { get; set; } = new();

                public Box<int> Numbers { get; set; } = new();
            }

            [Transpile]
            [JsonSerializable(typeof(Shelf))]
            """
        );

        await Assert.That(diagnostics).Count().IsEqualTo(1);

        await Assert
            .That(diagnostics[0].Message)
            .StartsWith("'Box<T>.Size' has [JsonNumberHandling]");
    }

    // A member System.Text.Json does not serialize carries no wire effect.
    [Test]
    public async Task AttributesOfAnIgnoredMember_AreNotReported()
    {
        var diagnostics = UnmirroredOf(
            """
            [Transpile]
            public sealed class Doc
            {
                [JsonIgnore]
                [JsonNumberHandling(JsonNumberHandling.WriteAsString)]
                public int Hidden { get; set; }

                [JsonNumberHandling(JsonNumberHandling.WriteAsString)]
                internal int Internal { get; set; }

                public int Shown { get; set; }
            }

            [Transpile]
            [JsonSerializable(typeof(Doc))]
            """
        );

        await Assert.That(diagnostics).IsEmpty();
    }

    // Mirrored attributes raise nothing.
    [Test]
    public async Task MirroredAttributes_AreNotReported()
    {
        var diagnostics = UnmirroredOf(
            """
            [Transpile]
            [JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
            [JsonDerivedType(typeof(Leaf), "leaf")]
            public abstract record Node([property: JsonPropertyName("n")] string Name);

            [Transpile]
            public sealed record Leaf(string Name) : Node(Name)
            {
                [JsonPropertyOrder(-1)]
                [JsonRequired]
                public int Weight { get; init; }

                [JsonInclude]
                internal int Rank { get; init; }

                [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
                public int Depth { get; init; }

                [JsonIgnore]
                public byte[] Cache { get; init; } = [];
            }

            [Transpile]
            [JsonSerializable(typeof(Node))]
            """
        );

        await Assert.That(diagnostics).IsEmpty();
    }

    // The warnings are reported once, by the emitting transform: the plans
    // computed for the runtime requirements and the constructed types stay
    // silent.
    [Test]
    public async Task ContextWarnings_AreReportedOnce()
    {
        var diagnostics = UnmirroredOf(
            ContextWith("IncludeFields = true, AllowTrailingCommas = true")
        );

        await Assert
            .That(string.Join(", ", diagnostics.Select(QuotedNameOf)))
            .IsEqualTo("IncludeFields, AllowTrailingCommas");
    }

    private static string ContextWith(string options) =>
        $$"""
            {{Item}}

            [Transpile]
            [JsonSourceGenerationOptions({{options}})]
            [JsonSerializable(typeof(Item))]
            """;

    private static async Task AssertSingleWarning(
        string declarations,
        string message,
        string attributeText
    )
    {
        var diagnostics = UnmirroredOf(declarations);

        await Assert.That(diagnostics).Count().IsEqualTo(1);
        await Assert.That(diagnostics[0].Severity).IsEqualTo(MetanoDiagnosticSeverity.Warning);
        await Assert.That(diagnostics[0].Message).IsEqualTo(message);
        await Assert.That(SourceTextOf(diagnostics[0])).IsEqualTo(attributeText);
    }

    /// <summary>The option or member a message names between its first quotes.</summary>
    private static string QuotedNameOf(MetanoDiagnostic diagnostic) =>
        diagnostic.Message.Split('\'')[1];

    private static string SourceTextOf(MetanoDiagnostic diagnostic)
    {
        var location = diagnostic.Location!;

        return location.SourceTree!.ToString()[location.SourceSpan.Start..location.SourceSpan.End];
    }

    /// <summary>
    /// The <c>MS0037</c> warnings of <paramref name="declarations"/>; any other
    /// diagnostic fails the test, and the context is still emitted.
    /// </summary>
    private static List<MetanoDiagnostic> UnmirroredOf(string declarations)
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            using System;
            using System.Collections.Generic;
            using System.Text.Json;
            using System.Text.Json.Serialization;

            namespace TestApp;

            {{declarations}}

            {{ContextBoilerplate}}
            """
        );

        var unexpected = diagnostics
            .Where(diagnostic => diagnostic.Code != DiagnosticCodes.UnmirroredJsonOption)
            .ToList();

        if (unexpected.Count > 0 || !files.ContainsKey(ContextPath))
            throw new InvalidOperationException(
                "Unexpected diagnostics or no context: "
                    + string.Join("; ", unexpected.Select(diagnostic => diagnostic.Format()))
            );

        return diagnostics
            .Where(diagnostic => diagnostic.Code == DiagnosticCodes.UnmirroredJsonOption)
            .ToList();
    }
}
