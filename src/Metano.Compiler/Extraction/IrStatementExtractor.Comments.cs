using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Extraction;

/// <summary>
/// Keeps the comments of a block that extracts to no statement (#815): they are what tells
/// the reader why it is empty. For a target that sets
/// <see cref="IrExtractionContext.KeepsEmptyBlockComments"/>.
/// </summary>
public sealed partial class IrStatementExtractor
{
    /// <summary>
    /// The statements of <paramref name="block"/>; for one with none, its comments.
    /// </summary>
    private List<IrStatement> ExtractBlockStatements(BlockSyntax block)
    {
        var statements = ExtractStatementSequence(block.Statements);

        return statements.Count == 0 && _context.KeepsEmptyBlockComments
            ? CommentsOf(block)
            : statements;
    }

    /// <summary>
    /// The comments between the braces of <paramref name="block"/>, in source order.
    /// Preprocessor directives and the text they disable are not comments.
    /// </summary>
    private static List<IrStatement> CommentsOf(BlockSyntax block) =>
        [
            .. block
                .DescendantTrivia()
                .Where(trivia => IsBetweenBraces(trivia, block) && IsComment(trivia))
                .Select(trivia => new IrCommentStatement(TextOf(trivia))),
        ];

    private static bool IsBetweenBraces(SyntaxTrivia trivia, BlockSyntax block) =>
        trivia.SpanStart >= block.OpenBraceToken.Span.End
        && trivia.Span.End <= block.CloseBraceToken.SpanStart;

    private static bool IsComment(SyntaxTrivia trivia) =>
        trivia.Kind()
            is SyntaxKind.SingleLineCommentTrivia
                or SyntaxKind.MultiLineCommentTrivia
                or SyntaxKind.SingleLineDocumentationCommentTrivia
                or SyntaxKind.MultiLineDocumentationCommentTrivia;

    /// <summary>
    /// The comment as written, delimiters included. The continuation lines of a
    /// multi-line one lose the indentation of its first line, so a target can indent
    /// the whole comment again.
    /// </summary>
    private static string TextOf(SyntaxTrivia trivia)
    {
        var column = trivia.SyntaxTree!.GetLineSpan(trivia.FullSpan).StartLinePosition.Character;

        var lines = trivia.ToFullString().TrimEnd().ReplaceLineEndings("\n").Split('\n');

        return string.Join(
            "\n",
            lines.Select((line, index) => index == 0 ? line : Outdented(line, column))
        );
    }

    /// <summary><paramref name="line"/> without up to <paramref name="width"/> leading blanks.</summary>
    private static string Outdented(string line, int width) =>
        line[line.Take(width).TakeWhile(char.IsWhiteSpace).Count()..];
}
