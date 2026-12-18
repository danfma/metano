using System.Text.Json;
using System.Text.Json.Serialization;
using Metano.Compiler.Diagnostics;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.TypeScript.Transformation.Json;

/// <summary>
/// The <c>MS0037</c> warnings of a context's <c>[JsonSourceGenerationOptions]</c>
/// (spec 009 FR-046): one per named option the generated context does not
/// mirror and that is set to a value other than System.Text.Json's default,
/// which is the same under <c>JsonSerializerDefaults.General</c> and
/// <c>Web</c> for each of them (research R8). Every named option of the
/// attribute on .NET 10 is classified here or mirrored by
/// <see cref="JsonOptionsReader"/>:
/// <list type="bullet">
///   <item>mirrored: <c>PropertyNamingPolicy</c>, <c>PropertyNameCaseInsensitive</c>,
///     <c>AllowOutOfOrderMetadataProperties</c>, the
///     <c>AllowReadingFromString</c> flag of <c>NumberHandling</c> and
///     <c>DefaultIgnoreCondition = WhenWritingNull</c> (see
///     <see cref="JsonPropertyCollector"/>);</item>
///   <item>mirrored in the text <c>serializeText</c> writes (FR-050):
///     <c>WriteIndented</c>, <c>IndentCharacter</c>, <c>IndentSize</c> and
///     <c>NewLine</c>, reported only for a value System.Text.Json rejects;</item>
///   <item>never reported, because they do not change the JSON value:
///     <c>DefaultBufferSize</c> and <c>GenerationMode</c>;</item>
///   <item>reported: every other option (<see cref="UnmirroredDefaults"/>),
///     <c>Converters</c> when it lists a converter other than
///     <c>ReadOnlyJsArrayJsonConverter&lt;T&gt;</c>, and each other
///     <c>NumberHandling</c> flag.</item>
/// </list>
/// </summary>
internal static class JsonUnmirroredContextOptions
{
    private const string ConvertersOption = "Converters";

    private const string MaxDepthOption = "MaxDepth";

    /// <summary>
    /// The depth limit the runtime enforces (DECIDED-20 b); <c>0</c> means
    /// the same default in System.Text.Json.
    /// </summary>
    private const int MirroredMaxDepth = 64;

    /// <summary>
    /// The unmirrored options with a single value each, and System.Text.Json's
    /// default for it: setting the default changes nothing and is not
    /// reported.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, object> UnmirroredDefaults = new Dictionary<
        string,
        object
    >
    {
        ["IgnoreReadOnlyProperties"] = false,
        ["IgnoreReadOnlyFields"] = false,
        ["IncludeFields"] = false,
        ["UseStringEnumConverter"] = false,
        ["ReferenceHandler"] = (int)JsonKnownReferenceHandler.Unspecified,
        ["DictionaryKeyPolicy"] = (int)JsonKnownNamingPolicy.Unspecified,
        ["ReadCommentHandling"] = (int)JsonCommentHandling.Disallow,
        ["AllowTrailingCommas"] = false,
        ["AllowDuplicateProperties"] = true,
        ["UnmappedMemberHandling"] = (int)JsonUnmappedMemberHandling.Skip,
        ["UnknownTypeHandling"] = (int)JsonUnknownTypeHandling.JsonElement,
        ["PreferredObjectCreationHandling"] = (int)JsonObjectCreationHandling.Replace,
        ["RespectNullableAnnotations"] = false,
        ["RespectRequiredConstructorParameters"] = false,
    };

    /// <summary>The warnings of <paramref name="contextType"/>'s options, in argument order.</summary>
    public static IEnumerable<MetanoDiagnostic> WarningsOf(
        INamedTypeSymbol contextType,
        bool mirrorsStringEnums
    )
    {
        var attribute = JsonSerializationAttributes.Find(
            contextType,
            JsonSerializationAttributes.SourceGenerationOptions
        );

        if (attribute is null)
            return [];

        return attribute
            .NamedArguments.Where(argument =>
                argument.Key != "UseStringEnumConverter" || !mirrorsStringEnums
            )
            .SelectMany(argument =>
                WarningsOf(contextType, attribute, argument, mirrorsStringEnums)
            );
    }

    /// <summary>One warning per unmirrored setting of one named argument.</summary>
    private static IEnumerable<MetanoDiagnostic> WarningsOf(
        INamedTypeSymbol contextType,
        AttributeData attribute,
        KeyValuePair<string, TypedConstant> argument,
        bool mirrorsStringEnums
    ) =>
        UnmirroredSettingsOf(argument.Key, argument.Value, mirrorsStringEnums)
            .Select(setting =>
                UnmirroredJsonWarning.Create(
                    Message(setting),
                    UnmirroredJsonWarning.At(contextType, attribute, argument.Key)
                )
            );

    /// <summary>
    /// The names under which one named argument is reported: the option
    /// itself, or one <c>NumberHandling.&lt;flag&gt;</c> per unmirrored flag.
    /// </summary>
    private static IEnumerable<string> UnmirroredSettingsOf(
        string option,
        TypedConstant value,
        bool mirrorsStringEnums
    ) =>
        option switch
        {
            JsonOptionNames.NumberHandling => UnmirroredNumberHandlingFlagsOf(value),
            ConvertersOption => value.Values.All(converter =>
                IsMirroredConverter(converter, mirrorsStringEnums)
            )
                ? []
                : [option],
            MaxDepthOption => value.Value is 0 or MirroredMaxDepth ? [] : [option],
            JsonOptionNames.DefaultIgnoreCondition => IsMirroredIgnoreCondition(value)
                ? []
                : [option],
            JsonOptionNames.IndentCharacter => value.Value is char character
            && JsonContextWriteOptions.IsValidIndentCharacter(character)
                ? []
                : [option],
            JsonOptionNames.IndentSize => value.Value is int size
            && JsonContextWriteOptions.IsValidIndentSize(size)
                ? []
                : [option],
            JsonOptionNames.NewLine => JsonContextWriteOptions.IsValidNewLine(value.Value as string)
                ? []
                : [option],
            _ when IsNonDefaultUnmirrored(option, value) => [option],
            _ => [],
        };

    /// <summary>
    /// <c>Metano.Interop.ReadOnlyJsArrayJsonConverter&lt;T&gt;</c>, which NativeAOT
    /// apps register per value-type element (spec 011 FR-056a), writes what the
    /// TypeScript <c>array</c> descriptor writes, and built-in
    /// <c>JsonStringEnumConverter</c> entries whose target enums emit matching
    /// <c>[StringEnum]</c> wire names.
    /// </summary>
    private static bool IsMirroredConverter(TypedConstant converter, bool mirrorsStringEnums) =>
        (
            converter.Value
                is INamedTypeSymbol { Name: "ReadOnlyJsArrayJsonConverter", Arity: 1 } type
            && type.ContainingNamespace?.ToDisplayString() == "Metano.Interop"
        ) || BuiltinStringEnumConverter.MatchesContextConverter(converter, mirrorsStringEnums);

    /// <summary>
    /// <c>Never</c> (the default) and <c>WhenWritingNull</c> (the generated
    /// context omits a <c>null</c> member on write) are mirrored.
    /// </summary>
    private static bool IsMirroredIgnoreCondition(TypedConstant value) =>
        value.Value is (int)JsonIgnoreCondition.Never or (int)JsonIgnoreCondition.WhenWritingNull;

    /// <summary>
    /// Whether <paramref name="option"/> is an unmirrored single-valued option
    /// set to a value other than System.Text.Json's default.
    /// </summary>
    private static bool IsNonDefaultUnmirrored(string option, TypedConstant value) =>
        UnmirroredDefaults.TryGetValue(option, out var defaultValue)
        && !Equals(value.Value, defaultValue);

    /// <summary>
    /// The <c>NumberHandling</c> flags other than the mirrored
    /// <c>AllowReadingFromString</c> (FR-048): <c>WriteAsString</c> writes
    /// numbers as JSON strings and <c>AllowNamedFloatingPointLiterals</c>
    /// reads and writes <c>"NaN"</c> / <c>"Infinity"</c> (measured in S2b).
    /// </summary>
    private static IEnumerable<string> UnmirroredNumberHandlingFlagsOf(TypedConstant value)
    {
        var handling = (JsonNumberHandling)(value.Value as int? ?? 0);

        return Enum.GetValues<JsonNumberHandling>()
            .Where(flag => flag != JsonNumberHandling.Strict)
            .Where(flag => flag != JsonNumberHandling.AllowReadingFromString)
            .Where(flag => handling.HasFlag(flag))
            .Select(flag => $"{JsonOptionNames.NumberHandling}.{flag}");
    }

    private static string Message(string setting) =>
        $"'{setting}' changes the JSON wire format, but the generated TypeScript context does "
        + "not mirror it.";
}
