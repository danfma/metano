using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Metano.Compiler.Extraction;

/// <summary>
/// The comparer argument of a BCL call: a LINQ stage (#648) or a
/// <c>System.MemoryExtensions</c> search (#657). Both families name their
/// <c>IEqualityComparer&lt;T&gt;</c> / <c>IComparer&lt;T&gt;</c> parameter
/// <see cref="ComparerParameter.Name"/>, and a comparer that is the
/// <c>null</c> constant asks for the default comparison, as
/// <c>EqualityComparer&lt;T&gt;.Default</c> does.
/// </summary>
public sealed partial class IrExpressionExtractor
{
    private const string EqualityComparerClassName =
        "System.Collections.Generic.EqualityComparer<T>";

    /// <summary>
    /// The argument among <paramref name="arguments"/> that a call passes as
    /// its comparer, or <c>null</c> when it passes none.
    /// </summary>
    private ExpressionSyntax? ComparerArgumentOf(
        IEnumerable<ArgumentSyntax> arguments,
        IMethodSymbol method
    ) =>
        arguments
            .FirstOrDefault(argument =>
                BoundParameterOf(argument, method).Name == ComparerParameter.Name
            )
            ?.Expression;

    /// <summary>
    /// Whether <paramref name="expression"/> is the <c>null</c> constant:
    /// <c>null</c> or <c>default</c>, in parentheses or cast to the comparer
    /// type, or a <c>const</c> holding <c>null</c>.
    /// </summary>
    private bool IsNullConstant(ExpressionSyntax expression) =>
        _semantic.GetConstantValue(expression) is { HasValue: true, Value: null };

    private bool AsksForDefaultComparer(ExpressionSyntax comparer) =>
        IsNullConstant(comparer)
        || _semantic.GetOperation(Unparenthesize(comparer)) is { } value
            && IsDefaultComparer(value);

    private static bool TakesComparer(IMethodSymbol method) =>
        method.Parameters.Any(parameter => parameter.Name == ComparerParameter.Name);

    /// <summary>
    /// The default comparer: the <c>null</c> constant (<c>null</c>, <c>default</c>, cast to the
    /// comparer type or not) or <c>EqualityComparer&lt;T&gt;.Default</c>.
    /// </summary>
    private static bool IsDefaultComparer(IOperation value) =>
        value switch
        {
            { ConstantValue: { HasValue: true, Value: null } } => true,
            IConversionOperation { OperatorMethod: null } conversion => IsDefaultComparer(
                conversion.Operand
            ),
            IPropertyReferenceOperation reference => IsEqualityComparerDefault(reference.Property),
            _ => false,
        };

    private static bool IsEqualityComparerDefault(IPropertySymbol property) =>
        property.Name == "Default"
        && property.ContainingType.OriginalDefinition.ToDisplayString()
            == EqualityComparerClassName;
}
