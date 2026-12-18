using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Metano.Compiler.Extraction;

/// <summary>
/// The span types in value positions (spec 011 FR-059, #730). A span is the value
/// it views: the array it is taken over, or the string a
/// <c>ReadOnlySpan&lt;char&gt;</c> views (<see cref="IrTypeRefMapper"/>), so the
/// implicit conversions C# applies to a span (from <c>T[]</c>, from a
/// <c>string</c>, from <c>Span&lt;T&gt;</c> to <c>ReadOnlySpan&lt;T&gt;</c>) emit
/// nothing.
/// </summary>
public sealed partial class IrExpressionExtractor
{
    private const string CharSpanOverCharsKind = "CharSpanOverChars";

    private const string UnsupportedSpanKind = "UnsupportedSpan";

    /// <summary>
    /// A value C# converts to a <c>ReadOnlySpan&lt;char&gt;</c> from something that is
    /// not a string: a collection expression of chars and strings becomes the string
    /// it holds (its buffer is fresh, so nothing else sees it); any other source (a
    /// <c>char[]</c>, a <c>Span&lt;char&gt;</c>, a <c>stackalloc</c>) is an array, which
    /// cannot be a string without a copy that would stop seeing its writes, so it
    /// reports <c>MS0001</c> and lowers to the throwing placeholder. <c>null</c> for
    /// any other expression.
    /// </summary>
    private IrExpression? CharSpanConversionOf(ExpressionSyntax expression)
    {
        if (CharSpanSourceOf(expression) is not { } source)
            return null;

        if (source is CollectionExpressionSyntax collection && IsStringOfChars(collection))
            return StringOfChars([.. collection.Elements.Select(TextOfCollectionElement)]);

        return ReportUnsupported(
            expression,
            CharSpanOverCharsKind,
            $"'{expression}' views chars that are not a string as a ReadOnlySpan<char>, "
                + "which the target represents as a string: a copy would not see later "
                + "writes to the chars. Pass a string, or keep a Span<char> or a char[]."
        );
    }

    /// <summary>
    /// The expression whose value C# views as a <c>ReadOnlySpan&lt;char&gt;</c> when it
    /// is not a string: <paramref name="expression"/> itself under an implicit
    /// conversion, or the operand of an explicit cast; <c>null</c> otherwise. A
    /// <c>System.MemoryExtensions</c> call owns its receiver and arguments (it
    /// lowers them on the array or reports them itself,
    /// <see cref="RewriteUnloweredSpanCall"/>), except a collection expression,
    /// which is a string on every receiver; a conditional or a switch expression
    /// converts each branch, where each is checked.
    /// </summary>
    private ExpressionSyntax? CharSpanSourceOf(ExpressionSyntax expression)
    {
        if (expression is CastExpressionSyntax cast)
            return CastsCharsToCharSpan(cast) ? cast.Expression : null;

        if (expression is CollectionExpressionSyntax)
            return IsConvertedToCharSpan(expression) ? expression : null;

        var convertsBranches = expression is ConditionalExpressionSyntax or SwitchExpressionSyntax;

        if (convertsBranches || IsMemoryExtensionsOperand(expression))
            return null;

        return ConvertsNonStringCharsToCharSpan(expression) ? expression : null;
    }

    /// <summary>
    /// Whether <paramref name="cast"/> converts to a <c>ReadOnlySpan&lt;char&gt;</c> a
    /// value that is not a string, as <see cref="ConvertsNonStringCharsToCharSpan"/>
    /// answers for an implicit conversion.
    /// </summary>
    private bool CastsCharsToCharSpan(CastExpressionSyntax cast)
    {
        var castsToCharSpan = SpanTypes.IsReadOnlyCharSpan(_semantic.GetTypeInfo(cast).Type);

        if (!castsToCharSpan || IsNullOrDefaultLiteral(cast.Expression))
            return false;

        return !IsStringValued(_semantic.GetTypeInfo(cast.Expression).Type)
            && !ConvertsThroughToolchainOperator(cast);
    }

    private bool IsConvertedToCharSpan(ExpressionSyntax expression) =>
        SpanTypes.IsReadOnlyCharSpan(_semantic.GetTypeInfo(expression).ConvertedType);

    /// <summary>
    /// Whether C# implicitly converts <paramref name="expression"/>, whose value is
    /// not a string, to a <c>ReadOnlySpan&lt;char&gt;</c>. <c>null</c> and
    /// <c>default</c> are the empty span (<see cref="SpanValueOf"/>), a collection
    /// expression of chars is the string it holds, and a conversion operator the
    /// toolchain declares returns a span its own body builds.
    /// </summary>
    private bool ConvertsNonStringCharsToCharSpan(ExpressionSyntax expression)
    {
        var info = _semantic.GetTypeInfo(expression);

        if (!SpanTypes.IsReadOnlyCharSpan(info.ConvertedType) || IsStringValued(info.Type))
            return false;

        return !BuildsAString(expression) && !ConvertsThroughToolchainOperator(expression);
    }

    /// <summary>
    /// Whether <paramref name="expression"/>, converted to a
    /// <c>ReadOnlySpan&lt;char&gt;</c>, lowers to a string: the empty one for
    /// <c>null</c> / <c>default</c>, the chars of a collection expression.
    /// </summary>
    private bool BuildsAString(ExpressionSyntax expression) =>
        IsNullOrDefaultLiteral(expression)
        || (expression is CollectionExpressionSyntax collection && IsStringOfChars(collection));

    /// <summary>
    /// Whether the conversion C# applies to <paramref name="expression"/> (the
    /// explicit one of a cast, else the implicit one) calls an operator the
    /// toolchain declares.
    /// </summary>
    private bool ConvertsThroughToolchainOperator(ExpressionSyntax expression)
    {
        var conversionOperator =
            expression is CastExpressionSyntax
                ? (_semantic.GetOperation(expression) as IConversionOperation)?.OperatorMethod
                : _semantic.GetConversion(expression).MethodSymbol;

        return conversionOperator?.ContainingType is { } owner
            && SymbolHelper.IsToolchainDeclared(owner, _semantic.Compilation.Assembly);
    }

    /// <summary>Whether a value of <paramref name="type"/> is a string on every target.</summary>
    private static bool IsStringValued(ITypeSymbol? type) =>
        type?.SpecialType == SpecialType.System_String || SpanTypes.IsReadOnlyCharSpan(type);

    private static bool IsNullOrDefaultLiteral(ExpressionSyntax expression) =>
        expression.Kind()
            is SyntaxKind.NullLiteralExpression
                or SyntaxKind.DefaultLiteralExpression;

    /// <summary>
    /// Whether <paramref name="expression"/> is the receiver or an argument of a
    /// <c>System.MemoryExtensions</c> call.
    /// </summary>
    private bool IsMemoryExtensionsOperand(ExpressionSyntax expression)
    {
        var operand = OutermostParenthesesOf(expression);

        var call = operand.Parent switch
        {
            ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax invocation } => invocation,
            MemberAccessExpressionSyntax { Parent: InvocationExpressionSyntax invocation } access
                when access.Expression == operand => invocation,
            _ => null,
        };

        return call is not null
            && IsMemoryExtensionsCall(_semantic.GetSymbolInfo(call).Symbol as IMethodSymbol);
    }

    /// <summary>
    /// <paramref name="expression"/> with the parentheses written around it, so
    /// <c>(chars).Contains('a')</c> finds its call.
    /// </summary>
    private static ExpressionSyntax OutermostParenthesesOf(ExpressionSyntax expression)
    {
        var outermost = expression;

        while (outermost.Parent is ParenthesizedExpressionSyntax parentheses)
            outermost = parentheses;

        return outermost;
    }

    /// <summary>
    /// Whether <paramref name="collection"/> holds chars and spread strings only, so
    /// the string it views is their concatenation.
    /// </summary>
    private bool IsStringOfChars(CollectionExpressionSyntax collection) =>
        collection.Elements.All(element =>
            element switch
            {
                ExpressionElementSyntax => true,
                SpreadElementSyntax spread => IsStringValued(
                    _semantic.GetTypeInfo(spread.Expression).Type
                ),
                _ => false,
            }
        );

    private IrExpression TextOfCollectionElement(CollectionElementSyntax element) =>
        element switch
        {
            ExpressionElementSyntax value => Extract(value.Expression),
            SpreadElementSyntax spread => Extract(spread.Expression),
            _ => throw new InvalidOperationException(
                $"A string collection element has unexpected syntax '{element.Kind()}'."
            ),
        };

    /// <summary>
    /// The string C# views as a <c>ReadOnlySpan&lt;char&gt;</c> built from
    /// <paramref name="texts"/>, chars or strings (the expanded call of a <c>params
    /// ReadOnlySpan&lt;char&gt;</c>, a collection expression): one string literal when
    /// every one is a constant, else the texts interpolated in order. The buffer is
    /// fresh, so a string holds what the span sees.
    /// </summary>
    private static IrExpression StringOfChars(IReadOnlyList<IrExpression> texts)
    {
        if (texts.All(IsTextConstant))
            return new IrLiteral(
                string.Concat(texts.Select(text => ((IrLiteral)text).Value)),
                IrLiteralKind.String
            );

        return new IrStringInterpolation([
            .. texts.Select(text => new IrInterpolationExpression(text)),
        ]);
    }

    private static bool IsTextConstant(IrExpression text) =>
        text is IrLiteral { Kind: IrLiteralKind.Char or IrLiteralKind.String, Value: not null };

    /// <summary>
    /// A span the span type itself produces, on every target: the empty span
    /// (<c>Span&lt;T&gt;.Empty</c>, <c>default</c>, <c>null</c>, <c>new Span&lt;T&gt;()</c>)
    /// is the empty string for a <c>ReadOnlySpan&lt;char&gt;</c> and an empty array for
    /// any other span; <c>new Span&lt;T&gt;(array)</c> is the array; any other
    /// construction (over part of an array, a pointer, a reference, or chars that
    /// are not a string for a <c>ReadOnlySpan&lt;char&gt;</c>) reports <c>MS0001</c>
    /// and lowers to the throwing placeholder. <c>==</c> / <c>!=</c> between two
    /// spans compares where they point and their length, which neither two strings
    /// nor two arrays (an empty span over an array is not <c>default</c>) can tell,
    /// so it reports too. <c>null</c> for any other expression.
    /// </summary>
    private IrExpression? SpanValueOf(ExpressionSyntax expression) =>
        expression switch
        {
            _ when EmptySpanTypeOf(expression) is { } empty => EmptySpanOf(empty),
            BinaryExpressionSyntax comparison when ComparesSpans(comparison) =>
                ReportSpanComparison(comparison),
            BaseObjectCreationExpressionSyntax creation
                when _semantic.GetSymbolInfo(creation).Symbol is IMethodSymbol constructor
                    && SpanTypes.IsSpan(constructor.ContainingType) => SpanConstructionOf(
                creation,
                constructor
            ),
            _ => null,
        };

    /// <summary>
    /// The span type whose empty span <paramref name="expression"/> is: a read of
    /// <c>Empty</c>, or a <c>null</c> / <c>default</c> converted or cast to a span;
    /// <c>null</c> for any other expression.
    /// </summary>
    private INamedTypeSymbol? EmptySpanTypeOf(ExpressionSyntax expression) =>
        expression switch
        {
            MemberAccessExpressionSyntax { Name.Identifier.ValueText: nameof(Span<int>.Empty) }
                when _semantic.GetSymbolInfo(expression).Symbol
                    is IPropertySymbol { IsStatic: true, ContainingType: var owner }
                    && SpanTypes.IsSpan(owner) => owner,
            LiteralExpressionSyntax or DefaultExpressionSyntax when IsEmptyValue(expression) =>
                SpanTypeOf(_semantic.GetTypeInfo(expression).ConvertedType),
            CastExpressionSyntax cast when IsEmptyValue(cast.Expression) => SpanTypeOf(
                _semantic.GetTypeInfo(cast).Type
            ),
            _ => null,
        };

    private static INamedTypeSymbol? SpanTypeOf(ITypeSymbol? type) =>
        SpanTypes.IsSpan(type) ? (INamedTypeSymbol)type : null;

    private static bool IsEmptyValue(ExpressionSyntax expression) =>
        expression is DefaultExpressionSyntax || IsNullOrDefaultLiteral(expression);

    private IrExpression EmptySpanOf(INamedTypeSymbol span) =>
        SpanTypes.IsReadOnlyCharSpan(span)
            ? new IrLiteral(string.Empty, IrLiteralKind.String)
            : new IrArrayLiteral(
                [],
                IrTypeRefMapper.Map(span.TypeArguments[0], _originResolver, _target)
            );

    private bool ComparesSpans(BinaryExpressionSyntax comparison) =>
        _semantic.GetSymbolInfo(comparison).Symbol
            is IMethodSymbol { MethodKind: MethodKind.UserDefinedOperator } comparer
        && SpanTypes.IsSpan(comparer.ContainingType);

    private IrUnsupportedExpression ReportSpanComparison(BinaryExpressionSyntax comparison) =>
        ReportUnsupported(
            comparison,
            UnsupportedSpanKind,
            $"'{comparison}' compares where two spans point and their length, which the "
                + "strings or arrays they are cannot tell; compare the elements with "
                + "SequenceEqual."
        );

    /// <summary>
    /// <paramref name="value"/>, which C# converts to a span from a string or an
    /// array that may be <c>null</c>, as the empty span when it is: C# views a
    /// <c>null</c> string or array as the empty span
    /// (<c>ReadOnlySpan&lt;char&gt; r = maybe ? "x" : null;</c> → <c>(…) ?? ""</c>).
    /// Unchanged for any other expression, and for the throwing placeholder of an
    /// unsupported one.
    /// </summary>
    private IrExpression WithEmptySpanForNull(ExpressionSyntax expression, IrExpression value)
    {
        var info = _semantic.GetTypeInfo(expression);

        if (value is IrUnsupportedExpression || !ViewsAsSpan(info))
            return value;

        return info.Nullability.FlowState == NullableFlowState.MaybeNull
            ? EmptyWhenNull(value, (INamedTypeSymbol)info.ConvertedType!)
            : value;
    }

    /// <summary>Whether C# converts a string or an array to a span.</summary>
    private static bool ViewsAsSpan(TypeInfo info) =>
        SpanTypes.IsSpan(info.ConvertedType)
        && info.Type is IArrayTypeSymbol or { SpecialType: SpecialType.System_String };

    /// <summary>
    /// <paramref name="viewed"/>, a string or an array a span views, as the
    /// empty span when the flow state says it may be <c>null</c>.
    /// </summary>
    private IrExpression ViewedValueOf(ExpressionSyntax viewed, INamedTypeSymbol span)
    {
        var value = Extract(viewed);

        if (value is IrUnsupportedExpression)
            return value;

        return _semantic.GetTypeInfo(viewed).Nullability.FlowState == NullableFlowState.MaybeNull
            ? EmptyWhenNull(value, span)
            : value;
    }

    private IrBinaryExpression EmptyWhenNull(IrExpression value, INamedTypeSymbol span) =>
        new(value, IrBinaryOp.NullCoalescing, EmptySpanOf(span));

    /// <summary>
    /// <c>new Span&lt;T&gt;()</c> as the empty span, <c>new Span&lt;T&gt;(array)</c> /
    /// <c>new ReadOnlySpan&lt;T&gt;(array)</c> as the array it views; any other
    /// construction reported.
    /// </summary>
    private IrExpression SpanConstructionOf(
        BaseObjectCreationExpressionSyntax creation,
        IMethodSymbol constructor
    )
    {
        if (constructor.Parameters.IsEmpty)
            return EmptySpanOf(constructor.ContainingType);

        if (ViewsWholeArray(constructor) && creation.ArgumentList?.Arguments is [var array])
            return ViewedValueOf(array.Expression, constructor.ContainingType);

        return ReportUnsupported(
            creation,
            UnsupportedSpanKind,
            $"'{creation}' builds a span the target cannot represent as the value it views "
                + "(a span over part of an array, a pointer or a reference, or a "
                + "ReadOnlySpan<char> over chars that are not a string); the expression "
                + "throws at run time."
        );
    }

    private static bool ViewsWholeArray(IMethodSymbol constructor) =>
        !SpanTypes.IsReadOnlyCharSpan(constructor.ContainingType)
        && constructor.Parameters is [{ Type: IArrayTypeSymbol, RefKind: RefKind.None }];

    /// <summary>
    /// A <c>stackalloc</c> a span takes (<c>Span&lt;int&gt; s = stackalloc int[n]</c>):
    /// a fresh array that only the span sees, so the array is the buffer. With an
    /// initializer it is the array literal of the elements; without one, the array
    /// of the given length filled with the element default, as <c>new T[n]</c> is.
    /// <c>null</c> for a <c>stackalloc</c> a pointer takes, or whose element default
    /// the target cannot share across the slots (a struct), which stays unsupported.
    /// </summary>
    private IrExpression? StackAllocatedSpanOf(ExpressionSyntax expression)
    {
        var element = SpanTypes.ElementTypeOf(_semantic.GetTypeInfo(expression).ConvertedType);

        if (element is null)
            return null;

        var (initializer, size) = StackAllocShapeOf(expression);
        var elementType = IrTypeRefMapper.Map(element, _originResolver, _target);

        if (initializer is not null)
            return new IrArrayLiteral([.. initializer.Expressions.Select(Extract)], elementType);

        if (size is null or OmittedArraySizeExpressionSyntax)
            return null;

        var elementDefault = SizedArrayElementDefault(element, expression);

        if (elementDefault is null || !CanCreateArrayElements(elementDefault))
            return null;

        return new IrArrayCreation(
            elementType,
            Extract(size),
            elementDefault,
            SixtyFourBitKindOf(size),
            IsNonNegativeConstant(size)
        );
    }

    /// <summary>The initializer and the length a <c>stackalloc</c> writes.</summary>
    private static (
        InitializerExpressionSyntax? Initializer,
        ExpressionSyntax? Size
    ) StackAllocShapeOf(ExpressionSyntax expression) =>
        expression switch
        {
            StackAllocArrayCreationExpressionSyntax sized => (
                sized.Initializer,
                sized.Type is ArrayTypeSyntax { RankSpecifiers: [{ Sizes: [var length] }] }
                    ? length
                    : null
            ),
            ImplicitStackAllocArrayCreationExpressionSyntax inferred => (
                inferred.Initializer,
                null
            ),
            _ => (null, null),
        };
}
