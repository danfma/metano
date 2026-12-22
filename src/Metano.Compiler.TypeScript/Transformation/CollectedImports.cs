using Metano.Compiler.TypeScript.AST;

namespace Metano.Compiler.TypeScript.Transformation;

/// <summary>
/// What one <see cref="ImportCollector.Collect"/> pass produced for a module:
/// the merged import lines, and the <c>metano-runtime</c> helper aliases the
/// file must print its helper calls through, along with those of the fast paths of
/// other packages — empty when no name collided with a user binding or import
/// (issue #484, #961).
/// </summary>
/// <param name="Imports">The merged, alias-stamped import lines.</param>
/// <param name="RuntimeHelperAliases">
/// Deferred name → the local alias: a runtime helper's <c>$rt</c>, a package fast path's <c>$pkg</c>.
/// </param>
internal sealed record CollectedImports(
    IReadOnlyList<TsImport> Imports,
    IReadOnlyDictionary<string, string> RuntimeHelperAliases
);
