namespace Metano.Compiler.TypeScript.AST;

/// <summary>
/// A reference to a fast path of a module function another package exports (spec 013
/// FR-032). The name follows the producer's parameter names, so nothing in the consumer
/// chose it and anything there may already take it. The local name is therefore decided on
/// the finished module: the printer emits the reference deferred
/// (<see cref="DeferredNames"/>), and <c>ImportCollector</c> binds the import under
/// <see cref="Name"/>, or under an alias where the module already spells that name.
/// </summary>
/// <param name="Name">The exported name of the fast path.</param>
/// <param name="Origin">The package and barrel that export it.</param>
public sealed record TsPackageFunctionReference(string Name, TsTypeOrigin Origin) : TsExpression;
