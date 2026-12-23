using System.Text.RegularExpressions;
using Metano.Compiler.TypeScript.AST;

namespace Metano.Compiler.TypeScript.Transformation;

/// <summary>
/// The imports of the module functions of other packages (<see cref="TsPackageFunctionReference"/>,
/// spec 013 FR-032), whose local names are decided last, on the finished module.
/// </summary>
public sealed partial class ImportCollector
{
    /// <summary>
    /// What the alias of a package's function ends in. Nothing else mints it: runtime
    /// helpers take <c>$rt</c>, shadowed names <c>$1</c>, renamed fast paths and
    /// parameters a bare <c>$</c>.
    /// </summary>
    private const string PackageAliasSuffix = "$pkg";

    /// <summary>
    /// <paramref name="imports"/> plus one import per package function the file calls. Each binds
    /// its own name where the finished module spells that name for nothing else, and an
    /// alias where it does (<c>import { twiceX as twiceX$pkg }</c>): a declaration,
    /// parameter or local, another import, or the text of a template. The alias joins
    /// <paramref name="aliases"/>, which the printer resolves the references through. Two
    /// packages that export one name bind it apart, in specifier order.
    /// </summary>
    private (
        List<TsImport> Imports,
        IReadOnlyDictionary<string, string> Aliases
    ) WithPackageFunctionImports(
        List<TsImport> imports,
        IReadOnlyList<TsTopLevel> statements,
        IReadOnlyDictionary<string, string> aliases,
        ImportCollectionSink sink
    )
    {
        if (sink.PackageFunctions.Count is 0)
            return (imports, aliases);

        var taken = NamesSpelledIn(statements);
        taken.UnionWith(imports.SelectMany(LocalNames));

        var functionImports = new List<TsImport>();
        var allAliases = new Dictionary<string, string>(aliases, Ordinal);

        var functions = sink
            .PackageFunctions.OrderBy(function => function.Origin.ModuleSpecifier, Ordinal)
            .ThenBy(function => function.Name, Ordinal);

        foreach (var function in functions)
        {
            _typeMappingContext.ConfirmCrossPackageDependency(function.Origin.PackageName);

            var localName = LocalNameOf(function, taken);

            if (localName != function.Name)
                allAliases[DeferredNames.KeyOf(function)] = localName;

            functionImports.Add(ImportOf(function, localName));
        }

        var firstLocal = imports.FindIndex(import => import.From is not TsPackageModule);
        var insertAt = firstLocal < 0 ? imports.Count : firstLocal;

        return ([.. imports[..insertAt], .. functionImports, .. imports[insertAt..]], allAliases);
    }

    /// <summary>
    /// The name <paramref name="function"/> binds in the file, which joins
    /// <paramref name="taken"/>: its own, or an alias when that is taken.
    /// </summary>
    private static string LocalNameOf(TsPackageFunctionReference function, ISet<string> taken) =>
        taken.Add(function.Name)
            ? function.Name
            : UniqueAlias(function.Name, PackageAliasSuffix, taken);

    private static TsImport ImportOf(TsPackageFunctionReference function, string localName) =>
        new(
            [function.Name],
            new TsPackageModule(function.Origin.ModuleSpecifier),
            Aliases: localName == function.Name
                ? null
                : new Dictionary<string, string>(Ordinal) { [function.Name] = localName }
        );

    /// <summary>
    /// Every identifier the printed statements spell, except the deferred names, whose
    /// bindings are the import lines, and the names of members: a class or interface
    /// member and a property read behind a dot bind nothing. Reading the text sees what
    /// no walk of the tree does: the names inside an <c>[Emit]</c> or mapping template and
    /// <c>Js.Code</c>. A word of a string or an object key counts too, which costs an alias
    /// and never a wrong binding.
    /// </summary>
    private HashSet<string> NamesSpelledIn(IReadOnlyList<TsTopLevel> statements)
    {
        var module = new TsSourceFile(_currentFileName, [.. statements.Select(WithoutMemberNames)]);

        var text = new Printer(moduleSpecifiers: _context.ModuleSpecifiers).PrintWithDeferredNames(
            module
        );

        return IdentifierToken()
            .Matches(DeferredNames.WithoutDeferredNames(text))
            .Select(match => match.Value)
            .ToHashSet(Ordinal);
    }

    /// <summary>
    /// Stands for a member's name, which binds nothing in the module and so must not
    /// count as an identifier the file takes.
    /// </summary>
    private const string Placeholder = "_";

    private const string IdentifierStart = @"\p{L}\p{Nl}_$";

    private const string IdentifierPart = IdentifierStart + @"\p{Mn}\p{Mc}\p{Nd}\p{Pc}";

    private static TsTopLevel WithoutMemberNames(TsTopLevel statement) =>
        statement switch
        {
            TsClass declared => declared with
            {
                Members = [.. declared.Members.Select(WithoutName)],
            },
            TsInterface declared => declared with
            {
                Properties = [.. declared.Properties.Select(p => p with { Name = Placeholder })],
                Methods = declared.Methods?.Select(m => m with { Name = Placeholder }).ToList(),
            },
            TsNamespaceDeclaration declared => declared with
            {
                Members = declared.Members?.Select(WithoutMemberNames).ToList(),
            },
            _ => statement,
        };

    private static TsClassMember WithoutName(TsClassMember member) =>
        member switch
        {
            TsFieldMember field => field with { Name = Placeholder },
            TsGetterMember getter => getter with { Name = Placeholder },
            TsSetterMember setter => setter with { Name = Placeholder },
            TsMethodMember method => method with { Name = Placeholder },
            _ => member,
        };

    /// <summary>
    /// An identifier that no dot precedes (a spread's <c>...</c> aside). The first
    /// lookbehind keeps a match from starting inside an identifier; the second rejects a
    /// member name, which follows one dot and not two.
    /// </summary>
    [GeneratedRegex(
        "(?<!["
            + IdentifierPart
            + "])"
            + @"(?<!(?<!\.)\.)"
            + "["
            + IdentifierStart
            + "]["
            + IdentifierPart
            + "]*"
    )]
    private static partial Regex IdentifierToken();
}
