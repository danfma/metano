using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Extraction;

/// <summary>
/// The user-defined conversion operators C# applies to the elements of a tuple or of a
/// spread. Roslyn does not put them on an expression, and the IR keeps the elements as they
/// are, so the target is asked whether that does harm
/// (<see cref="IrExtractionContext.UnappliedOperatorDiagnostic"/>). The elements of a tuple
/// literal are not covered here: C# converts them where they are written.
/// </summary>
public sealed partial class IrExpressionExtractor
{
    private void ReportImplicitTupleElementOperators(ExpressionSyntax expression)
    {
        if (expression is TupleExpressionSyntax || IsConversionWrapper(expression))
            return;

        var typeInfo = _semantic.GetTypeInfo(expression);

        ReportTupleElementOperators(typeInfo.Type, typeInfo.ConvertedType, expression);
    }

    /// <summary>
    /// The operators of a conversion from one tuple type to another, at any depth; nothing
    /// when either type is not a tuple.
    /// </summary>
    private void ReportTupleElementOperators(
        ITypeSymbol? source,
        ITypeSymbol? destination,
        SyntaxNode site
    )
    {
        if (
            _context.UnappliedOperatorDiagnostic is null
            || TupleTypeOf(source) is not { } from
            || TupleTypeOf(destination) is not { } to
        )
            return;

        foreach (var (fromElement, toElement) in from.TupleElements.Zip(to.TupleElements))
            ReportElementOperator(fromElement.Type, toElement.Type, site);
    }

    /// <summary>
    /// The operators of a deconstruction of <paramref name="value"/> into
    /// <paramref name="target"/>, each reported at its variable.
    /// </summary>
    private void ReportDeconstructionOperators(
        ExpressionSyntax target,
        ExpressionSyntax value,
        DeconstructionInfo deconstruction
    )
    {
        if (Unparenthesized(value) is not TupleExpressionSyntax literal)
        {
            ReportDeconstructionOperators(
                target,
                _semantic.GetTypeInfo(value).Type,
                deconstruction
            );
            return;
        }

        if (target is not TupleExpressionSyntax parts || deconstruction.Nested.IsDefaultOrEmpty)
            return;

        var elements = parts.Arguments.Zip(literal.Arguments, deconstruction.Nested);

        // C# converts a literal's element where it is written, so only an element that is
        // taken apart further still needs a look.
        foreach (var (part, element, nested) in elements)
        {
            if (!nested.Nested.IsDefaultOrEmpty)
                ReportDeconstructionOperators(part.Expression, element.Expression, nested);
        }
    }

    private void ReportDeconstructionOperators(
        ExpressionSyntax target,
        ITypeSymbol? source,
        DeconstructionInfo deconstruction
    )
    {
        if (_context.UnappliedOperatorDiagnostic is null)
            return;

        if (deconstruction.Nested.IsDefaultOrEmpty)
        {
            ReportElementOperator(source, _semantic.GetTypeInfo(target).Type, target);
            return;
        }

        // `var (a, b)` declares its variables with the source types: nothing converts.
        if (target is not TupleExpressionSyntax tuple)
            return;

        var parts = DeconstructedTypes(source, deconstruction.Method)
            .Zip(tuple.Arguments, deconstruction.Nested);

        foreach (var (partType, argument, nested) in parts)
            ReportDeconstructionOperators(argument.Expression, partType, nested);
    }

    private void ReportElementOperator(
        ITypeSymbol? source,
        ITypeSymbol? destination,
        SyntaxNode site
    )
    {
        if (source is null || destination is null)
            return;

        if (TupleTypeOf(source) is not null && TupleTypeOf(destination) is not null)
        {
            ReportTupleElementOperators(source, destination, site);
            return;
        }

        var conversion = ((CSharpCompilation)_semantic.Compilation).ClassifyConversion(
            source,
            destination
        );

        if (conversion is not { IsUserDefined: true, MethodSymbol: { } method })
            return;

        var diagnostic = _context.UnappliedOperatorDiagnostic?.Invoke(
            method,
            UnappliedOperatorSite.ElementConversion,
            site.GetLocation()
        );

        if (diagnostic is not null)
            ExtractionDiagnostics.Report(diagnostic);
    }

    private static INamedTypeSymbol? TupleTypeOf(ITypeSymbol? type) =>
        type?.UnwrapNullableValueType() is INamedTypeSymbol { IsTupleType: true } tuple
            ? tuple
            : null;

    /// <summary>
    /// The types a deconstruction takes apart: the <c>out</c> parameters of the
    /// <c>Deconstruct</c> method, else the elements of the tuple.
    /// </summary>
    private static IEnumerable<ITypeSymbol> DeconstructedTypes(
        ITypeSymbol? source,
        IMethodSymbol? deconstruct
    ) =>
        deconstruct is null
            ? TupleTypeOf(source)?.TupleElements.Select(element => element.Type) ?? []
            : deconstruct
                .Parameters.Where(parameter => parameter.RefKind == RefKind.Out)
                .Select(parameter => parameter.Type);
}
