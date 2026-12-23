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
    private static readonly IrUnknownTypeRef UndescribedTypeArgument = new();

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
        {
            return new IrReifiedDefaultExpression(DefaultedTypeParameterOf(tp, syntax));
        }

        if (type.IsReferenceType || IsNullableType(type))
            return new IrLiteral(null, IrLiteralKind.Null);

        var value = DefaultOf(type);

        if (value is IrNewExpression construction && type is INamedTypeSymbol constructed)
            return AsStructZeroValue(syntax, constructed, construction);

        if (value is not null)
            return value;

        if (StructZeroValueOf(syntax, type) is { } zeroValue)
            return zeroValue;

        if (!IsErasedByTarget(type))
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
            ? _context.ReifiedTypeAnalysis.TypeArgumentsForZeroValue(structType, argument =>
                DescribableTypeArgumentOf(argument, syntax)
            )
            : null;

        var result = zeroValue with
        {
            ReifiedTypeArguments = typeArguments ?? zeroValue.ReifiedTypeArguments,
            IsStructDefault = SpellsZeroValueThroughFactory(structType, zeroValue),
        };

        var reported = TryReportUnsetStructFields(
            syntax,
            structType,
            DescribedParametersOf(structType, typeArguments),
            viaZeroValueFactory: result.IsStructDefault
        );

        if (!reported)
            ReportZeroValueWithoutContainerArguments(syntax, structType);

        return result;
    }

    /// <summary>
    /// The zero value of a field or auto-property declared without an initializer,
    /// where <c>new S()</c> would not pass the type arguments it holds
    /// (<see cref="ReifiedTypeAnalysisResult.ZeroValueHoldsTypeArguments(INamedTypeSymbol)"/>):
    /// the struct's <c>$default</c> factory with those arguments. <c>null</c> for any
    /// other type, and where an argument has no descriptor at the declaration, which
    /// keeps the construction and its failure when the argument is asked for.
    /// </summary>
    public IrExpression? DeclaredZeroValueOf(SyntaxNode declaration, ITypeSymbol type)
    {
        var analysis = _context.ReifiedTypeAnalysis;

        if (
            !_context.EmitsStructZeroValue
            || type is not INamedTypeSymbol { IsValueType: true } structType
            || !analysis.ZeroValueTakesTypeArguments(structType)
            || !analysis.ZeroValueHoldsTypeArguments(structType)
        )
            return null;

        var typeArguments = analysis.TypeArgumentsForZeroValue(structType, argument =>
            DescribableTypeArgumentOf(argument, declaration)
        );

        if (typeArguments is not null && LacksAReadArgument(structType, typeArguments))
            return null;

        return new IrNewExpression(
            IrTypeRefMapper.Map(structType, _originResolver, _target),
            [],
            TypeArguments: structType.TypeArguments.Length > 0
                ? [.. structType.TypeArguments.Select(MapElementType)]
                : null
        )
        {
            ReifiedTypeArguments = typeArguments,
            IsStructDefault = true,
        };
    }

    private bool LacksAReadArgument(
        INamedTypeSymbol structType,
        IReadOnlyList<IrTypeRef> typeArguments
    )
    {
        var positions = _context.ReifiedTypeAnalysis.ZeroValueArgumentPositionsOf(structType);

        return typeArguments
            .Where((argument, i) => positions[i])
            .Any(argument => ReferenceEquals(argument, UndescribedTypeArgument));
    }

    /// <summary>
    /// Whether the zero value of <paramref name="structType"/> is built by its
    /// <c>$default</c> factory: a struct that declares a constructor already spells
    /// it so (<paramref name="zeroValue"/>), and a struct whose zero value reads type
    /// arguments does even when none is known, as its constructor would leave those
    /// fields, and the nested structs built from them, unset.
    /// </summary>
    private bool SpellsZeroValueThroughFactory(
        INamedTypeSymbol structType,
        IrNewExpression zeroValue
    ) =>
        zeroValue.IsStructDefault
        || (
            _context.EmitsStructZeroValue
            && _context.ReifiedTypeAnalysis.ZeroValueTakesTypeArguments(structType)
        );

    private bool IsErasedByTarget(ITypeSymbol type) =>
        _context.ErasesCancellationToken && AsyncStreamTypes.IsCancellationToken(type);

    /// <summary>
    /// <c>new CancellationToken()</c> is <c>default(CancellationToken)</c>. The
    /// <c>canceled</c> argument has no counterpart and reports MS0001. <c>null</c>
    /// for any other construction.
    /// </summary>
    private IrExpression? CancellationTokenConstructionOf(
        BaseObjectCreationExpressionSyntax creation,
        IMethodSymbol? constructor
    )
    {
        if (
            constructor?.ContainingType is not { } token
            || !AsyncStreamTypes.IsCancellationToken(token)
        )
            return null;

        if (constructor.Parameters.Length == 0)
            return DefaultValueOf(creation, token);

        ReportUnsupportedFeature(
            creation,
            "'new CancellationToken(canceled)' is not supported: use 'CancellationToken.None'."
        );

        return new IrLiteral(null, IrLiteralKind.Default);
    }

    /// <summary>
    /// <c>new S()</c> through C#'s implicit parameterless constructor, as the
    /// struct's zero value when the struct builds it through its <c>$default</c>
    /// factory (<see cref="ReifiedTypeAnalysisResult.BuildsZeroValueThroughFactory"/>):
    /// the emitted constructor would take the declared constructor's parameters, or
    /// leave a field the zero value reads unset. <c>null</c> for any other
    /// construction, which keeps its own lowering.
    /// </summary>
    private IrExpression? ZeroValueConstructionOf(
        BaseObjectCreationExpressionSyntax creation,
        IMethodSymbol? constructor
    )
    {
        if (!_context.EmitsStructZeroValue)
            return null;

        if (ReifiedSymbols.ImplicitZeroValueStructOf(creation, constructor) is not { } structType)
            return null;

        if (!_context.ReifiedTypeAnalysis.BuildsZeroValueThroughFactory(structType, _target))
            return null;

        return DefaultValueOf(creation, structType);
    }

    /// <summary>
    /// <paramref name="argument"/> with its reified scope, or
    /// <see cref="UndescribedTypeArgument"/> when no descriptor of it reaches
    /// <paramref name="site"/>: a type parameter may have no descriptor in scope
    /// (<see cref="IsDescriptorInScopeAt"/>).
    /// </summary>
    private IrTypeRef DescribableTypeArgumentOf(ITypeSymbol argument, SyntaxNode site)
    {
        var describable = ReifiedSymbols
            .CollectTypeParameters(argument)
            .All(tp => IsDescriptorInScopeAt(tp, site));

        return describable ? MapTypeWithReifiedScope(argument, site) : UndescribedTypeArgument;
    }

    /// <summary>
    /// The <c>T</c> of a <c>default(T)</c>. In a nested type, a <c>T</c> of a containing
    /// type that carries its arguments is a read of a descriptor nothing there holds, in a
    /// static member too: the zero value of the argument is known to C#, and <c>null</c>
    /// is not it. A <c>T</c> nothing carries defaults to <c>null</c> everywhere.
    /// </summary>
    private IrTypeParameterRef DefaultedTypeParameterOf(
        ITypeParameterSymbol parameter,
        SyntaxNode site
    )
    {
        var reference = MapTypeParameterWithScope(parameter, site);

        if (
            parameter.DeclaringType is not { } declaringType
            || _semantic.GetEnclosingSymbol(site.SpanStart) is not { } enclosing
            || !ReifiedSymbols.IsContainerParameterOf(parameter, enclosing)
        )
            return reference;

        if (!_context.ReifiedTypeAnalysis.CarriesTypeArguments(declaringType))
            // A type carrying nothing has no descriptor to miss: `null` is the answer.
            return reference with { Unheld = null };

        return reference with
        {
            Unheld = UnheldTypeParameterOf(
                parameter,
                IrUnheldTypeParameterCause.ContainingType,
                enclosing,
                site
            ),
        };
    }

    /// <summary>
    /// Whether <paramref name="parameter"/>'s descriptor is in scope at
    /// <paramref name="site"/>: reified there, which a container's parameter never is in
    /// a nested type, and outside a parameter's default value (which runs before the
    /// trailing descriptor parameters are bound).
    /// </summary>
    private bool IsDescriptorInScopeAt(ITypeParameterSymbol parameter, SyntaxNode site)
    {
        if (ReifiedSymbols.IsInParameterDefault(site))
            return false;

        var enclosing = _semantic.GetEnclosingSymbol(site.SpanStart);

        var (scope, cause) = _context.ReifiedTypeAnalysis.ResolveScope(parameter, enclosing);

        // An extension block's or a plain object's own member asks, and is reported where the
        // read would be written.
        return cause switch
        {
            null => scope is not IrTypeParameterScope.None,
            IrUnheldTypeParameterCause.ContainingType => false,
            _ => true,
        };
    }

    /// <summary>
    /// The type parameters of <paramref name="structType"/>, its generic containers'
    /// included (#911), whose argument has a descriptor in
    /// <paramref name="typeArguments"/>.
    /// </summary>
    private static IReadOnlySet<ITypeParameterSymbol> DescribedParametersOf(
        INamedTypeSymbol structType,
        IReadOnlyList<IrTypeRef>? typeArguments
    ) =>
        typeArguments is null
            ? new HashSet<ITypeParameterSymbol>(SymbolEqualityComparer.Default)
            : GenericContainers
                .DeclaredTypeParametersOf(structType.OriginalDefinition)
                .Where((_, i) => typeArguments[i] is not IrUnknownTypeRef)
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
    /// not give it its C# value. <c>false</c> when the struct has no such field.
    /// </summary>
    private bool TryReportUnsetStructFields(
        SyntaxNode syntax,
        ITypeSymbol type,
        IReadOnlySet<ITypeParameterSymbol> describedParameters,
        bool viaZeroValueFactory
    )
    {
        var unset = DefaultValuePolicy.UnsetFieldsOf(
            type,
            new ZeroValueQueries(MapElementType, CarriesContainerArguments),
            describedParameters,
            viaZeroValueFactory
        );

        if (unset.Count == 0)
            return false;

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

        return true;
    }

    /// <summary>
    /// Reports MS0001 for a zero value of <paramref name="structType"/> built in a nested
    /// type over a containing type's parameter: nothing there holds its descriptor, so the
    /// value is built without it and throws when asked. A warning, not MS0054: it is
    /// <c>null</c>-correct for a reference type, and a program that never asks runs.
    /// </summary>
    private void ReportZeroValueWithoutContainerArguments(
        SyntaxNode syntax,
        INamedTypeSymbol structType
    )
    {
        if (
            !_context.EmitsStructZeroValue
            || _semantic.GetEnclosingSymbol(syntax.SpanStart) is not { } enclosing
        )
            return;

        var missing = _context
            .ReifiedTypeAnalysis.ZeroValueArgumentsOf(structType)
            .SelectMany(ReifiedSymbols.CollectTypeParameters)
            .FirstOrDefault(tp => ReifiedSymbols.IsContainerParameterOf(tp, enclosing));

        if (missing is null)
            return;

        ExtractionDiagnostics.Report(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Warning,
                DiagnosticCodes.UnsupportedFeature,
                $"'default({structType.ToDisplayString()})' is built without the descriptor of "
                    + $"'{missing.Name}', a type parameter of a containing type: asking the value "
                    + "for it throws.",
                syntax.GetLocation()
            )
        );
    }

    /// <summary>
    /// Whether the descriptor of <paramref name="structType"/> carries its generic
    /// containers' type arguments: a struct of this compilation that does not carry
    /// its own (<see cref="ZeroValueQueries.CarriesContainerArguments"/>). A carrying
    /// struct is specialized over its own arguments only, so the runtime's
    /// <c>specialize</c> (<c>system/reflection/specialize.ts</c>) reads the containers'
    /// positions of its descriptor as <c>UnknownType</c>, and a default value cannot read
    /// them.
    /// </summary>
    private bool CarriesContainerArguments(INamedTypeSymbol structType) =>
        SymbolEqualityComparer.Default.Equals(
            structType.ContainingAssembly,
            _semantic.Compilation.Assembly
        ) && !_context.ReifiedTypeAnalysis.CarriesTypeArguments(structType);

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
