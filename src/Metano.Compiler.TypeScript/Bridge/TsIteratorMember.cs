using Metano.Compiler.TypeScript.AST;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// The private generator member that holds an iterator body whose C# member
/// cannot carry the generator marker itself (#808): a property getter, which
/// JavaScript does not allow to be a generator, and an implementation a
/// constructed-root dispatcher would otherwise inline into one of its branches.
/// </summary>
internal static class TsIteratorMember
{
    /// <summary>
    /// <c>member$iterator1_0</c>. TypeScript's <c>private</c> does not make a
    /// member private at run time, so a derived class's member of the same name
    /// would replace the base's: <paramref name="inheritanceDepth"/> keeps the
    /// names of a chain apart. No C# identifier holds a <c>$</c>.
    /// </summary>
    public static string NameOf(string member, int inheritanceDepth, int ordinal) =>
        $"{member}$iterator{inheritanceDepth}_{ordinal}";

    /// <summary>The member itself: private, and a generator of <paramref name="body"/>.</summary>
    public static TsMethodMember Build(
        string name,
        IReadOnlyList<TsParameter> parameters,
        TsType returnType,
        IReadOnlyList<TsStatement> body,
        bool isStatic,
        IReadOnlyList<TsTypeParameter>? typeParameters = null
    ) =>
        new(
            name,
            parameters,
            returnType,
            body,
            Static: isStatic,
            Accessibility: TsAccessibility.Private,
            Generator: true,
            TypeParameters: typeParameters
        );
}
