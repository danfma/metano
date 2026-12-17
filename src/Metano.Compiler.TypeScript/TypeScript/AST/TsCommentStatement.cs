namespace Metano.Compiler.TypeScript.AST;

/// <summary>
/// A comment on its own line(s) in a statement list: the trivia of a C# block that holds
/// no statement (#815). A node rather than a slot on a statement, as such a block has no
/// statement to carry it.
/// </summary>
/// <param name="Text">The comment, delimiters included, its lines separated by <c>\n</c>.</param>
public sealed record TsCommentStatement(string Text) : TsStatement;
