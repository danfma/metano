using System.Globalization;
using System.Text.RegularExpressions;

namespace Metano.Compiler.TypeScript;

/// <summary>
/// The deferred spelling of a name a module binds by import and only knows the local
/// name of once it is finished: a <c>metano-runtime</c> helper, a fast path imported
/// from another package (<see cref="AST.TsPackageFunctionReference"/>), and the marker
/// characters of user text themselves (<see cref="Verbatim"/>). Fragment bakers
/// (<c>IrToTsStatementBridge.WrapLoop</c> headers and
/// <see cref="Printer.PrintExpressionFragment"/>) stringify before the import collector
/// has decided the aliases, so every such name carries private-use markers, and the
/// final <see cref="Printer.Print"/> pass resolves each to the file's alias
/// (issue #484) or back to the plain name.
/// </summary>
internal static partial class DeferredNames
{
    /// <summary>Opens a deferred name; private-use.</summary>
    internal const char Open = '\uE000';

    /// <summary>Closes a deferred name; private-use.</summary>
    internal const char Close = '\uE001';

    /// <summary>Ends the name in a key that also carries its module; private-use.</summary>
    private const char ModuleSeparator = '\uE002';

    /// <summary>The deferred form of <paramref name="name"/> for fragment output.</summary>
    internal static string Wrap(string name) => $"{Open}{name}{Close}";

    /// <summary>
    /// The key of a name whose module matters (<see cref="Wrap"/>, <see cref="Resolve"/>):
    /// two packages may export <paramref name="name"/>.
    /// </summary>
    private static string KeyOf(string name, string module) => $"{name}{ModuleSeparator}{module}";

    /// <summary>
    /// What the deferred name and the file's alias table know a package function by: two
    /// packages may export the same name, and each has its own local binding.
    /// </summary>
    internal static string KeyOf(AST.TsPackageFunctionReference function) =>
        KeyOf(function.Name, function.Origin.ModuleSpecifier);

    /// <summary>
    /// <paramref name="text"/> with every deferred name left out: what the module spells
    /// itself, whatever its deferred names resolve to.
    /// </summary>
    internal static string WithoutDeferredNames(string text) => DeferredName().Replace(text, " ");

    /// <summary>Whether <paramref name="c"/> is a character this class marks names with.</summary>
    internal static bool IsMarker(char c) => c is Open or Close or ModuleSeparator;

    /// <summary>
    /// <paramref name="text"/>, user text copied into the output as it is (a template,
    /// <c>Js.Code</c>, a comment, JSX), with each marker character deferred, so
    /// <see cref="Resolve"/> writes it back instead of reading it as a mark. An escape
    /// would not do: it changes the value in <c>String.raw</c>, a regular expression or
    /// a comment.
    /// </summary>
    internal static string Verbatim(string text) =>
        text.Any(IsMarker)
            ? string.Concat(text.Select(c => IsMarker(c) ? DeferredMarker(c) : c.ToString()))
            : text;

    /// <summary>
    /// A marker character of user text: a deferred key with an empty name and the code
    /// in decimal, digits only, so no name a module binds can match inside it.
    /// </summary>
    private static string DeferredMarker(char marker) =>
        Wrap(KeyOf(string.Empty, ((int)marker).ToString(CultureInfo.InvariantCulture)));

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
            builder.Append(aliases?.GetValueOrDefault(key) ?? PlainTextOf(key));
            rest = rest[(end + 1)..];
        }

        return builder.ToString();
    }

    private static string PlainTextOf(string key)
    {
        var separator = key.IndexOf(ModuleSeparator);

        return separator switch
        {
            < 0 => key,
            0 => MarkerOf(key.AsSpan(1)) ?? Wrap(key),
            _ => key[..separator],
        };
    }

    /// <summary>The marker character <paramref name="code"/> names; <c>null</c> when none.</summary>
    private static string? MarkerOf(ReadOnlySpan<char> code) =>
        int.TryParse(code, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
        && value <= char.MaxValue
        && IsMarker((char)value)
            ? ((char)value).ToString()
            : null;

    [GeneratedRegex("\uE000[^\uE001]*\uE001")]
    private static partial Regex DeferredName();
}
