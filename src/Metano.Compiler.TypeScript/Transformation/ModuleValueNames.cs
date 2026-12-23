using Metano.Compiler.TypeScript.AST;

namespace Metano.Compiler.TypeScript.Transformation;

/// <summary>
/// The function and variable names a list of declarations declares more than once, which
/// JavaScript rejects or, for functions, silently resolves to the last one. Members of
/// containerless classes are declared under their own names, so two classes, or the
/// overloads of one that gets no dispatcher, can claim one name.
/// </summary>
internal static class ModuleValueNames
{
    public static IEnumerable<string> Repeated(IEnumerable<TsTopLevel> declarations) =>
        RepeatedGroups(declarations).Select(group => group.Key);

    /// <summary>
    /// The repeated names of a module that at least one unexported declaration claims: a
    /// member of a <c>private</c> or hoisted nested class, declared at module level, or a
    /// private helper function.
    /// </summary>
    public static IEnumerable<string> RepeatedModuleLocal(IEnumerable<TsTopLevel> module) =>
        RepeatedGroups(module)
            .Where(group => group.Any(declaration => !declaration.Exported))
            .Select(group => group.Key);

    private static IEnumerable<IGrouping<string, (string Name, bool Exported)>> RepeatedGroups(
        IEnumerable<TsTopLevel> declarations
    ) =>
        declarations
            .Select(ValueDeclarationOf)
            .OfType<(string Name, bool Exported)>()
            .GroupBy(declaration => declaration.Name, StringComparer.Ordinal)
            .Where(group => group.Count() > 1);

    private static (string Name, bool Exported)? ValueDeclarationOf(TsTopLevel declaration) =>
        declaration switch
        {
            TsFunction function => (function.Name, function.Exported),
            TsTopLevelStatement { Inner: TsVariableDeclaration variable } => (
                variable.Name,
                variable.Exported
            ),
            _ => null,
        };
}
