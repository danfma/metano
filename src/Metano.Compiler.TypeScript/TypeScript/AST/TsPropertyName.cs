using System.Text.RegularExpressions;

namespace Metano.Compiler.TypeScript.AST;

/// <summary>Formats a literal property name for AST nodes that also accept computed
/// name tokens. Quoting shares the printer's JavaScript string-literal escaping.</summary>
public static partial class TsPropertyName
{
    public static string Literal(string name)
    {
        if (IdentifierName().IsMatch(name))
            return name;

        var writer = new IndentedStringBuilder();

        writer.WriteQuoted(name);

        return writer.GetRawString();
    }

    [GeneratedRegex(@"\A[$_\p{L}][$_\p{L}\p{Nd}\p{Mn}\p{Mc}\p{Pc}\u200c\u200d]*\z")]
    private static partial Regex IdentifierName();
}
