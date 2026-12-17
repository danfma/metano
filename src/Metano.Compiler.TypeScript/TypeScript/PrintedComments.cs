using System.Text.RegularExpressions;

namespace Metano.Compiler.TypeScript;

/// <summary>
/// The comments of printed TypeScript, for a scan of the text that must not take a comment's
/// words for code (#815). Only a comment on lines of its own is recognized, which is how the
/// printer writes one: it never starts a line inside a string literal it prints.
/// </summary>
internal static partial class PrintedComments
{
    /// <summary><paramref name="code"/> without the comments that start their own line.</summary>
    internal static string RemoveFrom(string code) => OwnLineComment().Replace(code, "");

    [GeneratedRegex(@"^[ \t]*(?://[^\n]*|/\*[\s\S]*?\*/)", RegexOptions.Multiline)]
    private static partial Regex OwnLineComment();
}
