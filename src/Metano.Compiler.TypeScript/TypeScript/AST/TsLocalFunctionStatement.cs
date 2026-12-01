namespace Metano.Compiler.TypeScript.AST;

/// <summary>A nested hoisted declaration, or a lexical-this arrow binding.</summary>
public sealed record TsLocalFunctionStatement(TsFunction Function, bool LexicalThis = false)
    : TsStatement;
