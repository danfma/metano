using Metano.Compiler.Diagnostics;
using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Metano.Compiler.Extraction;

/// <summary>
/// Delegate combine and remove (FR-124): <c>+=</c> / <c>-=</c>, <c>a + b</c> /
/// <c>a - b</c> and <c>Delegate.Combine</c> / <c>Delegate.Remove</c> lower to the
/// runtime operations of <see cref="IrDelegateOperationNames"/>, and an event
/// subscription to the event's <c>$add</c> / <c>$remove</c> accessors, which run
/// the same operations. A form with no lowering reports MS0001 as an error: the
/// native operator would concatenate the two functions as text.
/// </summary>
public sealed partial class IrExpressionExtractor
{
    private const string NoMulticastDelegates = "this target has no multicast delegates";

    /// <summary>The delegate operation of the operator at <paramref name="node"/>.</summary>
    private string? DelegateOperationAt(SyntaxNode node) =>
        DelegateOperationOf(_semantic.GetOperation(node));

    /// <summary>
    /// Whether <paramref name="node"/> is a <c>+=</c> / <c>-=</c> that combines
    /// or removes a delegate, an event subscription included.
    /// </summary>
    private bool IsDelegateCompoundAssignment(SyntaxNode node) =>
        node is AssignmentExpressionSyntax assign
        && IsAddOrSubtractAssignment(assign)
        && (
            _semantic.GetSymbolInfo(assign.Left).Symbol is IEventSymbol
            || DelegateOperationAt(assign) is not null
        );

    /// <summary>
    /// The severity of a report at <paramref name="node"/>: an unlowered
    /// delegate assignment fails the build.
    /// </summary>
    private MetanoDiagnosticSeverity UnsupportedSeverityOf(SyntaxNode node) =>
        IsDelegateCompoundAssignment(node)
            ? MetanoDiagnosticSeverity.Error
            : MetanoDiagnosticSeverity.Warning;

    /// <summary>
    /// The report of a delegate operation that is known to have no lowering
    /// before its operands are read: any on a target without multicast
    /// delegates, and one the C# binder resolves at run time; <c>null</c> for
    /// any other node.
    /// </summary>
    private IrUnsupportedExpression? TryReportUnloweredDelegateOperation(ExpressionSyntax node)
    {
        if (IsOperationOnDynamicDelegate(node))
            return ReportDelegateOperation(
                node,
                "a delegate operation on 'dynamic' is not lowered"
            );

        if (!_context.LacksMulticastDelegates)
            return null;

        var isDelegateOperation =
            IsDelegateCompoundAssignment(node) || DelegateOperationAt(node) is not null;

        return isDelegateOperation ? ReportDelegateOperation(node, NoMulticastDelegates) : null;
    }

    /// <summary>
    /// Whether <paramref name="node"/> adds or subtracts a delegate and a
    /// <c>dynamic</c> value, which the dynamic lowering does not tell apart
    /// from numbers and text.
    /// </summary>
    private bool IsOperationOnDynamicDelegate(ExpressionSyntax node)
    {
        var (left, right) = node switch
        {
            AssignmentExpressionSyntax assign when IsAddOrSubtractAssignment(assign) => (
                assign.Left,
                assign.Right
            ),
            BinaryExpressionSyntax binary
                when binary.Kind() is SyntaxKind.AddExpression or SyntaxKind.SubtractExpression => (
                binary.Left,
                binary.Right
            ),
            _ => (null, null),
        };

        if (left is null || right is null)
            return false;

        return (
            _semantic.GetTypeInfo(left).Type?.TypeKind,
            _semantic.GetTypeInfo(right).Type?.TypeKind
        )
            is
                (TypeKind.Delegate, TypeKind.Dynamic)
                or
                (TypeKind.Dynamic, TypeKind.Delegate);
    }

    /// <summary>
    /// The type <paramref name="target"/> is declared with. The type of the
    /// expression itself follows the flow analysis, which knows a nullable
    /// variable is not null after a combine.
    /// </summary>
    private ITypeSymbol? DeclaredTypeOf(ExpressionSyntax target) =>
        _semantic.GetSymbolInfo(target).Symbol switch
        {
            IFieldSymbol field => field.Type,
            ILocalSymbol local => local.Type,
            IParameterSymbol parameter => parameter.Type,
            IPropertySymbol property => property.Type,
            _ => _semantic.GetTypeInfo(target).Type,
        };

    /// <summary>
    /// <c>event += handler</c> / <c>event -= handler</c> as a call of the event's
    /// <c>$add</c> / <c>$remove</c> accessor, inside and outside the declaring
    /// type; <c>null</c> for any other assignment. A null-conditional one is
    /// lowered by <see cref="TryLowerNullConditionalAssignment"/>.
    /// </summary>
    private IrExpression? TryExtractEventSubscription(AssignmentExpressionSyntax assign)
    {
        if (
            !IsAddOrSubtractAssignment(assign)
            || _semantic.GetSymbolInfo(assign.Left).Symbol is not IEventSymbol evt
        )
            return null;

        return assign.Left switch
        {
            MemberAccessExpressionSyntax access => EventAccessorCall(
                Extract(access.Expression),
                evt,
                assign
            ),
            IdentifierNameSyntax => EventAccessorCall(new IrThisExpression(), evt, assign),
            _ => ReportDelegateOperation(assign, "this event access is not lowered"),
        };
    }

    private IrExpression EventAccessorCall(
        IrExpression receiver,
        IEventSymbol evt,
        AssignmentExpressionSyntax assign
    )
    {
        if (ReasonWithoutAccessors(evt) is { } reason)
            return ReportDelegateOperation(assign, reason);

        var suffix = assign.IsKind(SyntaxKind.AddAssignmentExpression) ? "$add" : "$remove";

        return new IrCallExpression(
            new IrMemberAccess(receiver, evt.Name + suffix),
            [new IrArgument(Extract(assign.Right))]
        );
    }

    /// <summary>
    /// Why <paramref name="evt"/> has no <c>$add</c> / <c>$remove</c> accessors
    /// to call; <c>null</c> when it has them.
    /// </summary>
    private string? ReasonWithoutAccessors(IEventSymbol evt)
    {
        if (evt.IsStatic)
            return "static events are not lowered";

        return HasAccessors(evt.ContainingType)
            ? null
            : "only an event of a transpiled class or of an interface is lowered";
    }

    /// <summary>
    /// Whether the objects behind an event of <paramref name="type"/> declare
    /// its accessors: those of a class the toolchain emits, and those of an
    /// interface the target does not bind to JavaScript, whose implementers are
    /// emitted classes (<c>INotifyPropertyChanged</c> included).
    /// </summary>
    private bool HasAccessors(INamedTypeSymbol type) =>
        type.TypeKind == TypeKind.Interface
            ? !type.IsAmbient() && !SymbolHelper.HasImport(type)
            : SymbolHelper.IsToolchainDeclared(type, _semantic.Compilation.Assembly)
                && !SymbolHelper.HasPlainObject(type);

    /// <summary>
    /// <c>Delegate.Combine(...)</c> / <c>Delegate.Remove(source, value)</c> as
    /// the operator's runtime call; <c>null</c> for any other method. A
    /// <c>Combine</c> of more than two delegates combines them left to right,
    /// and one of none is <c>null</c>.
    /// </summary>
    private IrExpression? TryExtractDelegateMethod(
        InvocationExpressionSyntax inv,
        IMethodSymbol? method
    )
    {
        if (
            method
                is not { IsStatic: true, Name: nameof(Delegate.Combine) or nameof(Delegate.Remove) }
            || method.ContainingType.SpecialType != SpecialType.System_Delegate
        )
            return null;

        if (_context.LacksMulticastDelegates)
            return ReportDelegateOperation(inv, NoMulticastDelegates);

        if (!IsPositionalDelegateList(inv, method))
            return ReportDelegateOperation(
                inv,
                "pass the delegates one by one, in order and without names"
            );

        var written = inv.ArgumentList.Arguments;

        if (written.Count == 0)
            return NullLiteral;

        var operation =
            method.Name == nameof(Delegate.Combine)
                ? IrDelegateOperationNames.Combine
                : IrDelegateOperationNames.Remove;

        return written
            .Skip(1)
            .Aggregate(Extract(written[0].Expression), (combined, next) =>
                new IrRuntimeHelperCall(operation, [combined, Extract(next.Expression)])
            );
    }

    /// <summary>
    /// Whether the call passes its delegates one by one (not as the array or
    /// span a <c>params</c> parameter also takes), none of them by name.
    /// </summary>
    private bool IsPositionalDelegateList(InvocationExpressionSyntax inv, IMethodSymbol method) =>
        inv.ArgumentList.Arguments.All(argument => argument.NameColon is null)
        && (method.Parameters is not [{ IsParams: true }] || UsesExpandedParamsForm(inv));

    private bool UsesExpandedParamsForm(InvocationExpressionSyntax inv) =>
        _semantic.GetOperation(inv) is IInvocationOperation call
        && call.Arguments.Any(argument =>
            argument.ArgumentKind is ArgumentKind.ParamArray or ArgumentKind.ParamCollection
        );

    /// <summary>
    /// The delegate operation of the operator <paramref name="operation"/> binds
    /// to; <c>null</c> for any other operation.
    /// </summary>
    private static string? DelegateOperationOf(IOperation? operation)
    {
        var kind = operation switch
        {
            IBinaryOperation { Type.TypeKind: TypeKind.Delegate } binary => (BinaryOperatorKind?)
                binary.OperatorKind,
            ICompoundAssignmentOperation { Type.TypeKind: TypeKind.Delegate } compound =>
                compound.OperatorKind,
            _ => null,
        };

        return kind switch
        {
            BinaryOperatorKind.Add => IrDelegateOperationNames.Combine,
            BinaryOperatorKind.Subtract => IrDelegateOperationNames.Remove,
            _ => null,
        };
    }

    private static bool IsAddOrSubtractAssignment(AssignmentExpressionSyntax assign) =>
        assign.Kind()
            is SyntaxKind.AddAssignmentExpression
                or SyntaxKind.SubtractAssignmentExpression;

    private static IrUnsupportedExpression ReportDelegateOperation(
        ExpressionSyntax node,
        string reason
    ) =>
        ReportUnsupported(
            node,
            "DelegateOperation",
            $"'{node}' is not supported: {reason}.",
            MetanoDiagnosticSeverity.Error
        );

    /// <summary>
    /// <c>left + right</c> / <c>left - right</c> on delegates, as the runtime
    /// call of <paramref name="operation"/>. A removal may leave no delegate, so
    /// where C# types the result as non-nullable it is asserted, which changes
    /// nothing at run time.
    /// </summary>
    private static IrExpression DelegateOperationCall(
        string operation,
        IrExpression left,
        IrExpression right,
        ITypeSymbol? resultType
    )
    {
        var call = new IrRuntimeHelperCall(operation, [left, right]);

        var isAssertedRemoval =
            operation == IrDelegateOperationNames.Remove
            && resultType?.NullableAnnotation != NullableAnnotation.Annotated;

        return isAssertedRemoval
            ? new IrUnaryExpression(IrUnaryOp.NonNullAssertion, call, IsPrefix: false)
            : call;
    }
}
