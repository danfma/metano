namespace Metano.Compiler.TypeScript.AST;

/// <summary>
/// A property of an object literal. A <paramref name="Getter"/> prints as
/// <c>get Key() { return Value; }</c>: its value is read when the property is, not when the
/// literal is built.
/// </summary>
public sealed record TsObjectProperty(
    string Key,
    TsExpression Value,
    bool Shorthand = false,
    bool Getter = false
);
