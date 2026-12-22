using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Metano.Compiler.Caching;

/// <summary>
/// The compilation options that change what the same sources mean, as text for a cache
/// key: overflow checking, the nullable context, the language version and the
/// preprocessor symbols.
/// </summary>
internal static class CompilationOptionsText
{
    public static string Of(Compilation compilation)
    {
        var parseOptions = compilation
            .SyntaxTrees.Select(tree => tree.Options)
            .OfType<CSharpParseOptions>()
            .Select(options =>
                $"{options.LanguageVersion}:{string.Join(",", options.PreprocessorSymbolNames.Order(StringComparer.Ordinal))}"
            )
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);

        var overflow = compilation.Options is CSharpCompilationOptions { CheckOverflow: true };

        return $"overflow={overflow};nullable={compilation.Options.NullableContextOptions};"
            + $"parse={string.Join("|", parseOptions)}";
    }
}
