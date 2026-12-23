using Metano.Compiler.IR;
using Metano.Compiler.TypeScript.AST;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// How generated code closes a generic class over its type arguments (spec 011 D33):
/// the arguments live on the prototype of the specialization.
/// </summary>
internal static class ClassSpecialization
{
    public static bool CarriesTypeArguments(IrClassDeclaration type) =>
        type.CarriesTypeArguments && type.TypeParameters is { Count: > 0 };

    /// <summary><c>specializeClass(openClass, typeArguments)</c>.</summary>
    public static TsExpression Of(TsExpression openClass, TsExpression typeArguments) =>
        new TsCallExpression(
            new TsRuntimeHelperReference("specializeClass"),
            [openClass, typeArguments]
        );

    /// <summary>
    /// <c>new TypeName&lt;T&gt;(arguments)</c> inside a factory of <paramref name="type"/>, a
    /// generated static method of the class. One that carries its type arguments
    /// constructs the specialization the factory is called on:
    /// <c>new (specializationOf(this, Box))&lt;T&gt;(…)</c>. A class nested in generic
    /// types declares their parameters too, which its factory does not, so its type
    /// arguments are left to inference.
    /// </summary>
    public static TsExpression ConstructionInFactory(
        string typeName,
        IrClassDeclaration type,
        IReadOnlyList<TsExpression> arguments
    )
    {
        if (!CarriesTypeArguments(type))
            return new TsNewExpression(new TsIdentifier(typeName), arguments);

        IReadOnlyList<TsType>? typeArguments = type.ContainerTypeParameters is { Count: > 0 }
            ? null
            :
            [
                .. type.TypeParameters!.Select(parameter =>
                    (TsType)new TsNamedType(parameter.Name)
                ),
            ];

        return new TsNewExpression(
            new TsCallExpression(
                new TsRuntimeHelperReference("specializationOf"),
                [new TsIdentifier("this"), new TsIdentifier(typeName)]
            ),
            arguments,
            typeArguments
        );
    }
}
