using Metano.Compiler.Analysis;
using Metano.Compiler.Diagnostics;
using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Extraction;

/// <summary>
/// A target-typed <c>default</c> literal and <c>default(T)</c> (#627, #372,
/// #612). Neither carries a surface type: the value depends on the type the
/// compiler converts it to, so every position (a local initializer, a
/// conditional arm, a <c>??</c> operand, an argument, a collection element)
/// resolves it here, through the same policy as the compiler-synthesized
/// defaults of <see cref="DefaultValueLiterals"/>.
/// </summary>
public sealed partial class IrExpressionExtractor
{
    /// <summary>
    /// <c>default</c> of <paramref name="type"/> as IR: the value
    /// <see cref="DefaultValuePolicy.Of"/> picks for it. A type no expression
    /// spells (a struct that declares a constructor, a tuple, a
    /// <c>[StringEnum]</c> without a zero member) reports MS0001 and keeps the opaque <see cref="IrLiteralKind.Default"/>
    /// marker, which a target prints as its own placeholder.
    /// </summary>
    private IrExpression DefaultValueOf(ExpressionSyntax syntax, ITypeSymbol? type)
    {
        if (type is null)
            return new IrLiteral(null, IrLiteralKind.Default);

        if (type is ITypeParameterSymbol { IsReferenceType: false } tp)
            return new IrReifiedDefaultExpression(MapTypeParameterWithScope(tp, syntax));

        if (type.IsReferenceType || IsNullableType(type))
            return new IrLiteral(null, IrLiteralKind.Null);

        var value = DefaultOf(type);

        if (value is IrNewExpression construction && type is INamedTypeSymbol constructed)
            return AsStructZeroValue(syntax, constructed, construction);

        if (value is not null)
            return value;

        if (StructZeroValueOf(syntax, type) is { } zeroValue)
            return zeroValue;

        ReportUnrepresentableDefaultLiteral(syntax, type);

        return new IrLiteral(null, IrLiteralKind.Default);
    }

    /// <summary>
    /// <c>default(S)</c> of a struct that declares a constructor (#802): the
    /// struct's own zero value, where the target declares one
    /// (<see cref="IrExtractionContext.EmitsStructZeroValue"/>). Another target
    /// keeps the placeholder.
    /// </summary>
    private IrExpression? StructZeroValueOf(SyntaxNode syntax, ITypeSymbol type)
    {
        if (
            !_context.EmitsStructZeroValue
            || type is not INamedTypeSymbol named
            || !IrTypeRefMapper.HasZeroValueFactory(named, _target)
        )
            return null;

        var zeroValue = new IrNewExpression(
            IrTypeRefMapper.Map(named, _originResolver, _target),
            [],
            TypeArguments: named.TypeArguments.Length > 0
                ? [.. named.TypeArguments.Select(MapElementType)]
                : null
        )
        {
            IsStructDefault = true,
        };

        return AsStructZeroValue(syntax, named, zeroValue);
    }

    /// <summary>
    /// The zero value of <paramref name="structType"/>, spelled by
    /// <paramref name="zeroValue"/>: the struct's <c>$default</c> factory with the
    /// type arguments it reads (#851) when it takes any, and a report of the
    /// fields it leaves unset.
    /// </summary>
    private IrNewExpression AsStructZeroValue(
        SyntaxNode syntax,
        INamedTypeSymbol structType,
        IrNewExpression zeroValue
    )
    {
        var typeArguments = _context.EmitsStructZeroValue
            ? _context.ReifiedTypeAnalysis.TypeArgumentsForZeroValue(
                structType,
                argument => DescribableTypeArgumentOf(argument, syntax),
                UndescribedTypeArgument
            )
            : null;

        // A struct whose zero value reads type arguments builds it with its
        // `$default` factory even when none is known: its constructor would leave
        // those fields, and the nested structs built from them, unset.
        var viaFactory =
            zeroValue.IsStructDefault
            || typeArguments is not null
            || (
                _context.EmitsStructZeroValue
                && _context.ReifiedTypeAnalysis.ZeroValueTakesTypeArguments(structType)
            );

        var result = zeroValue with
        {
            ReifiedTypeArguments = typeArguments ?? zeroValue.ReifiedTypeArguments,
            IsStructDefault = viaFactory,
        };

        ReportUnsetStructFields(
            syntax,
            structType,
            DescribedParametersOf(structType, typeArguments),
            viaZeroValueFactory: result.IsStructDefault
        );

        return result;
    }

    private static readonly IrUnknownTypeRef UndescribedTypeArgument = new();

    /// <summary>
    /// <c>new S&lt;T&gt;()</c> through C#'s implicit parameterless constructor, as
    /// the struct's zero value when the struct declares a constructor or its zero
    /// value reads a type argument's default (#851): the emitted constructor would
    /// take the type arguments as its first parameter, or leave such a field
    /// unset. <c>null</c> for any other construction, which keeps its own lowering.
    /// </summary>
    private IrExpression? ZeroValueConstructionOf(
        BaseObjectCreationExpressionSyntax creation,
        IMethodSymbol? constructor
    )
    {
        if (
            !_context.EmitsStructZeroValue
            || ReifiedSymbols.ZeroValueConstructionOf(creation, constructor) is not { } structType
            || !(
                IrTypeRefMapper.HasZeroValueFactory(structType, _target)
                || _context.ReifiedTypeAnalysis.ZeroValueTypeParametersOf(structType).Count > 0
            )
        )
            return null;

        return DefaultValueOf(creation, structType);
    }

    /// <summary>
    /// <paramref name="argument"/> with its reified scope, or
    /// <see cref="UndescribedTypeArgument"/> when it reads a type parameter no
    /// descriptor reaches at <paramref name="site"/>: a static property or field
    /// of a generic type reading its own type parameter, or a parameter's default
    /// value, which runs before the trailing descriptor parameters are bound.
    /// </summary>
    private IrTypeRef DescribableTypeArgumentOf(ITypeSymbol argument, SyntaxNode site)
    {
        var enclosing = _semantic.GetEnclosingSymbol(site.SpanStart);
        var inParameterDefault = ReifiedSymbols.IsInParameterDefault(site);

        var describable = ReifiedSymbols
            .CollectTypeParameters(argument)
            .All(tp =>
                !inParameterDefault
                && _context
                    .ReifiedTypeAnalysis.ResolveScope(tp, enclosing, enclosing?.ContainingType)
                    .Scope
                    is not IrTypeParameterScope.None
            );

        return describable ? MapTypeWithReifiedScope(argument, site) : UndescribedTypeArgument;
    }

    /// <summary>
    /// The type parameters of <paramref name="structType"/> whose argument has a
    /// descriptor in <paramref name="typeArguments"/>.
    /// </summary>
    private static IReadOnlySet<ITypeParameterSymbol> DescribedParametersOf(
        INamedTypeSymbol structType,
        IReadOnlyList<IrTypeRef>? typeArguments
    ) =>
        typeArguments is null
            ? new HashSet<ITypeParameterSymbol>(SymbolEqualityComparer.Default)
            : structType
                .OriginalDefinition.TypeParameters.Where(
                    (_, i) => typeArguments[i] is not IrUnknownTypeRef
                )
                .ToHashSet<ITypeParameterSymbol>(SymbolEqualityComparer.Default);

    /// <summary>
    /// <c>default(T)</c> of <paramref name="type"/> as IR through the core's
    /// policy (<see cref="DefaultValuePolicy"/>), or <c>null</c> when no
    /// expression spells it.
    /// </summary>
    internal IrExpression? DefaultOf(ITypeSymbol type) =>
        DefaultValuePolicy.Of(type, BuildOrigin, MapElementType);

    /// <summary>
    /// <see cref="DefaultOf"/>, or the opaque <see cref="IrLiteralKind.Default"/>
    /// marker a target prints as its placeholder when no expression spells it.
    /// </summary>
    private IrExpression DefaultOrMarker(ITypeSymbol type) =>
        DefaultOf(type) ?? new IrLiteral(null, IrLiteralKind.Default);

    private static bool IsNullableType(ITypeSymbol type) =>
        type.NullableAnnotation == NullableAnnotation.Annotated || type.IsNullableValueType();

    /// <summary>
    /// Reports MS0001 when a field of the struct has no target default
    /// (<see cref="DefaultValuePolicy.UnsetFieldsOf"/>), so <c>default(S)</c> does
    /// not give it its C# value.
    /// </summary>
    private void ReportUnsetStructFields(
        SyntaxNode syntax,
        ITypeSymbol type,
        IReadOnlySet<ITypeParameterSymbol> describedParameters,
        bool viaZeroValueFactory
    )
    {
        var unset = DefaultValuePolicy.UnsetFieldsOf(
            type,
            MapElementType,
            describedParameters,
            viaZeroValueFactory
        );

        if (unset.Count == 0)
            return;

        ExtractionDiagnostics.Report(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Warning,
                DiagnosticCodes.UnsupportedFeature,
                $"'default({type.ToDisplayString()})' has no target default for "
                    + $"{(unset.Count == 1 ? "field" : "fields")} "
                    + $"{string.Join(", ", unset.Select(name => $"'{name}'"))}.",
                syntax.GetLocation()
            )
        );
    }

    private static void ReportUnrepresentableDefaultLiteral(SyntaxNode syntax, ITypeSymbol type) =>
        ExtractionDiagnostics.Report(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Warning,
                DiagnosticCodes.UnsupportedFeature,
                $"'default({type.ToDisplayString()})' has no literal in the target: it is left as an "
                    + "unresolved placeholder.",
                syntax.GetLocation()
            )
        );
}
