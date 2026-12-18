using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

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

    /// <summary>
    /// A value C# converts to a <c>ReadOnlySpan&lt;char&gt;</c> from something that is
    /// not a string: a collection expression of chars becomes the string it holds
    /// (its buffer is fresh, so nothing else sees it); any other source (a
    /// <c>char[]</c>, a <c>Span&lt;char&gt;</c>, a <c>stackalloc</c>) is an array, which
    /// cannot be a string without a copy that would stop seeing its writes, so it
    /// reports <c>MS0001</c> and lowers to the throwing placeholder. <c>null</c> for
    /// any other expression. A <c>System.MemoryExtensions</c> call owns its
    /// receiver and arguments: it lowers them on the array or reports them itself
    /// (<see cref="RewriteUnloweredSpanCall"/>).
    /// </summary>
    private IrExpression? CharSpanConversionOf(ExpressionSyntax expression)
    {
        if (CharSpanSourceOf(expression) is not { } source)
            return null;

        if (source is CollectionExpressionSyntax collection && IsElementList(collection))
            return StringOfChars([
                .. collection
                    .Elements.Cast<ExpressionElementSyntax>()
                    .Select(element => Extract(element.Expression)),
            ]);

        return ReportUnsupported(
            expression,
            CharSpanOverCharsKind,
            $"'{expression}' views chars that are not a string as a ReadOnlySpan<char>, "
                + "which the target represents as a string: a copy would not see later "
                + "writes to the chars. Pass a string, or keep a Span<char> or a char[]."
        );
    }

    /// <summary>
    /// A span the span type itself produces, on every target: <c>Empty</c> is the
    /// empty string for a <c>ReadOnlySpan&lt;char&gt;</c> and an empty array for any
    /// other span; <c>new Span&lt;T&gt;(array)</c> is the array; any other construction
    /// (over part of an array, a pointer, a reference, or chars that are not a string
    /// for a <c>ReadOnlySpan&lt;char&gt;</c>) reports <c>MS0001</c> and lowers to the
    /// throwing placeholder. <c>==</c> / <c>!=</c> between two
    /// <c>ReadOnlySpan&lt;char&gt;</c> compares where they point, not their text, so it
    /// reports too. <c>null</c> for any other expression.
    /// </summary>
    private IrExpression? SpanValueOf(ExpressionSyntax expression) =>
        expression switch
        {
            MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Empty" } access
                when _semantic.GetSymbolInfo(access).Symbol
                    is IPropertySymbol { IsStatic: true } empty
                    && SpanTypes.IsSpan(empty.ContainingType) => EmptySpanOf(empty.ContainingType),
            BinaryExpressionSyntax comparison
                when _semantic.GetSymbolInfo(comparison).Symbol
                    is IMethodSymbol { MethodKind: MethodKind.UserDefinedOperator } op
                    && SpanTypes.IsCharReadOnly(op.ContainingType) => ReportUnsupported(
                comparison,
                UnloweredSpanMemberKind,
                $"'{comparison}' compares where two ReadOnlySpan<char> point, which the "
                    + "strings they are cannot tell; compare their text with SequenceEqual."
            ),
            BaseObjectCreationExpressionSyntax creation
                when _semantic.GetSymbolInfo(creation).Symbol is IMethodSymbol constructor
                    && SpanTypes.IsSpan(constructor.ContainingType) => SpanConstructionOf(
                creation,
                constructor
            ),
            _ => null,
        };

    private IrExpression EmptySpanOf(INamedTypeSymbol span) =>
        SpanTypes.IsCharReadOnly(span)
            ? new IrLiteral(string.Empty, IrLiteralKind.String)
            : new IrArrayLiteral(
                [],
                IrTypeRefMapper.Map(span.TypeArguments[0], _originResolver, _target)
            );

    /// <summary>
    /// <c>new Span&lt;T&gt;(array)</c> / <c>new ReadOnlySpan&lt;T&gt;(array)</c> as the
    /// array it views; any other construction reported.
    /// </summary>
    private IrExpression SpanConstructionOf(
        BaseObjectCreationExpressionSyntax creation,
        IMethodSymbol constructor
    )
    {
        var viewsWholeArray =
            !SpanTypes.IsCharReadOnly(constructor.ContainingType)
            && constructor.Parameters is [{ Type: IArrayTypeSymbol, RefKind: RefKind.None }];

        if (viewsWholeArray && creation.ArgumentList?.Arguments is [var array])
            return Extract(array.Expression);

        return ReportUnsupported(
            creation,
            UnloweredSpanMemberKind,
            $"'{creation}' builds a span the target cannot represent as the value it views "
                + "(a span over part of an array, a pointer or a reference, or a "
                + "ReadOnlySpan<char> over chars that are not a string); the expression "
                + "throws at run time."
        );
    }

    /// <summary>
    /// A <c>stackalloc</c> a span takes (<c>Span&lt;int&gt; s = stackalloc int[n]</c>):
    /// a fresh array that only the span sees, so the array is the buffer. With an
    /// initializer it is the array literal of the elements; without one, the array
    /// of <paramref name="expression"/>'s length filled with the element default, as
    /// <c>new T[n]</c> is. <c>null</c> for a <c>stackalloc</c> a pointer takes, or
    /// whose element default the target cannot share across the slots (a struct),
    /// which stays unsupported.
    /// </summary>
    private IrExpression? StackAllocatedSpanOf(ExpressionSyntax expression)
    {
        var (initializer, size) = expression switch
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

        if (
            SpanTypes.ElementTypeOf(_semantic.GetTypeInfo(expression).ConvertedType)
            is not { } element
        )
            return null;

        var elementType = IrTypeRefMapper.Map(element, _originResolver, _target);

        if (initializer is not null)
            return new IrArrayLiteral([.. initializer.Expressions.Select(Extract)], elementType);

        if (size is null or OmittedArraySizeExpressionSyntax)
            return null;

        return
            SizedArrayElementDefault(element, expression) is { } elementDefault
            && CanCreateArrayElements(elementDefault)
            ? new IrArrayCreation(
                elementType,
                Extract(size),
                elementDefault,
                SixtyFourBitKindOf(size),
                IsNonNegativeConstant(size)
            )
            : null;
    }

    /// <summary>
    /// The expression whose value C# views as a <c>ReadOnlySpan&lt;char&gt;</c> when it
    /// is not a string: <paramref name="expression"/> itself under an implicit
    /// conversion, or the operand of an explicit cast; <c>null</c> otherwise.
    /// </summary>
    private ExpressionSyntax? CharSpanSourceOf(ExpressionSyntax expression)
    {
        var info = _semantic.GetTypeInfo(expression);

        if (expression is CastExpressionSyntax cast && SpanTypes.IsCharReadOnly(info.Type))
            return IsStringValued(_semantic.GetTypeInfo(cast.Expression).Type)
                ? null
                : cast.Expression;

        var convertsToCharSpan =
            SpanTypes.IsCharReadOnly(info.ConvertedType)
            && !IsStringValued(info.Type)
            && !IsNullOrDefaultLiteral(expression)
            && !IsMemoryExtensionsOperand(expression);

        return convertsToCharSpan ? expression : null;
    }

    /// <summary>Whether a value of <paramref name="type"/> is a string on every target.</summary>
    private static bool IsStringValued(ITypeSymbol? type) =>
        type?.SpecialType == SpecialType.System_String || SpanTypes.IsCharReadOnly(type);

    private static bool IsNullOrDefaultLiteral(ExpressionSyntax expression) =>
        expression is LiteralExpressionSyntax literal
        && literal.Kind()
            is SyntaxKind.NullLiteralExpression
                or SyntaxKind.DefaultLiteralExpression;

    /// <summary>
    /// Whether <paramref name="expression"/> is the receiver or an argument of a
    /// <c>System.MemoryExtensions</c> call.
    /// </summary>
    private bool IsMemoryExtensionsOperand(ExpressionSyntax expression)
    {
        var call = expression.Parent switch
        {
            ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax invocation } => invocation,
            MemberAccessExpressionSyntax { Parent: InvocationExpressionSyntax invocation } access
                when access.Expression == expression => invocation,
            _ => null,
        };

        return call is not null
            && IsMemoryExtensionsCall(_semantic.GetSymbolInfo(call).Symbol as IMethodSymbol);
    }

    private static bool IsElementList(CollectionExpressionSyntax collection) =>
        collection.Elements.All(element => element is ExpressionElementSyntax);

    /// <summary>
    /// The string C# views as a <c>ReadOnlySpan&lt;char&gt;</c> built from the chars
    /// <paramref name="elements"/> (the expanded call of a <c>params
    /// ReadOnlySpan&lt;char&gt;</c>, a collection expression): one string literal
    /// when every char is a constant, else the chars interpolated in order. The
    /// buffer is fresh, so a string holds what the span sees.
    /// </summary>
    private static IrExpression StringOfChars(IReadOnlyList<IrExpression> elements)
    {
        if (elements.All(IsCharConstant))
            return new IrLiteral(
                string.Concat(elements.Select(element => ((IrLiteral)element).Value)),
                IrLiteralKind.String
            );

        return new IrStringInterpolation([
            .. elements.Select(element => new IrInterpolationExpression(element)),
        ]);
    }

    private static bool IsCharConstant(IrExpression element) =>
        element is IrLiteral { Kind: IrLiteralKind.Char, Value: char };
}
