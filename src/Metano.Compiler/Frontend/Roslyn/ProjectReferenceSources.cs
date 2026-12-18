using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.Frontend.Roslyn;

/// <summary>
/// The source behind a referenced project (#947). Roslyn hands a consumer either the
/// referenced compilation's own symbols or retargeted copies of them, and which one is not
/// stable: it depends on the metadata symbols the process has already built (two
/// compilations binding at once can disagree) and on the two projects' target frameworks.
/// A retargeted copy is no <see cref="ISourceAssemblySymbol"/>, never equals the symbols
/// its compilation's semantic models return, and can lose an attribute's syntax. A rule
/// that can see a referenced project's symbol reads its source through here, so both forms
/// answer alike. A metadata reference (a built assembly) has no source.
/// The registry is process-wide static because context-free symbol extension methods receive
/// no compilation context from which to find the declaring source.
/// <para>
/// A compilation is registered (<see cref="Register"/>) before its symbols are read; reading
/// the source of an unregistered retargeted assembly throws.
/// </para>
/// </summary>
public static class ProjectReferenceSources
{
    /// <summary>
    /// The compilation each retargeted assembly symbol copies. A retargeted symbol wraps one
    /// source assembly, so every registration of it records the same compilation.
    /// </summary>
    private static readonly ConditionalWeakTable<IAssemblySymbol, Compilation> Retargeted = new();

    /// <summary>
    /// Records the retargeted assemblies that <paramref name="compilation"/> and its project
    /// references see.
    /// </summary>
    internal static void Register(Compilation compilation) => RegisterReferencesOf(compilation, []);

    /// <summary>Whether <paramref name="assembly"/> is compiled from source.</summary>
    internal static bool HasSource(IAssemblySymbol assembly) => CompilationOf(assembly) is not null;

    /// <summary>
    /// The compilation whose source declares <paramref name="assembly"/>, or <c>null</c> for a
    /// metadata reference.
    /// </summary>
    internal static Compilation? CompilationOf(IAssemblySymbol? assembly) =>
        assembly switch
        {
            null => null,
            ISourceAssemblySymbol source => source.Compilation,
            _ when Retargeted.TryGetValue(assembly, out var compilation) => compilation,
            _ when IsRetargetedCopy(assembly) => throw new InvalidOperationException(
                $"Project reference '{assembly.Name}' was retargeted by a compilation that was "
                    + "never registered."
            ),
            _ => null,
        };

    /// <summary>
    /// <paramref name="symbol"/> as its declaring compilation sees it: itself unless it is a
    /// retargeted copy. A retargeted constructed symbol answers its definition.
    /// </summary>
    internal static TSymbol AsDeclared<TSymbol>(this TSymbol symbol)
        where TSymbol : class, ISymbol
    {
        var assembly = symbol as IAssemblySymbol ?? symbol.ContainingAssembly;

        if (assembly is null or ISourceAssemblySymbol)
            return symbol;

        if (CompilationOf(assembly) is not { } compilation)
            return symbol;

        return DeclaredCounterpart(symbol, compilation) as TSymbol ?? symbol;
    }

    /// <summary>
    /// Where <paramref name="attribute"/> is applied in source, <c>null</c> when it is not.
    /// <paramref name="owner"/> is the symbol the attribute was read from.
    /// </summary>
    public static SyntaxNode? ApplicationSyntaxOn(this AttributeData attribute, ISymbol owner)
    {
        if (attribute.ApplicationSyntaxReference is { } reference)
            return reference.GetSyntax();

        var declaredOwner = owner.AsDeclared();
        var hasNoDeclaredCounterpart = ReferenceEquals(declaredOwner, owner);

        if (hasNoDeclaredCounterpart)
            return null;

        // A retargeted symbol lists its attributes in its source symbol's order.
        var index = owner.GetAttributes().IndexOf(attribute);
        var declaredAttributes = declaredOwner.GetAttributes();

        return index < 0 || index >= declaredAttributes.Length
            ? null
            : declaredAttributes[index].ApplicationSyntaxReference?.GetSyntax();
    }

    private static bool IsRetargetedCopy(IAssemblySymbol assembly) =>
        assembly.Locations.Any(location => location.IsInSource);

    /// <summary>
    /// The symbol of <paramref name="compilation"/>'s own assembly with the declaration id of
    /// <paramref name="symbol"/>, which names implicit and primary-constructor members too.
    /// </summary>
    private static ISymbol? DeclaredCounterpart(ISymbol symbol, Compilation compilation)
    {
        if (symbol is IAssemblySymbol)
            return compilation.Assembly;

        if (symbol.OriginalDefinition.GetDocumentationCommentId() is not { } declarationId)
            return null;

        return DocumentationCommentId
            .GetSymbolsForDeclarationId(declarationId, compilation)
            .FirstOrDefault(candidate =>
                SymbolEqualityComparer.Default.Equals(
                    candidate.ContainingAssembly,
                    compilation.Assembly
                )
            );
    }

    private static void RegisterReferencesOf(Compilation compilation, HashSet<Compilation> visited)
    {
        foreach (var reference in compilation.References.OfType<CompilationReference>())
        {
            var referencedCompilation = reference.Compilation;
            var symbol = compilation.GetAssemblyOrModuleSymbol(reference);

            if (symbol is IAssemblySymbol assembly and not ISourceAssemblySymbol)
                Retargeted.TryAdd(assembly, referencedCompilation);

            if (visited.Add(referencedCompilation))
                RegisterReferencesOf(referencedCompilation, visited);
        }
    }
}
