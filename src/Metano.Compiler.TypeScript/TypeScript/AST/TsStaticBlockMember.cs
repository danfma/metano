namespace Metano.Compiler.TypeScript.AST;

/// <summary>
/// A TypeScript ES2022 class <c>static { ... }</c> initialization block, printed
/// ahead of static fields when the file has static field initializers that read
/// the class's descriptor or runtime type registration.
/// </summary>
public sealed record TsStaticBlockMember(IReadOnlyList<TsStatement> Body) : TsClassMember;
