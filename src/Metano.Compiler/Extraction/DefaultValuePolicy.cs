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
    /// takes its default from the type argument's descriptor (#851): for a struct
    /// argument, set only when the zero value that descriptor gives sets all of the
    /// struct's fields (#915);</item>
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
        ZeroValueQueries queries,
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
                    !IsSetByZeroValue(field, queries, describedParameters, viaZeroValueFactory)
                )
                .Select(field => field.AssociatedSymbol?.Name ?? field.Name),
        ];

    private static bool IsSetByZeroValue(
        IFieldSymbol field,
        ZeroValueQueries queries,
        IReadOnlySet<ITypeParameterSymbol>? describedParameters,
        bool viaZeroValueFactory
    )
    {
        var declaredType = field.OriginalDefinition.Type;

        if (declaredType is ITypeParameterSymbol held)
            return describedParameters?.Contains(held) == true
                && IsDescribedZeroValueSet(field.Type, queries);

        var mapped = queries.MapType(declaredType);

        if (field.Type is not INamedTypeSymbol nested)
            return HasTargetDefault(mapped);

        if (declaredType is not INamedTypeSymbol declaredNested)
            return HasTargetDefault(mapped);

        if (!BuildsNestedZeroValue(mapped, nested, viaZeroValueFactory))
            return HasTargetDefault(mapped);

        return IsNestedZeroValueSet(nested, declaredNested, queries, describedParameters);
    }

    /// <summary>
    /// Whether the zero value the descriptor of <paramref name="argument"/> gives sets
    /// every field of a transpiled struct: the descriptor builds it through the
    /// struct's zero-value factory from the type arguments it carries
    /// (<see cref="CarriedParametersOf"/>). Any other type's descriptor gives its
    /// default.
    /// </summary>
    private static bool IsDescribedZeroValueSet(ITypeSymbol argument, ZeroValueQueries queries)
    {
        if (argument is not INamedTypeSymbol { IsValueType: true } structArgument)
            return true;

        if (queries.MapType(argument) is not IrNamedTypeRef { Semantics: { } semantics })
            return true;

        if (!HasRuntimeZeroValue(semantics))
            return true;

        var unset = UnsetFieldsOf(
            structArgument,
            queries,
            CarriedParametersOf(structArgument, queries),
            viaZeroValueFactory: true
        );

        return unset.Count == 0;
    }

    /// <summary>
    /// The type parameters whose argument the descriptor of the constructed
    /// <paramref name="structType"/> carries with a zero value
    /// (<see cref="RoslynTypeQueries.LacksZeroValueDescriptor"/>): every one it
    /// declares, its generic containers' first (#915), except its containers' when its
    /// descriptor does not carry them (<see cref="ZeroValueQueries.CarriesContainerArguments"/>).
    /// A struct with no type parameters of its own carries none: its specialization is
    /// its open descriptor, whose zero value takes no type arguments. Nor does it carry a
    /// <c>decimal</c> or temporal argument (<see cref="GivesNoZeroValueAsSpecializationArgument"/>).
    /// </summary>
    private static IReadOnlySet<ITypeParameterSymbol> CarriedParametersOf(
        INamedTypeSymbol structType,
        ZeroValueQueries queries
    )
    {
        if (structType.TypeParameters.IsEmpty)
            return new HashSet<ITypeParameterSymbol>(SymbolEqualityComparer.Default);

        var erasedCount = queries.CarriesContainerArguments(structType)
            ? 0
            : GenericContainers.TypeParametersOf(structType).Count;

        return GenericContainers
            .DeclaredParameterArgumentPairsOf(structType)
            .Skip(erasedCount)
            .Where(pair =>
                !pair.Argument.LacksZeroValueDescriptor()
                && !GivesNoZeroValueAsSpecializationArgument(pair.Argument, queries)
            )
            .Select(pair => pair.Parameter)
            .ToHashSet<ITypeParameterSymbol>(SymbolEqualityComparer.Default);
    }

    /// <summary>
    /// Whether <paramref name="argument"/> is a <c>decimal</c> or temporal type, whose
    /// descriptor in a specialization's argument list (<c>DecimalType</c>,
    /// <c>DateTimeType</c>) gives no zero value: only a reified argument reads its
    /// <c>*DefaultType</c> twin, which does (#915).
    /// </summary>
    private static bool GivesNoZeroValueAsSpecializationArgument(
        ITypeSymbol argument,
        ZeroValueQueries queries
    ) =>
        queries.MapType(argument)
            is IrPrimitiveTypeRef
            {
                Primitive: IrPrimitive.Decimal
                    or IrPrimitive.DateTime
                    or IrPrimitive.DateTimeOffset
                    or IrPrimitive.DateOnly
                    or IrPrimitive.TimeOnly
                    or IrPrimitive.TimeSpan,
            };

    private static bool HasTargetDefault(IrTypeRef mapped) =>
        IrDefaultValues.KindOf(mapped) is not IrDefaultValueKind.None;

    /// <summary>Whether a transpiled struct has a runtime class that builds its zero value.</summary>
    private static bool HasRuntimeZeroValue(IrNamedTypeSemantics semantics) =>
        semantics.HasZeroValueFactory || semantics.IsDefaultConstructible;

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

        return viaZeroValueFactory && HasRuntimeZeroValue(semantics);
    }

    /// <summary>
    /// Whether the zero value of the nested struct field <paramref name="nested"/>
    /// (declared as <paramref name="declaredNested"/>) sets every one of its fields.
    /// </summary>
    private static bool IsNestedZeroValueSet(
        INamedTypeSymbol nested,
        INamedTypeSymbol declaredNested,
        ZeroValueQueries queries,
        IReadOnlySet<ITypeParameterSymbol>? describedParameters
    ) =>
        UnsetFieldsOf(
            nested,
            queries,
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
