using System.Globalization;

namespace Metano.Compiler.Mappings;

/// <summary>
/// Parses the <c>$T&lt;n&gt;</c> type-argument and <c>$&lt;n&gt;</c> value-argument
/// placeholders of a declarative mapping template so both the frontend reference
/// validator and the TypeScript template printer agree on which indices a template
/// embeds.
/// </summary>
public static class TemplatePlaceholders
{
    /// <summary>The indices of the <c>$TN</c> type-argument placeholders in <paramref name="template"/>.</summary>
    public static IReadOnlySet<int> TypeArgumentIndicesIn(string template) =>
        IndicesIn(template, matchTypeArgument: true);

    /// <summary>The indices of the <c>$N</c> value-argument placeholders in <paramref name="template"/>.</summary>
    public static IReadOnlySet<int> ArgumentIndicesIn(string template) =>
        IndicesIn(template, matchTypeArgument: false);

    private static HashSet<int> IndicesIn(string template, bool matchTypeArgument)
    {
        var indices = new HashSet<int>();

        for (
            var dollar = template.IndexOf('$');
            dollar >= 0;
            dollar = template.IndexOf('$', dollar + 1)
        )
        {
            var rest = template.AsSpan(dollar);

            if (matchTypeArgument)
            {
                if (rest is ['$', 'T', var digit, ..] && char.IsAsciiDigit(digit))
                    AddNumber(indices, rest[2..]);

                continue;
            }

            if (rest is ['$', var first, ..] && char.IsAsciiDigit(first))
                AddNumber(indices, rest[1..]);
        }

        return indices;
    }

    private static void AddNumber(HashSet<int> indices, ReadOnlySpan<char> digits)
    {
        var digitCount = digits.IndexOfAnyExceptInRange('0', '9');
        var length = digitCount < 0 ? digits.Length : digitCount;

        if (int.TryParse(digits[..length], CultureInfo.InvariantCulture, out var index))
            indices.Add(index);
    }
}
