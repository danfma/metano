using System.Xml;

namespace Metano.Compiler;

/// <summary>Parses the repeatable --property flags shared by the language CLIs.</summary>
public static class MsBuildPropertyParser
{
    public static string[] NormalizeArguments(string[] arguments)
    {
        var remaining = new List<string>();
        var properties = new List<string>();

        for (var index = 0; index < arguments.Length; index++)
        {
            if (arguments[index] == "--property" && index + 1 < arguments.Length)
                properties.Add(arguments[++index]);
            else if (arguments[index].StartsWith("--property=", StringComparison.Ordinal))
                properties.Add(arguments[index][11..]);
            else
                remaining.Add(arguments[index]);
        }

        if (properties.Count > 0)
        {
            remaining.Add("--property");
            remaining.Add(System.Text.Json.JsonSerializer.Serialize(properties));
        }

        return remaining.ToArray();
    }

    public static IReadOnlyDictionary<string, string> ParseCliValue(string? value) =>
        Parse(value is null ? [] : System.Text.Json.JsonSerializer.Deserialize<string[]>(value));

    public static IReadOnlyDictionary<string, string> Parse(IEnumerable<string>? properties)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var property in properties ?? [])
        {
            var separator = property.IndexOf('=');

            if (separator < 1)
                throw new FormatException($"Invalid --property '{property}': expected Name=Value.");

            var name = property[..separator];

            try
            {
                XmlConvert.VerifyNCName(name);
            }
            catch (XmlException error)
            {
                throw new FormatException($"Invalid MSBuild property name '{name}'.", error);
            }

            result[name] = property[(separator + 1)..];
        }

        return result;
    }
}
