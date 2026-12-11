using Metano.Compiler.Diagnostics;
using Metano.Compiler.TypeScript.AST;

namespace Metano.Compiler.TypeScript.Transformation;

/// <summary>
/// The import aliases of shadowed references (<see cref="TsAliasedReference"/>,
/// W10-1b): the reference is collected as if no local bound its name, and the
/// import line that brings the name in also binds it under the alias.
/// </summary>
public sealed partial class ImportCollector
{
    private void CollectFromAliasedReference(TsAliasedReference aliased, ImportCollectionSink sink)
    {
        sink.ReferenceAliases[aliased.Name] = aliased.LocalName;

        if (aliased.Reference is TsIdentifier identifier)
            CollectFromBareIdentifier(identifier.Name, sink);
        else
            CollectFromExpression(aliased.Reference, sink);
    }

    /// <summary>
    /// <paramref name="imports"/> with every aliased name also bound under its
    /// alias (<c>import { compute, compute as compute$1 }</c>) on the named
    /// import line that brings it in. A name no import brings in is bound by
    /// <see cref="BindModuleDeclaredAliases"/> instead.
    /// </summary>
    private static List<TsImport> WithReferenceAliases(
        List<TsImport> imports,
        IReadOnlyDictionary<string, string> aliases
    )
    {
        if (aliases.Count is 0)
            return imports;

        var named = NamedImportsOf(imports);

        return
        [
            .. imports.Select(import =>
                named.Contains(import) ? WithReferenceAliases(import, aliases) : import
            ),
        ];
    }

    /// <summary>
    /// Inserts into <paramref name="statements"/> a module constant for every
    /// aliased name that this module declares (<c>const compute$1 = compute;</c>),
    /// where no import line can rebind it. An instance initializer inlined into
    /// a constructor whose parameter or local of that name shadows it then still
    /// reads the module's declaration (#811). A hoisted function's alias leads
    /// the module, so it is bound before any code runs; any other declaration's
    /// alias follows it. A name that no import brings in and no top-level
    /// statement binds immutably reports MS0001.
    /// </summary>
    private void BindModuleDeclaredAliases(
        List<TsImport> imports,
        IReadOnlyDictionary<string, string> aliases,
        List<TsTopLevel> statements
    )
    {
        var named = NamedImportsOf(imports);

        foreach (var (name, alias) in aliases.Where(entry => !IsImported(entry.Key, named)))
            BindModuleDeclaredAlias(name, alias, statements);
    }

    private static List<TsImport> NamedImportsOf(List<TsImport> imports) =>
        [.. imports.Where(import => !import.IsDefault && !import.IsNamespace)];

    private static bool IsImported(string name, IReadOnlyList<TsImport> named) =>
        named.Any(import => import.Names.Contains(name));

    private void BindModuleDeclaredAlias(string name, string alias, List<TsTopLevel> statements)
    {
        var declarationIndex = statements.FindIndex(statement =>
            ImmutableBindingOf(statement) == name
        );

        if (declarationIndex < 0)
        {
            ReportUnaliasableShadow(name, statements);

            return;
        }

        var aliasIndex = statements[declarationIndex] is TsFunction ? 0 : declarationIndex + 1;

        var aliasBinding = new TsTopLevelStatement(
            new TsVariableDeclaration(alias, new TsIdentifier(name))
        );

        statements.Insert(aliasIndex, aliasBinding);
    }

    /// <summary>
    /// The name <paramref name="statement"/> binds immutably. A <c>let</c> module
    /// variable is left out: a constant alias would freeze the value it held
    /// when the module ran, where the C# reads the field's current value.
    /// </summary>
    private static string? ImmutableBindingOf(TsTopLevel statement) =>
        statement switch
        {
            TsFunction function => function.Name,
            TsClass declaration => declaration.Name,
            TsConstObject declaration => declaration.Name,
            TsTopLevelStatement { Inner: TsVariableDeclaration { Const: true } variable } =>
                variable.Name,
            _ => null,
        };

    /// <summary>
    /// Reports a shadowed read no import or immutable module declaration can
    /// alias at the binding that shadows it: the constructor parameter of that
    /// name in a class of this module, else the constructor.
    /// </summary>
    private void ReportUnaliasableShadow(string name, IReadOnlyList<TsTopLevel> statements) =>
        _context.ReportDiagnostic(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Error,
                DiagnosticCodes.UnsupportedFeature,
                $"An instance initializer reads '{name}' inside a constructor whose parameter "
                    + "or local of the same name shadows it, and no import or immutable "
                    + "declaration of this module can bind it under an alias (a mutable static "
                    + "cannot). Rename the parameter or local in C#.",
                ShadowingBindingOf(name, statements)
            )
        );

    private Microsoft.CodeAnalysis.Location? ShadowingBindingOf(
        string name,
        IReadOnlyList<TsTopLevel> statements
    ) =>
        statements
            .OfType<TsClass>()
            .Select(tsClass =>
                _context.ConstructorScopeBindings.GetValueOrDefault((tsClass.Name, name))
            )
            .FirstOrDefault(location => location is not null);

    private static TsImport WithReferenceAliases(
        TsImport import,
        IReadOnlyDictionary<string, string> aliases
    )
    {
        var extra = import
            .Names.Where(aliases.ContainsKey)
            .Select(name => new TsImportAlias(name, aliases[name], TypeOnly: false))
            .ToList();

        return extra.Count is 0
            ? import
            : import with
            {
                ExtraAliases = [.. import.ExtraAliases ?? [], .. extra],
            };
    }
}
