using System.Collections.Frozen;
using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Metano.Compiler.Extraction;

/// <summary>
/// The loud subset of <c>ReadOnlyDictionary&lt;K, V&gt;</c> and
/// <c>FrozenDictionary&lt;K, V&gt;</c> for a target that keeps native
/// collections (Dart, #416). Both are a native <c>Map</c> there, so only the
/// reads a <c>Map</c> answers alike lower: <see cref="NativeMapMembers"/> and
/// the indexer. A <c>FrozenDictionary</c>'s <c>Keys</c> / <c>Values</c> are an
/// <c>ImmutableArray</c>, which a <c>Map</c> only offers as an iterable, so
/// they lower as a <c>foreach</c> source or for their <c>Length</c> alone. Building one (a constructor, a collection expression, a
/// factory, <c>AsReadOnly</c>) or any other member would silently give a
/// mutable map, or name a type Dart does not have, so it reports
/// <c>MS0001</c>. A member listed here needs a Dart form in the mappings of
/// <c>ReadOnlyCollections.cs</c> / <c>FrozenCollections.cs</c>.
/// </summary>
public sealed partial class IrExpressionExtractor
{
    private static readonly string[] NativeMapMembers = ["Count", "ContainsKey", "Keys", "Values"];

    private static readonly FrozenSet<string> ReadOnlyOrFrozenDictionaryTypes = new[]
    {
        "System.Collections.ObjectModel.ReadOnlyDictionary`2",
        "System.Collections.Frozen.FrozenDictionary`2",
        "System.Collections.Frozen.FrozenDictionary",
    }.ToFrozenSet(StringComparer.Ordinal);

    private IrExpression? UnsupportedNativeReadOnlyDictionaryUse(ExpressionSyntax expression)
    {
        if (!_context.KeepsNativeCollections)
            return null;

        var operation = UnmappedReadOnlyDictionaryOperationOf(expression);

        return operation is null
            ? null
            : ReportUnsupported(
                expression,
                "NativeReadOnlyDictionary",
                $"'{expression}' is not supported for this target, which keeps a native Map for "
                    + $"ReadOnlyDictionary and FrozenDictionary: {operation} has no counterpart. "
                    + $"Only {string.Join(", ", NativeMapMembers)} and the indexer are supported, "
                    + "the Keys and Values of a FrozenDictionary as iterables only."
            );
    }

    /// <summary>The use in <paramref name="expression"/> that a native map lacks, or <c>null</c>.</summary>
    private string? UnmappedReadOnlyDictionaryOperationOf(ExpressionSyntax expression) =>
        expression switch
        {
            BaseObjectCreationExpressionSyntax => ConstructedReadOnlyDictionaryOf(
                _semantic.GetTypeInfo(expression).Type,
                "constructor"
            ),
            CollectionExpressionSyntax => ConstructedReadOnlyDictionaryOf(
                _semantic.GetTypeInfo(expression).ConvertedType,
                "collection expression"
            ),
            InvocationExpressionSyntax invocation => UnmappedReadOnlyDictionaryMethodOf(invocation),
            MemberAccessExpressionSyntax or IdentifierNameSyntax =>
                UnmappedReadOnlyDictionaryPropertyOf(expression),
            _ => null,
        };

    private string? UnmappedReadOnlyDictionaryMethodOf(InvocationExpressionSyntax invocation)
    {
        if (_semantic.GetSymbolInfo(invocation).Symbol is not IMethodSymbol method)
            return null;

        var isUnmapped = method.Name switch
        {
            "AsReadOnly" => IsReadOnlyOrFrozenDictionaryType(method.ReturnType),
            "GetValueOrDefault" => IsReadOnlyOrFrozenDictionaryType(ReceiverTypeOf(invocation)),
            _ => !NativeMapMembers.Contains(method.Name)
                && IsReadOnlyOrFrozenDictionaryType(method.ContainingType),
        };

        return isUnmapped ? $"'{method.Name}'" : null;
    }

    private string? UnmappedReadOnlyDictionaryPropertyOf(ExpressionSyntax expression)
    {
        if (
            _semantic.GetSymbolInfo(expression).Symbol is not IPropertySymbol property
            || property.IsIndexer
            || !IsReadOnlyOrFrozenDictionaryType(property.ContainingType)
        )
            return null;

        if (!NativeMapMembers.Contains(property.Name))
            return $"'{property.Name}'";

        return IsFrozenArray(property) && !IsReadAsIterable(expression)
            ? $"'{property.Name}' used other than by a foreach or Length"
            : null;
    }

    /// <summary>
    /// The type an extension call reads from: its argument for the first
    /// parameter, however the call is written (reduced, static, named).
    /// </summary>
    private ITypeSymbol? ReceiverTypeOf(InvocationExpressionSyntax invocation)
    {
        var arguments = (_semantic.GetOperation(invocation) as IInvocationOperation)?.Arguments;
        var source = arguments?.FirstOrDefault(a => a.Parameter?.Ordinal == 0)?.Value;

        return source is IConversionOperation conversion ? conversion.Operand.Type : source?.Type;
    }

    /// <summary>
    /// Whether a native map's <c>keys</c> / <c>values</c> iterable answers the
    /// use of <paramref name="expression"/> alike: a <c>foreach</c> over it, or
    /// its <c>Length</c>.
    /// </summary>
    private bool IsReadAsIterable(ExpressionSyntax expression)
    {
        SyntaxNode source = expression;

        while (source.Parent is ParenthesizedExpressionSyntax parenthesized)
            source = parenthesized;

        return source.Parent switch
        {
            CommonForEachStatementSyntax loop => loop.Expression == source,
            MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText == "Length",
            _ => false,
        };
    }

    private static string? ConstructedReadOnlyDictionaryOf(ITypeSymbol? type, string form) =>
        type is not null && IsReadOnlyOrFrozenDictionaryType(type)
            ? $"the '{type.Name}' {form}"
            : null;

    private static bool IsFrozenArray(IPropertySymbol property) =>
        property.ContainingType.Name == "FrozenDictionary" && property.Name is "Keys" or "Values";

    /// <summary>
    /// Whether <paramref name="type"/> is <c>ReadOnlyDictionary</c> or
    /// <c>FrozenDictionary</c>, the static factory class of the latter included.
    /// </summary>
    private static bool IsReadOnlyOrFrozenDictionaryType(ITypeSymbol? type) =>
        type is INamedTypeSymbol { ContainingType: null } named
        && ReadOnlyOrFrozenDictionaryTypes.Contains(
            $"{named.ContainingNamespace.ToDisplayString()}.{named.MetadataName}"
        );
}
