using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// The names the bodies of the file being emitted bind for themselves: every
/// parameter, local, pattern or <c>out</c> variable, <c>foreach</c> and
/// <c>catch</c> variable and local function of its types. A name imported from
/// another package is shadowed inside the scope of a binding that shares it, so
/// a call there would bind to the local (#961). Read from the syntax, before any
/// body is lowered, and for the whole file: conservative, since a name bound in
/// one member is avoided in all of them.
/// </summary>
internal static class FileLocalBindings
{
    /// <summary>
    /// <see cref="AsyncLocal{T}"/> keeps the slot per execution context, like the
    /// other per-file scopes of the transform.
    /// </summary>
    private static readonly AsyncLocal<IReadOnlySet<string>?> _fileScope = new();

    internal static IReadOnlySet<string>? FileScope
    {
        get => _fileScope.Value;
        set => _fileScope.Value = value;
    }

    /// <summary>
    /// Whether a binding of the file being emitted may take
    /// <paramref name="importedName"/>. The trailing <see cref="TsFreeName.Mark"/>s
    /// are ignored: a parameter that shadows a called function is emitted with that
    /// suffix, the one a fast path renamed by its barrel also ends in.
    /// </summary>
    public static bool Shadow(string importedName) =>
        FileScope?.Contains(importedName.TrimEnd(TsFreeName.Mark[0])) is true;

    /// <summary>The names <paramref name="types"/> and their nested types bind in their bodies.</summary>
    public static IReadOnlySet<string> Of(IEnumerable<INamedTypeSymbol> types) =>
        types
            .SelectMany(type => type.DeclaringSyntaxReferences)
            .SelectMany(reference => reference.GetSyntax().DescendantNodes())
            .Select(BoundNameOf)
            .OfType<string>()
            .Select(IrToTsNamingPolicy.ToLocalName)
            .ToHashSet(StringComparer.Ordinal);

    private static string? BoundNameOf(SyntaxNode node) =>
        node switch
        {
            ParameterSyntax parameter => parameter.Identifier.ValueText,
            VariableDeclaratorSyntax { Parent.Parent: not BaseFieldDeclarationSyntax } local =>
                local.Identifier.ValueText,
            SingleVariableDesignationSyntax designation => designation.Identifier.ValueText,
            ForEachStatementSyntax loop => loop.Identifier.ValueText,
            CatchDeclarationSyntax handler => handler.Identifier.ValueText,
            LocalFunctionStatementSyntax function => function.Identifier.ValueText,
            _ => null,
        };
}
