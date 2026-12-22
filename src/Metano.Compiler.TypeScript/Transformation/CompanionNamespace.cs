using Metano.Compiler.TypeScript.AST;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.TypeScript.Transformation;

/// <summary>
/// The companion namespace of the nested types one owner does not declare at module
/// level, which TS declaration merging reads as <c>Owner.Inner</c>. The owner's static
/// initializers and module variables read its enums as the module loads, so the enums go
/// first: in a namespace of their own ahead of the owner's declarations, unless a class
/// or function of the owner precludes it (TS2434), and otherwise ahead of the other
/// members (#783, FR-123). An owner emitted as a class hoists its enums instead
/// (<see cref="NestedTypeHoisting"/>).
/// </summary>
/// <param name="name">The owner's TypeScript name.</param>
/// <param name="exported">Whether the owner is exported, a modifier the namespaces it
/// merges with share (TS2395).</param>
internal sealed class CompanionNamespace(string name, bool exported)
{
    private readonly List<TsTopLevel> _enums = [];

    private readonly List<TsTopLevel> _others = [];

    /// <summary>The list the declarations of <paramref name="nestedType"/> go to.</summary>
    public List<TsTopLevel> SinkFor(INamedTypeSymbol nestedType) =>
        nestedType.TypeKind is TypeKind.Enum ? _enums : _others;

    /// <summary>
    /// The function and variable names the namespace declares more than once, which
    /// TypeScript rejects: nested containerless classes declare their members in it,
    /// under their own names and with no dispatcher.
    /// </summary>
    public IEnumerable<string> RepeatedValueNames() =>
        _others
            .Select(member =>
                member switch
                {
                    TsFunction function => function.Name,
                    TsTopLevelStatement { Inner: TsVariableDeclaration variable } => variable.Name,
                    _ => null,
                }
            )
            .OfType<string>()
            .GroupBy(declared => declared, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key);

    /// <summary>
    /// Adds the namespace to <paramref name="statements"/>, where the owner's own
    /// declarations start at <paramref name="ownerStart"/>.
    /// </summary>
    public void PlaceAround(List<TsTopLevel> statements, int ownerStart)
    {
        if (DeclaresMergeTarget(statements.Skip(ownerStart)))
        {
            Append(statements, [.. _enums, .. _others]);

            return;
        }

        Append(statements, _others);

        if (_enums.Count > 0)
            statements.Insert(ownerStart, NamespaceOf(_enums));
    }

    private void Append(List<TsTopLevel> statements, IReadOnlyList<TsTopLevel> members)
    {
        if (members.Count > 0)
            statements.Add(NamespaceOf(members));
    }

    private TsNamespaceDeclaration NamespaceOf(IReadOnlyList<TsTopLevel> members) =>
        new(name, Functions: [], Exported: exported, Members: members);

    /// <summary>
    /// Whether <paramref name="declarations"/> hold a class or function the namespace
    /// merges with, and so has to follow.
    /// </summary>
    private bool DeclaresMergeTarget(IEnumerable<TsTopLevel> declarations) =>
        declarations.Any(declaration =>
            declaration switch
            {
                TsClass type => type.Name == name,
                TsFunction function => function.Name == name,
                _ => false,
            }
        );
}
