using Metano.Compiler.IR;
using Metano.Compiler.TypeScript.AST;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// The private member that holds a body whose C# member cannot carry it: the
/// iterator of a property getter, which JavaScript does not allow to be a
/// generator (#808), and an implementation a constructed-root dispatcher cannot
/// inline into one of its branches (an iterator, or an <c>async</c> method of a
/// dispatcher that is not <c>async</c>, #625).
/// </summary>
internal static class TsHoistedBodyMember
{
    /// <summary>
    /// <c>member$iterator1_0</c>, the name of a hoisted iterator. TypeScript's
    /// <c>private</c> does not make a member private at run time, so a derived
    /// class's member of the same name would replace the base's:
    /// <paramref name="inheritanceDepth"/> keeps the names of a chain apart. No
    /// C# identifier holds a <c>$</c>.
    /// </summary>
    public static string IteratorNameOf(string member, int inheritanceDepth, int ordinal) =>
        $"{member}$iterator{inheritanceDepth}_{ordinal}";

    /// <summary>
    /// <c>member$async1_0</c>, the name of a hoisted <c>async</c> body that is
    /// not an iterator (see <see cref="IteratorNameOf"/>).
    /// </summary>
    public static string AsyncBodyNameOf(string member, int inheritanceDepth, int ordinal) =>
        $"{member}$async{inheritanceDepth}_{ordinal}";

    /// <summary>
    /// The member itself: private, holding <paramref name="body"/> and marked by
    /// the <paramref name="semantics"/> of that body.
    /// </summary>
    public static TsMethodMember Build(
        string name,
        IReadOnlyList<TsParameter> parameters,
        TsType returnType,
        IReadOnlyList<TsStatement> body,
        bool isStatic,
        IrMethodSemantics semantics,
        IReadOnlyList<TsTypeParameter>? typeParameters = null
    )
    {
        var member = new TsMethodMember(
            name,
            parameters,
            returnType,
            body,
            Static: isStatic,
            Accessibility: TsAccessibility.Private,
            TypeParameters: typeParameters
        );

        return member.MarkedBy(semantics);
    }
}
