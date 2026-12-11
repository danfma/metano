namespace Metano.Compiler.IR;

/// <summary>
/// The BCL comparer abstractions of <c>System.Collections.Generic</c>: the
/// <c>IComparer&lt;T&gt;</c> / <c>IEqualityComparer&lt;T&gt;</c> interfaces and the
/// abstract <c>Comparer&lt;T&gt;</c> / <c>EqualityComparer&lt;T&gt;</c> classes whose
/// <c>Default</c> and <c>Create</c> values implement them (#845). Metano lowers a
/// comparer value to a structural object, so the abstract classes have no class
/// identity at run time: a type test against them has nothing to check. A name table
/// in the core is an interim shape; #903 derives these facts from the declarative
/// runtime mappings and removes this class.
/// </summary>
public static class BclComparerTypes
{
    private const string ComparerNamespace = "System.Collections.Generic";

    /// <summary>Whether <paramref name="named"/> is the abstract <c>Comparer&lt;T&gt;</c> or <c>EqualityComparer&lt;T&gt;</c>.</summary>
    public static bool IsAbstractComparerClass(IrNamedTypeRef named) =>
        IsBclComparerType(named) && named.Name is "Comparer" or "EqualityComparer";

    /// <summary>Whether <paramref name="named"/> is one of the four BCL comparer abstractions.</summary>
    public static bool IsBclComparerType(IrNamedTypeRef named) =>
        named
            is {
                Namespace: ComparerNamespace,
                Name: "IComparer" or "IEqualityComparer" or "Comparer" or "EqualityComparer",
                Origin: null,
            }
        && named.Semantics is null or { IsTranspilable: false };

    /// <summary>
    /// The comparer interface a BCL comparer type stands for: an abstract class maps to
    /// the interface its values implement, and an interface to itself; <c>null</c> for
    /// any other type.
    /// </summary>
    public static string? InterfaceNameOf(IrNamedTypeRef named) =>
        !IsBclComparerType(named)
            ? null
            : named.Name switch
            {
                "Comparer" => "IComparer",
                "EqualityComparer" => "IEqualityComparer",
                _ => named.Name,
            };
}
