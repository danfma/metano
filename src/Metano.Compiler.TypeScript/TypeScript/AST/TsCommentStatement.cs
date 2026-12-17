namespace Metano.Compiler.TypeScript.AST;

/// <summary>
/// A comment on its own line(s) in a statement list: the trivia of a C# block that holds
/// no statement (#815). A node rather than a slot on a statement, as such a block has no
/// statement to carry it.
/// </summary>
/// <param name="Lines">The lines of the comment, delimiters included.</param>
public sealed record TsCommentStatement(IReadOnlyList<string> Lines) : TsStatement;
