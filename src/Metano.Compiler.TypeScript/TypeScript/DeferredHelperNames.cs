using System.Text.RegularExpressions;

namespace Metano.Compiler.TypeScript;

/// <summary>
/// The deferred spelling of a runtime helper reference, and of a fast path imported from
/// another package (<see cref="AST.TsPackageFunctionReference"/>). Wrapping exists only
/// because the fragment bakers (<c>IrToTsStatementBridge.WrapLoop</c> headers
/// and <see cref="Printer.PrintExpressionFragment"/>) stringify before the
/// import collector has decided a module's helper aliases — every wrap
/// carries the plain name inside private-use markers the printer never
/// otherwise emits, and the final <see cref="Printer.Print"/> pass resolves
/// each one to the file's alias (issue #484) or back to the plain name.
/// </summary>
internal static partial class DeferredHelperNames
{
    /// <summary>Opens a deferred helper name; private-use, never in emitted source.</summary>
    internal const char Open = '';

    /// <summary>Closes a deferred helper name; private-use, never in emitted source.</summary>
    internal const char Close = '';

    /// <summary>Ends the name in a key that also carries its module; private-use.</summary>
    private const char ModuleSeparator = '';

    /// <summary>The deferred form of <paramref name="name"/> for fragment output.</summary>
    internal static string Wrap(string name) => $"{Open}{name}{Close}";

    /// <summary>
    /// The key of a name whose module matters (<see cref="Wrap"/>, <see cref="Resolve"/>):
    /// two packages may export <paramref name="name"/>.
    /// </summary>
    internal static string KeyOf(string name, string module) => $"{name}{ModuleSeparator}{module}";

    /// <summary>
    /// <paramref name="text"/> with every deferred name left out: what the module spells
    /// itself, whatever its deferred names resolve to.
    /// </summary>
    internal static string WithoutDeferredNames(string text) => DeferredName().Replace(text, " ");

    /// <summary>
    /// <paramref name="text"/> without the marker characters, for source text copied into
    /// the output (a comment), which must not open or close a deferred name.
    /// </summary>
    internal static string RemoveMarkers(string text) =>
        text.Replace(Open.ToString(), "")
            .Replace(Close.ToString(), "")
            .Replace(ModuleSeparator.ToString(), "");

    /// <summary>Whether <paramref name="c"/> is a character this class marks names with.</summary>
    internal static bool IsMarker(char c) => c is Open or Close or ModuleSeparator;

    /// <summary>
    /// <paramref name="text"/>, the opaque text of a template or of <c>Js.Code</c>, with each
    /// marker character as the escape a JS string reads back as that character.
    /// </summary>
    internal static string EscapeMarkers(string text) =>
        EscapeMarkers(text, IndentedStringBuilder.UnicodeEscape);

    /// <summary>
    /// <paramref name="text"/> with each marker character as <paramref name="escape"/>
    /// spells it.
    /// </summary>
    internal static string EscapeMarkers(string text, Func<char, string> escape) =>
        text.Any(IsMarker)
            ? string.Concat(text.Select(c => IsMarker(c) ? escape(c) : c.ToString()))
            : text;

    /// <summary>
    /// Replaces every wrapped name in <paramref name="text"/> with the
    /// file's alias, or the plain name when the module has no alias for it.
    /// </summary>
    internal static string Resolve(string text, IReadOnlyDictionary<string, string>? aliases)
    {
        if (!text.Contains(Open))
            return text;

        var builder = new System.Text.StringBuilder(text.Length);
        var rest = text.AsSpan();

        while (true)
        {
            var start = rest.IndexOf(Open);

            if (start < 0)
            {
                builder.Append(rest);
                break;
            }

            builder.Append(rest[..start]);
            rest = rest[(start + 1)..];
            var end = rest.IndexOf(Close);

            if (end < 0)
            {
                // Unpaired open marker: nothing to resolve, keep the text.
                builder.Append(Open);
                builder.Append(rest);
                break;
            }

            var key = rest[..end].ToString();
            builder.Append(aliases?.GetValueOrDefault(key) ?? NameOf(key));
            rest = rest[(end + 1)..];
        }

        return builder.ToString();
    }

    private static string NameOf(string key)
    {
        var separator = key.IndexOf(ModuleSeparator);

        return separator < 0 ? key : key[..separator];
    }

    [GeneratedRegex("\uE000[^\uE001]*\uE001")]
    private static partial Regex DeferredName();
}
