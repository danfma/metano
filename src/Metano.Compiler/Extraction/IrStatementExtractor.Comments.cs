using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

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
    private List<IrStatement> ExtractBlockStatementsOrComments(BlockSyntax block)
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
                .Select(trivia => new IrCommentStatement(LinesOf(trivia))),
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
    /// The lines of the comment as written, delimiters included. The continuation lines
    /// lose the indentation they share with the comment's position, up to its column, so
    /// a target can indent the whole comment again without flattening its layout. Lines
    /// end where C# ends them: a form feed stays inside its <c>//</c> comment.
    /// </summary>
    private static IReadOnlyList<string> LinesOf(SyntaxTrivia trivia)
    {
        var lines = SourceText
            .From(trivia.ToFullString().TrimEnd())
            .Lines.Select(line => line.ToString())
            .ToList();

        var firstLineColumn = trivia
            .SyntaxTree!.GetLineSpan(trivia.FullSpan)
            .StartLinePosition.Character;

        var sharedIndentation = lines
            .Skip(1)
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .Select(IndentationOf)
            .Append(firstLineColumn)
            .Min();

        return
        [
            lines[0],
            .. lines.Skip(1).Select(line => line[Math.Min(sharedIndentation, line.Length)..]),
        ];
    }

    private static int IndentationOf(string line) => line.TakeWhile(char.IsWhiteSpace).Count();
}
