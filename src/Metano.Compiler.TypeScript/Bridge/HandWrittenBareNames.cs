using System.Text.RegularExpressions;
using Metano.Annotations;
using Metano.Compiler.Extraction;
using Metano.Compiler.TypeScript.Transformation;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// The bare names a call site may spell because an annotation wrote them, in the
/// assembly being transformed or in any referenced one: the binding of an
/// <c>[Import]</c> and the identifiers of an <c>[Emit]</c> template (a JavaScript
/// global such as <c>parseInt</c>). No barrel exports them, so the export tables do
/// not list them, yet an import of the same name takes their place in the file (#961).
/// </summary>
internal static partial class HandWrittenBareNames
{
    private static readonly string AnnotationsAssemblyName = typeof(ImportAttribute)
        .Assembly.GetName()
        .Name!;

    public static IEnumerable<string> VisibleTo(Compilation compilation) =>
        compilation
            .SourceModule.ReferencedAssemblySymbols.Where(MayCarryAnnotations)
            .Append(compilation.Assembly)
            .SelectMany(TypeGuardBuilder.EnumerateAssemblyTypes)
            .SelectMany(NamesWrittenIn);

    /// <summary>
    /// Only an assembly that references the annotations can apply them, which spares
    /// the walk over the framework's types. A bindings project counts with or without
    /// <c>[EmitPackage]</c>: its facades erase at the call site.
    /// </summary>
    private static bool MayCarryAnnotations(IAssemblySymbol assembly) =>
        assembly.Name == AnnotationsAssemblyName
        || assembly
            .Modules.SelectMany(module => module.ReferencedAssemblies)
            .Any(reference => reference.Name == AnnotationsAssemblyName);

    private static IEnumerable<string> NamesWrittenIn(INamedTypeSymbol type)
    {
        if (type.GetImport() is { } typeImport)
        {
            yield return typeImport.Name;
            yield return SymbolHelper.GetNameOverride(type, TargetLanguage.TypeScript) ?? type.Name;
        }

        foreach (var member in type.GetMembers())
        {
            if (ImportBindingOf(member) is { } binding)
                yield return binding;

            foreach (var identifier in IdentifiersOf(member.GetEmitTemplate()))
                yield return identifier;
        }
    }

    /// <summary>
    /// The name a use of <paramref name="member"/> imports: a facade's own name, under
    /// which its import is aliased, or the imported name a template spells. Wider than
    /// <see cref="SymbolHelper.ImportBindingOf"/>, which covers static methods only.
    /// </summary>
    private static string? ImportBindingOf(ISymbol member)
    {
        if (member.GetImport() is not { } import)
            return null;

        return member is IMethodSymbol method && !method.HasEmit()
            ? TsImportFacadeBinding.Of(method.ImportFacadeLocalName(TargetLanguage.TypeScript))
            : import.Name;
    }

    private static IEnumerable<string> IdentifiersOf(string? template) =>
        template is null ? [] : BareIdentifier().Matches(template).Select(match => match.Value);

    /// <summary>An identifier that is neither a member access nor a placeholder (<c>$0</c>, <c>$T0</c>).</summary>
    [GeneratedRegex(@"(?<![\w$.])[A-Za-z_][\w$]*")]
    private static partial Regex BareIdentifier();
}
