using Metano.Compiler.Analysis;
using Metano.Compiler.Diagnostics;
using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.Extraction;

/// <summary>
/// The core's one policy for the value C# gives <c>default(T)</c> in an
/// expression position: a <c>default</c> literal or <c>default(T)</c>
/// (#627), a parameter declared <c>= default</c> and the argument a named call
/// passes for it (#676), the value an <c>OrDefault</c> LINQ terminal or
/// <c>List&lt;T&gt;.Find</c> returns when no element qualifies (#601), and
/// the <c>GetValueOrDefault</c>, <c>out</c> and array-element defaults.
/// <see cref="DefaultValueLiterals"/> spells the literals and members;
/// <see cref="IrDefaultValues.KindOf"/>, the same decision a target's
/// implicit member initializer prints from, picks between the zero enum
/// member and a <c>0</c> asserted to the enum, and spells a struct that
/// declares no constructor as <c>new S()</c>.
/// </summary>
internal static class DefaultValuePolicy
{
    /// <summary>
    /// <c>default(T)</c> of <paramref name="type"/> as IR, or <c>null</c> when
    /// no expression spells it: a struct that declares a constructor, a tuple
    /// with such an element or more elements than a flat tuple holds, a
    /// <c>struct</c>-constrained type parameter, and a <c>[StringEnum]</c>
    /// that declares no zero member (#621). A tuple's default is the tuple of
    /// its elements' defaults (#403, #415).
    /// </summary>
    public static IrExpression? Of(
        ITypeSymbol type,
        Func<ISymbol?, IrMemberOrigin?> buildOrigin,
        Func<ITypeSymbol, IrTypeRef> mapType
    )
    {
        if (type is INamedTypeSymbol { IsTupleType: true } tuple)
            return TupleDefault(tuple, buildOrigin, mapType);

        var literal = DefaultValueLiterals.For(type, buildOrigin, mapType);

        return literal switch
        {
            IrLiteral { Kind: IrLiteralKind.Default } => StructDefault(type, buildOrigin, mapType),
            IrLiteral { Kind: IrLiteralKind.Int32 } when type.TypeKind is TypeKind.Enum =>
                EnumZeroAssertion(type, mapType),
            _ => literal,
        };
    }

    /// <summary>
    /// The fields of <paramref name="structType"/> whose value <c>default(S)</c>
    /// does not give. A field the struct's declaration gives no default
    /// (<see cref="IrDefaultValueKind.None"/>: a type parameter, a <c>DateTime</c>, a
    /// tuple) is unset when its type in <paramref name="structType"/> is a value
    /// type, whose C# default is not <c>null</c>, except:
    /// <list type="bullet">
    /// <item>a field typed by one of <paramref name="describedParameters"/>, which
    /// takes its default from the type argument's descriptor (#851);</item>
    /// <item>a field of a struct with its own zero value, set when that struct's
    /// fields are, provided the value is built by <paramref name="structType"/>'s
    /// zero-value factory (<paramref name="viaZeroValueFactory"/>) or the field's
    /// struct is not generic: a constructor stores no default for a generic struct
    /// field.</item>
    /// </list>
    /// A field of a reference type (<c>ZBoxed&lt;string&gt;.Value</c>) or a nullable
    /// value type has the <c>null</c> default either way.
    /// </summary>
    public static IReadOnlyList<string> UnsetFieldsOf(
        ITypeSymbol structType,
        Func<ITypeSymbol, IrTypeRef> mapType,
        IReadOnlySet<ITypeParameterSymbol>? describedParameters = null,
        bool viaZeroValueFactory = false
    ) =>
        [
            .. structType
                .GetMembers()
                .OfType<IFieldSymbol>()
                .Where(field => !field.IsStatic && !field.IsConst)
                .Where(field => HasNonNullDefault(field.Type))
                .Where(field =>
                    !IsSetByZeroValue(field, mapType, describedParameters, viaZeroValueFactory)
                )
                .Select(field => field.AssociatedSymbol?.Name ?? field.Name),
        ];

    private static bool IsSetByZeroValue(
        IFieldSymbol field,
        Func<ITypeSymbol, IrTypeRef> mapType,
        IReadOnlySet<ITypeParameterSymbol>? describedParameters,
        bool viaZeroValueFactory
    )
    {
        var declaredType = field.OriginalDefinition.Type;

        if (declaredType is ITypeParameterSymbol held)
            return describedParameters?.Contains(held) == true;

        var mapped = mapType(declaredType);

        if (field.Type is not INamedTypeSymbol nested)
            return HasTargetDefault(mapped);

        if (declaredType is not INamedTypeSymbol declaredNested)
            return HasTargetDefault(mapped);

        if (!BuildsNestedZeroValue(mapped, nested, viaZeroValueFactory))
            return HasTargetDefault(mapped);

        return IsNestedZeroValueSet(nested, declaredNested, mapType, describedParameters);
    }

    private static bool HasTargetDefault(IrTypeRef mapped) =>
        IrDefaultValues.KindOf(mapped) is not IrDefaultValueKind.None;

    /// <summary>
    /// Whether the enclosing zero value builds the nested struct field
    /// <paramref name="nested"/> from that struct's own zero value: a struct with a
    /// zero-value factory, or, through the enclosing struct's zero-value factory
    /// (<paramref name="viaZeroValueFactory"/>), any generic struct with a runtime
    /// class, whose zero value may read its type arguments' defaults.
    /// </summary>
    private static bool BuildsNestedZeroValue(
        IrTypeRef mapped,
        INamedTypeSymbol nested,
        bool viaZeroValueFactory
    )
    {
        if (mapped is not IrNamedTypeRef { Semantics: { } semantics })
            return false;

        if (!nested.IsGenericType)
            return semantics.HasZeroValueFactory;

        return viaZeroValueFactory
            && (semantics.HasZeroValueFactory || semantics.IsDefaultConstructible);
    }

    /// <summary>
    /// Whether the zero value of the nested struct field <paramref name="nested"/>
    /// (declared as <paramref name="declaredNested"/>) sets every one of its fields.
    /// </summary>
    private static bool IsNestedZeroValueSet(
        INamedTypeSymbol nested,
        INamedTypeSymbol declaredNested,
        Func<ITypeSymbol, IrTypeRef> mapType,
        IReadOnlySet<ITypeParameterSymbol>? describedParameters
    ) =>
        UnsetFieldsOf(
            nested,
            mapType,
            NestedDescribedParametersOf(nested, declaredNested, describedParameters),
            viaZeroValueFactory: true
        ).Count == 0;

    /// <summary>
    /// The type parameters of a nested struct, its generic containers' included
    /// (#911), whose argument, as the enclosing struct declares it
    /// (<paramref name="declaredNested"/>), is concrete or built only from the
    /// enclosing struct's <paramref name="describedParameters"/>, and has a
    /// descriptor that gives a zero value
    /// (<see cref="RoslynTypeQueries.LacksZeroValueDescriptor"/>). A struct with no
    /// type parameters of its own reads none: its zero value takes no type
    /// arguments, its containers' included.
    /// </summary>
    private static IReadOnlySet<ITypeParameterSymbol> NestedDescribedParametersOf(
        INamedTypeSymbol nested,
        INamedTypeSymbol declaredNested,
        IReadOnlySet<ITypeParameterSymbol>? describedParameters
    )
    {
        var described = new HashSet<ITypeParameterSymbol>(SymbolEqualityComparer.Default);

        if (nested.TypeParameters.IsEmpty)
            return described;

        bool IsDescribedNestedArgument(
            (ITypeParameterSymbol Parameter, ITypeSymbol Argument) pair,
            ITypeSymbol declaredArgument
        ) =>
            !pair.Argument.LacksZeroValueDescriptor()
            && ReifiedSymbols
                .CollectTypeParameters(declaredArgument)
                .All(tp => describedParameters?.Contains(tp) == true);

        var pairs = GenericContainers
            .DeclaredParameterArgumentPairsOf(nested)
            .Zip(GenericContainers.DeclaredTypeArgumentsOf(declaredNested));

        foreach (var (pair, declaredArgument) in pairs)
        {
            if (IsDescribedNestedArgument(pair, declaredArgument))
                described.Add(pair.Parameter);
        }

        return described;
    }

    private static bool HasNonNullDefault(ITypeSymbol type)
    {
        if (type.IsNullableValueType())
            return false;

        return type.IsValueType || type is ITypeParameterSymbol { IsReferenceType: false };
    }

    public static void ReportUnrepresentable(
        SyntaxNode call,
        IMethodSymbol method,
        ITypeSymbol elementType
    ) =>
        ExtractionDiagnostics.Report(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Warning,
                DiagnosticCodes.UnsupportedFeature,
                $"'default({elementType.ToDisplayString()})' has no literal in the target: when no "
                    + $"element qualifies, '{method.Name}' returns null instead of the default value.",
                call.GetLocation()
            )
        );

    /// <summary>
    /// <c>new S()</c> for a transpiled struct that declares no constructor:
    /// the target's parameterless construction leaves every field at its
    /// default, the zeroed value C# gives it.
    /// </summary>
    private static IrExpression? StructDefault(
        ITypeSymbol type,
        Func<ISymbol?, IrMemberOrigin?> buildOrigin,
        Func<ITypeSymbol, IrTypeRef> mapType
    )
    {
        var typeRef = mapType(type);

        if (IrDefaultValues.KindOf(typeRef) is not IrDefaultValueKind.StructConstruction)
            return null;

        var named = (INamedTypeSymbol)type;
        var constructor = named.InstanceConstructors.Single(ctor => ctor.Parameters.IsEmpty);

        IReadOnlyList<IrTypeRef>? typeArguments =
            named.TypeArguments.Length > 0 ? [.. named.TypeArguments.Select(mapType)] : null;

        return new IrNewExpression(
            typeRef,
            [],
            Origin: buildOrigin(constructor),
            TypeArguments: typeArguments
        );
    }

    /// <summary>
    /// The tuple of the element defaults of <paramref name="tuple"/>
    /// (<c>default((int, string))</c> is <c>(0, null)</c>); <c>null</c> when an
    /// element has no default expression or the tuple has more elements than
    /// a flat tuple holds.
    /// </summary>
    private static IrTupleLiteral? TupleDefault(
        INamedTypeSymbol tuple,
        Func<ISymbol?, IrMemberOrigin?> buildOrigin,
        Func<ITypeSymbol, IrTypeRef> mapType
    )
    {
        if (tuple.TupleElements.Length > SymbolHelper.MaxFlatTupleArity)
            return null;

        var elements = tuple
            .TupleElements.Select(element => ElementDefault(element.Type, buildOrigin, mapType))
            .ToList();

        return elements.Contains(null)
            ? null
            : new IrTupleLiteral(
                [.. elements.OfType<IrExpression>()],
                mapType(tuple) as IrTupleTypeRef
            );
    }

    /// <summary>The default of one tuple element: <c>null</c> for a reference or nullable type.</summary>
    private static IrExpression? ElementDefault(
        ITypeSymbol type,
        Func<ISymbol?, IrMemberOrigin?> buildOrigin,
        Func<ITypeSymbol, IrTypeRef> mapType
    ) =>
        type.IsReferenceType || type.IsNullableValueType()
            ? new IrLiteral(null, IrLiteralKind.Null)
            : Of(type, buildOrigin, mapType);

    /// <summary><c>0 as E</c> for a numeric enum without a zero member; <c>null</c> for a <c>[StringEnum]</c>.</summary>
    private static IrExpression? EnumZeroAssertion(
        ITypeSymbol enumType,
        Func<ITypeSymbol, IrTypeRef> mapType
    )
    {
        var typeRef = mapType(enumType);

        return IrDefaultValues.KindOf(typeRef) is IrDefaultValueKind.EnumZeroAssertion
            ? new IrCastExpression(
                new IrLiteral(0, IrLiteralKind.Int32),
                typeRef,
                IsAssertion: true
            )
            : null;
    }
}
