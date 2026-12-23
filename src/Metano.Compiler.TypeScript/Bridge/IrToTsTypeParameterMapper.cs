using Metano.Compiler.IR;
using Metano.Compiler.TypeScript.AST;

namespace Metano.Compiler.TypeScript.Bridge;

internal static class IrToTsTypeParameterMapper
{
    /// <summary>
    /// The type parameters a TypeScript declaration of <paramref name="declaration"/>
    /// declares: those of its generic containers, which a declaration lowered
    /// outside its container must bind itself (#436), then its own.
    /// </summary>
    public static IReadOnlyList<TsTypeParameter>? ConvertDeclared(IrTypeDeclaration declaration) =>
        Convert(DeclaredTypeParametersOf(declaration));

    /// <summary>
    /// The IR type parameters <see cref="ConvertDeclared"/> converts: the generic
    /// containers', outermost first, then the declaration's own.
    /// </summary>
    public static IReadOnlyList<IrTypeParameter>? DeclaredTypeParametersOf(
        IrTypeDeclaration declaration
    ) =>
        declaration.ContainerTypeParameters is { } container
            ? [.. container, .. declaration.TypeParameters ?? []]
            : declaration.TypeParameters;

    public static IReadOnlyList<TsTypeParameter>? Convert(
        IReadOnlyList<IrTypeParameter>? typeParameters,
        IrToTsTypeOverrides? typeOverrides = null
    )
    {
        if (typeParameters is null || typeParameters.Count == 0)
            return null;

        return typeParameters
            .Select(tp => new TsTypeParameter(tp.Name, ConstraintOf(tp, typeOverrides)))
            .ToList();
    }

    /// <summary>
    /// The <c>extends</c> bound of a type parameter: its one constraint, or the
    /// intersection of several (<c>where T : A, B</c> lowers to
    /// <c>T extends A &amp; B</c>, #153). A constraint with no TypeScript
    /// declaration is dropped, as the heritage clauses drop it
    /// (<see cref="IrToTsClassBridge.ConvertHeritageList"/>): naming it would
    /// leave an unresolved type (<c>where T : IComparable&lt;T&gt;</c>, #547).
    /// A constraint that keeps <c>null</c> out in C# (<c>notnull</c>, <c>class</c>,
    /// <c>struct</c>, <c>unmanaged</c>) does so here too (<c>extends {}</c>), so such a
    /// parameter satisfies another's bound (TS2344, #910).
    /// Open runtime descriptors use this same mapping for their erased arguments.
    /// </summary>
    public static TsType? ConstraintOf(
        IrTypeParameter typeParameter,
        IrToTsTypeOverrides? typeOverrides
    )
    {
        var mappedBounds = (typeParameter.Constraints ?? [])
            .Select(constraint =>
                (Ir: constraint, Ts: IrToTsTypeMapper.Map(constraint, typeOverrides))
            )
            .Where(bound => HasDeclaration(bound.Ir, bound.Ts))
            .ToList();

        var bounds = mappedBounds.Select(bound => bound.Ts).ToList();

        if (ConstraintExcludesNull(typeParameter))
        {
            var allowsNull = typeParameter.ReferenceTypeConstraintIsNullable;

            if (
                !mappedBounds.Any(bound =>
                    allowsNull
                        ? ExcludesUndefined(bound.Ir, bound.Ts)
                        : ExcludesNull(bound.Ir, bound.Ts)
                )
            )
            {
                bounds.Add(
                    allowsNull
                        ? new TsUnionType([new TsObjectType([]), new TsNamedType("null")])
                        : new TsObjectType([])
                );
            }
        }

        return bounds switch
        {
            [] => null,
            [var single] => single,
            _ => new TsIntersectionType(bounds),
        };
    }

    private static bool ConstraintExcludesNull(IrTypeParameter typeParameter) =>
        typeParameter.HasNotNullConstraint
        || typeParameter.KindConstraint
            is IrTypeKindConstraint.ReferenceType
                or IrTypeKindConstraint.ValueType;

    private static bool ExcludesNull(IrTypeRef constraint, TsType mapped) =>
        constraint is not (IrNullableTypeRef or IrTypeParameterRef or IrUnknownTypeRef)
        && !IsUnbounded(mapped);

    private static bool ExcludesUndefined(IrTypeRef constraint, TsType mapped) =>
        constraint is IrNullableTypeRef nullable
            ? ExcludesUndefined(nullable.Inner, mapped)
            : ExcludesNull(constraint, mapped);

    private static bool IsUnbounded(TsType type) =>
        type switch
        {
            TsAnyType or TsNamedType { Name: "unknown" or "any" } => true,
            TsUnionType union => union.Types.Any(IsUnbounded),
            _ => false,
        };

    /// <summary>
    /// Whether the output can name the constraint's type: every constraint but
    /// a non-transpilable named type whose mapping binds no import (a BCL
    /// interface such as <c>IComparable&lt;T&gt;</c>, an <c>[Ignore]</c>d
    /// type). A BCL exception or comparer maps to its runtime class and stays.
    /// An origin that only marks a missing package binds no import either.
    /// </summary>
    private static bool HasDeclaration(IrTypeRef constraint, TsType mapped) =>
        constraint is not IrNamedTypeRef { Semantics.IsTranspilable: false }
        || mapped
            is not TsNamedType
            {
                Origin: null or { NamesPackage: false },
                RuntimeHelperBinding: null
            }
        || BclExceptionClasses.IsBclException((IrNamedTypeRef)constraint);
}
