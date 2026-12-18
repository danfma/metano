using System.Text.Json;
using System.Text.Json.Serialization;

namespace Metano.Packaging.Dependencies;

/// <summary>Persists a <see cref="VersionSpecifier"/> as its string.</summary>
internal sealed class VersionSpecifierJsonConverter : JsonConverter<VersionSpecifier>
{
    public override VersionSpecifier Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options
    ) => VersionSpecifier.From(reader.GetString()!);

    public override void Write(
        Utf8JsonWriter writer,
        VersionSpecifier value,
        JsonSerializerOptions options
    ) => writer.WriteStringValue(value.Value);
}
