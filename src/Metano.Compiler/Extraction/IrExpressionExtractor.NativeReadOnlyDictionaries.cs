using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Metano.Compiler.Extraction;

/// <summary>
/// A target that keeps a native map (Dart, spec 011 D28) spells
/// <c>ReadOnlyDictionary&lt;K, V&gt;</c> and <c>FrozenDictionary&lt;K, V&gt;</c>
/// as that map, which takes writes and is one type for every
/// dictionary. Reported as MS0001, so nothing is emitted for them unnoticed:
/// <list type="bullet">
///   <item>a member the target says it does not answer
///   (<see cref="IrExtractionContext.NativeReadOnlyDictionaryMemberSupport"/>),
///   a construction, or a use of an iterate-only member as anything else;</item>
///   <item>a type test, cast or pattern naming one of the two types, which the
///   native map would pass for any dictionary ("indistinguishable");</item>
///   <item>anything that views one of them, or one inside another type, as
///   <c>IDictionary&lt;K, V&gt;</c> or
///   <c>ICollection&lt;KeyValuePair&lt;K, V&gt;&gt;</c> (a conversion, a
///   <c>??</c>, a typed <c>foreach</c>, a binding pattern, a type parameter
///   constraint), whose writes would reach the map where .NET throws
///   <c>NotSupportedException</c>.</item>
/// </list>
/// A target that sets no port is left alone.
/// </summary>
public sealed partial class IrExpressionExtractor
{
    private const string NativeReadOnlyDictionaryUse = "NativeReadOnlyDictionary";
    private const string LengthMemberName = "Length";

    private const string IndistinguishableTypeTestReason =
        "at run time they cannot be told apart from any other map.";

    private IrExpression? UnsupportedNativeReadOnlyDictionaryUse(ExpressionSyntax expression)
    {
        if (_context.NativeReadOnlyDictionaryMemberSupport is not { } supportOf)
            return null;

        var reason = IndistinguishableTypeTestReasonOf(expression)
            ?? UnsupportedMemberReasonOf(expression, supportOf)
            ?? WritableViewReasonOf(expression);

        return reason is null
            ? null
            : ReportUnsupported(
                expression,
                NativeReadOnlyDictionaryUse,
                NativeDictionaryMessage(expression, reason)
            );
    }

    /// <summary>
    /// Reports a pattern that tests for one of the two types, or that binds one
    /// of them as a writable interface.
    /// </summary>
    private void ReportNativeDictionaryPattern(PatternSyntax pattern)
    {
        // No semantic lookup per pattern for a target without the port.
        if (
            _context.NativeReadOnlyDictionaryMemberSupport is null
            || _semantic.GetOperation(pattern) is not IPatternOperation operation
        )
            return;

        var tested = MatchedType(pattern);

        ReportIndistinguishableNativeDictionaryTest(pattern, tested, operation.InputType);

        if (BindsAVariable(operation) && ViewsAsWritable(operation.InputType, tested))
            ReportUnsupportedFeature(
                pattern,
                NativeDictionaryMessage(pattern, WritableViewReason(tested!))
            );
    }

    /// <summary>
    /// Reports <paramref name="test"/> of a value of static type
    /// <paramref name="input"/> against <paramref name="tested"/> when only the
    /// run-time type could answer it and it names one of the two types.
    /// </summary>
    private void ReportIndistinguishableNativeDictionaryTest(
        SyntaxNode test,
        ITypeSymbol? tested,
        ITypeSymbol? input
    )
    {
        if (
            _context.NativeReadOnlyDictionaryMemberSupport is null
            || !IsIndistinguishableTest(tested, input)
        )
            return;

        ReportUnsupportedFeature(
            test,
            NativeDictionaryMessage(test, IndistinguishableTypeTestReason)
        );
    }

    private string? IndistinguishableTypeTestReasonOf(ExpressionSyntax expression)
    {
        // A null literal has no type to test, and a user-defined cast runs its operator.
        if (
            TypeTestOf(expression) is not var (operand, type)
            || _semantic.GetTypeInfo(operand).Type is not { } operandType
            || IsUserDefinedConversion(expression)
        )
            return null;

        return IsIndistinguishableTest(_semantic.GetTypeInfo(type).Type, operandType)
            ? IndistinguishableTypeTestReason
            : null;
    }

    private bool IsIndistinguishableTest(ITypeSymbol? tested, ITypeSymbol? input) =>
        MentionsReadOnlyOrFrozenDictionary(tested)
        && !PatternTypeSatisfaction.IsSatisfied(_semantic.Compilation, input, tested);

    private bool IsUserDefinedConversion(ExpressionSyntax expression) =>
        _semantic.GetOperation(expression)
            is IConversionOperation { Conversion.IsUserDefined: true };

    private string? WritableViewReasonOf(ExpressionSyntax expression) =>
        ConversionsOf(expression)
            .Concat(BoundConstraintsOf(expression))
            .Where(view => ViewsAsWritable(view.Source, view.Target))
            .Select(view => WritableViewReason(view.Target))
            .FirstOrDefault();

    /// <summary>
    /// The types <paramref name="expression"/>'s value goes from and to: a cast,
    /// an implicit conversion, the left side of <c>??</c>, and the elements a
    /// typed <c>foreach</c> reads, conditional-receiver conversions, and spread-element conversions.
    /// </summary>
    private IEnumerable<(ITypeSymbol Source, ITypeSymbol Target)> ConversionsOf(
        ExpressionSyntax expression
    )
    {
        var operation = _semantic.GetOperation(expression);

        if (
            operation is IConversionOperation
            {
                IsImplicit: false,
                Operand.Type: { } source,
                Type: { } target
            }
        )
            yield return (source, target);

        var conversionTypes = operation?.Parent switch
        {
            IConversionOperation { IsImplicit: true } conversion => (
                operation.Type,
                conversion.Type
            ),
            ICoalesceOperation coalesce when coalesce.Value == operation => (
                operation.Type,
                coalesce.Type
            ),
            _ => (null, null),
        };

        if (conversionTypes is ({ } from, { } to))
            yield return (from, to);

        foreach (var conversion in ConditionalReceiverConversionsOf(operation))
            yield return conversion;

        if (ForEachElementConversionOf(expression) is { } elementConversion)
            yield return elementConversion;

        if (SpreadElementConversionOf(expression) is { } spreadConversion)
            yield return spreadConversion;
    }

    private (ITypeSymbol Source, ITypeSymbol Target)? SpreadElementConversionOf(
        ExpressionSyntax expression
    ) =>
        expression.Parent is SpreadElementSyntax spread && spread.Expression == expression
            ? SpreadElementTypesOf(spread)
            : null;

    private (ITypeSymbol Source, ITypeSymbol Target)? ForEachElementConversionOf(
        ExpressionSyntax expression
    )
    {
        if (expression.Parent is not ForEachStatementSyntax loop || loop.Expression != expression)
            return null;

        return
            (
                _semantic.GetForEachStatementInfo(loop).ElementType,
                _semantic.GetDeclaredSymbol(loop)?.Type
            )
                is ({ } element, { } declared)
            ? (element, declared)
            : null;
    }

    private string? UnsupportedMemberReasonOf(
        ExpressionSyntax expression,
        Func<ISymbol, NativeMemberSupport> supportOf
    )
    {
        var operation = UnsupportedReadOnlyDictionaryOperationOf(expression, supportOf);

        return operation is null ? null : $"{operation} has no counterpart.";
    }

    private string? UnsupportedReadOnlyDictionaryOperationOf(
        ExpressionSyntax expression,
        Func<ISymbol, NativeMemberSupport> supportOf
    ) =>
        expression switch
        {
            BaseObjectCreationExpressionSyntax creation => ConstructedReadOnlyDictionaryOf(
                _semantic.GetTypeInfo(creation).Type,
                "constructor"
            ),
            CollectionExpressionSyntax collection => ConstructedReadOnlyDictionaryOf(
                (_semantic.GetOperation(collection) as ICollectionExpressionOperation)?.Type
                    ?? _semantic.GetTypeInfo(collection).ConvertedType,
                "collection expression"
            ),
            InvocationExpressionSyntax invocation => UnsupportedReadOnlyDictionaryMethodOf(
                invocation,
                supportOf
            ),
            MemberAccessExpressionSyntax or IdentifierNameSyntax or MemberBindingExpressionSyntax =>
                UnsupportedReadOnlyDictionaryPropertyOf(expression, supportOf),
            _ => null,
        };

    private string? UnsupportedReadOnlyDictionaryMethodOf(
        InvocationExpressionSyntax invocation,
        Func<ISymbol, NativeMemberSupport> supportOf
    )
    {
        if (_semantic.GetSymbolInfo(invocation).Symbol is not IMethodSymbol method)
            return null;

        if (!IsReadOnlyOrFrozenDictionaryOrFactory(DictionaryTypeOf(method, invocation)))
            return null;

        return supportOf(method.OriginalDefinition) is NativeMemberSupport.None
            ? $"'{method.Name}'"
            : null;
    }

    /// <summary>
    /// The type a call is a use of. An extension is declared on
    /// <c>CollectionExtensions</c>, so the dictionary is what it returns
    /// (<c>AsReadOnly</c>) or what it reads (<c>GetValueOrDefault</c>).
    /// </summary>
    private ITypeSymbol? DictionaryTypeOf(
        IMethodSymbol method,
        InvocationExpressionSyntax invocation
    )
    {
        if (
            method.ContainingType.GetStableFullName()
            != CollectionKindResolver.CollectionExtensionsName
        )
            return method.ContainingType;

        return method.Name switch
        {
            "AsReadOnly" => method.ReturnType,
            "GetValueOrDefault" => ReceiverTypeOf(invocation),
            _ => method.ContainingType,
        };
    }

    private string? UnsupportedReadOnlyDictionaryPropertyOf(
        ExpressionSyntax expression,
        Func<ISymbol, NativeMemberSupport> supportOf
    )
    {
        if (
            _semantic.GetSymbolInfo(expression).Symbol
                is not IPropertySymbol { IsIndexer: false } property
            || !IsReadOnlyOrFrozenDictionary(property.ContainingType)
        )
            return null;

        return supportOf(property.OriginalDefinition) switch
        {
            NativeMemberSupport.None => $"'{property.Name}'",
            NativeMemberSupport.IterationOnly when !IsReadAsIterable(expression) =>
                $"'{property.Name}' used other than by a foreach or {LengthMemberName}",
            _ => null,
        };
    }

    private void ReportNativeDictionaryPropertySubpattern(IReadOnlyList<SimpleNameSyntax> segments)
    {
        if (_context.NativeReadOnlyDictionaryMemberSupport is not { } supportOf)
            return;

        for (var index = 0; index < segments.Count; index++)
        {
            var segment = segments[index];

            if (
                _semantic.GetSymbolInfo(segment).Symbol is not IPropertySymbol property
                || !IsReadOnlyOrFrozenDictionary(property.ContainingType)
            )
                continue;

            var support = supportOf(property.OriginalDefinition);

            var nextIsLength =
                index + 1 < segments.Count
                && segments[index + 1].Identifier.ValueText == LengthMemberName;

            if (IsUnsupportedSubpatternSupport(support, nextIsLength))
                ReportUnsupportedFeature(
                    segment,
                    NativeDictionaryMessage(
                        segment,
                        $"'{property.Name}' has no counterpart in this property pattern."
                    )
                );
        }
    }

    private static bool IsUnsupportedSubpatternSupport(
        NativeMemberSupport support,
        bool nextIsLength
    ) =>
        support is NativeMemberSupport.None
        || (support is NativeMemberSupport.IterationOnly && !nextIsLength);

    /// <summary>
    /// The receiver's type however the call is written (reduced, static,
    /// named arguments), before its conversion to the parameter type.
    /// </summary>
    private ITypeSymbol? ReceiverTypeOf(InvocationExpressionSyntax invocation)
    {
        var receiver = (_semantic.GetOperation(invocation) as IInvocationOperation)
            ?.Arguments.FirstOrDefault(argument => argument.Parameter?.Ordinal == 0)
            ?.Value;

        return receiver is IConversionOperation conversion
            ? conversion.Operand.Type
            : receiver?.Type;
    }

    private static string NativeDictionaryMessage(SyntaxNode use, string reason) =>
        $"'{use}' is not supported for this target, which keeps its native map for "
        + $"ReadOnlyDictionary and FrozenDictionary: {reason}";

    private static IEnumerable<(
        ITypeSymbol Source,
        ITypeSymbol Target
    )> ConditionalReceiverConversionsOf(IOperation? operation)
    {
        var receivers = operation switch
        {
            IInvocationOperation invocation => invocation
                .Arguments.Select(argument => argument.Value)
                .Prepend(invocation.Instance),
            IPropertyReferenceOperation property => [property.Instance],
            _ => Enumerable.Empty<IOperation?>(),
        };

        foreach (var receiver in receivers)
        {
            if (
                receiver is IConversionOperation
                {
                    Operand: IConditionalAccessInstanceOperation { Type: { } source },
                    Type: { } target
                }
            )
                yield return (source, target);
        }
    }

    private static (ExpressionSyntax Operand, TypeSyntax Type)? TypeTestOf(
        ExpressionSyntax expression
    ) =>
        expression switch
        {
            CastExpressionSyntax cast => (cast.Expression, cast.Type),
            BinaryExpressionSyntax
            {
                RawKind: (int)SyntaxKind.IsExpression or (int)SyntaxKind.AsExpression,
                Right: TypeSyntax type,
            } test => (test.Left, type),
            _ => null,
        };

    private static string? ConstructedReadOnlyDictionaryOf(ITypeSymbol? type, string form) =>
        IsReadOnlyOrFrozenDictionary(type) ? $"the '{type!.Name}' {form}" : null;

    /// <summary>
    /// Whether a foreach or a count is all that reads <paramref name="expression"/>:
    /// a native map's iterable of keys or values answers both.
    /// </summary>
    private static bool IsReadAsIterable(ExpressionSyntax expression)
    {
        var read = expression;

        while (read.Parent is ParenthesizedExpressionSyntax parenthesized)
            read = parenthesized;

        return read.Parent switch
        {
            CommonForEachStatementSyntax loop => loop.Expression == read,
            MemberAccessExpressionSyntax member => member.Expression == read
                && member.Name.Identifier.ValueText == LengthMemberName,
            _ => false,
        };
    }

    private static bool IsReadOnlyOrFrozenDictionaryOrFactory(ITypeSymbol? type) =>
        IsReadOnlyOrFrozenDictionary(type)
        || type?.GetStableFullName() == CollectionKindResolver.FrozenDictionaryFactoryName;

    private static bool IsReadOnlyOrFrozenDictionary(ITypeSymbol? type) =>
        KindOf(type) is IrCollectionKind.ReadOnlyDictionary or IrCollectionKind.FrozenDictionary;

    /// <summary>
    /// Whether <paramref name="type"/> is one of the two, or is built over one
    /// (<c>List&lt;FrozenDictionary&lt;K, V&gt;&gt;</c>, an array of them).
    /// </summary>
    private static bool MentionsReadOnlyOrFrozenDictionary(ITypeSymbol? type) =>
        type switch
        {
            IArrayTypeSymbol array => MentionsReadOnlyOrFrozenDictionary(array.ElementType),
            INamedTypeSymbol named => IsReadOnlyOrFrozenDictionary(named)
                || named.TypeArguments.Any(MentionsReadOnlyOrFrozenDictionary)
                || MentionsReadOnlyOrFrozenDictionary(named.ContainingType),
            _ => false,
        };

    /// <summary>
    /// Whether viewing a <paramref name="source"/> as
    /// <paramref name="target"/> lets one of the two types be written, itself or
    /// as an element of it (<c>List&lt;ReadOnlyDictionary&lt;K, V&gt;&gt;</c>
    /// read as <c>IEnumerable&lt;IDictionary&lt;K, V&gt;&gt;</c>).
    /// </summary>
    private static bool ViewsAsWritable(ITypeSymbol? source, ITypeSymbol? target)
    {
        if (source is null || target is null)
            return false;

        if (IsReadOnlyOrFrozenDictionary(source))
            return IsWritableDictionaryInterface(target);

        if (source is IArrayTypeSymbol array)
            return ViewsAsWritable(array.ElementType, SequenceElementOf(target));

        if (target is not INamedTypeSymbol view || ImplementationOf(source, view) is not { } held)
            return false;

        return held
            .TypeArguments.Zip(view.TypeArguments)
            .Any(pair => ViewsAsWritable(pair.First, pair.Second));
    }

    /// <summary>The element of an array or of a one-argument sequence interface.</summary>
    private static ITypeSymbol? SequenceElementOf(ITypeSymbol sequence) =>
        sequence switch
        {
            IArrayTypeSymbol array => array.ElementType,
            INamedTypeSymbol { TypeArguments: [var element] } => element,
            _ => null,
        };

    /// <summary>
    /// <paramref name="source"/>, or the interface it implements, of the same
    /// definition as <paramref name="view"/>.
    /// </summary>
    private static INamedTypeSymbol? ImplementationOf(ITypeSymbol source, INamedTypeSymbol view) =>
        source
            .AllInterfaces.Prepend(source as INamedTypeSymbol)
            .FirstOrDefault(candidate =>
                SymbolEqualityComparer.Default.Equals(
                    candidate?.OriginalDefinition,
                    view.OriginalDefinition
                )
            );

    private static bool BindsAVariable(IPatternOperation pattern) =>
        pattern
            is IDeclarationPatternOperation { DeclaredSymbol: not null }
                or IRecursivePatternOperation { DeclaredSymbol: not null };

    private static string WritableViewReason(ITypeSymbol view) =>
        $"viewed as '{view.ToDisplayString()}', the map takes writes where .NET throws "
        + "NotSupportedException.";

    private static bool IsWritableDictionaryInterface(ITypeSymbol type) =>
        KindOf(type) is IrCollectionKind.IDictionary or IrCollectionKind.ICollection;
}
