using System.Diagnostics.CodeAnalysis;
using Metano.Compiler.Diagnostics;
using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Metano.Compiler.Extraction;

/// <summary>
/// Delegate operations (FR-124): <c>+=</c> / <c>-=</c>, <c>a + b</c> /
/// <c>a - b</c>, <c>Delegate.Combine</c> / <c>Delegate.Remove</c>, <c>==</c> and
/// <c>Equals</c> lower to the runtime operations of
/// <see cref="IrDelegateOperationNames"/>, and an event subscription to an
/// <see cref="IrEventSubscription"/>. A form with no lowering reports MS0001 as
/// an error: the native operator would concatenate the two functions as text.
/// </summary>
public sealed partial class IrExpressionExtractor
{
    private const string NoMulticastDelegatesReason = "this target has no multicast delegates";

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
    /// Whether <paramref name="node"/> combines, removes or subscribes a
    /// delegate, however C# writes it.
    /// </summary>
    private bool IsDelegateOperation(SyntaxNode node) =>
        // The semantic model answers only for the nodes of its own tree.
        node.SyntaxTree == _semantic.SyntaxTree
        && node switch
        {
            AssignmentExpressionSyntax assign => IsDelegateCompoundAssignment(assign),
            BinaryExpressionSyntax => DelegateOperationAt(node) is not null,
            InvocationExpressionSyntax inv => IsDelegateCombineOrRemove(
                _semantic.GetSymbolInfo(inv).Symbol as IMethodSymbol
            ),
            _ => false,
        };

    /// <summary>
    /// The report of a delegate operation that is known to have no lowering
    /// before its operands are read: one the C# binder resolves at run time, and
    /// any on a target that runs none; <c>null</c> for any other node.
    /// </summary>
    private IrUnsupportedExpression? TryReportUnloweredDelegateOperation(ExpressionSyntax node)
    {
        if (IsOperationOnDynamicDelegate(node))
            return ReportDelegateOperation(
                node,
                "a delegate operation on 'dynamic' is not lowered"
            );

        if (_context.RunsDelegateOperations)
            return null;

        return IsDelegateOperation(node)
            ? ReportDelegateOperation(node, NoMulticastDelegatesReason)
            : null;
    }

    /// <summary>
    /// The delegate lowering of a binary operator: combine, remove or equality;
    /// <c>null</c> for any other operator.
    /// </summary>
    private IrExpression? TryExtractDelegateBinary(BinaryExpressionSyntax bin)
    {
        if (TryReportUnloweredDelegateOperation(bin) is { } unlowered)
            return unlowered;

        if (DelegateOperationAt(bin) is { } operation)
            return DelegateOperationCall(
                operation,
                Extract(bin.Left),
                Extract(bin.Right),
                _semantic.GetTypeInfo(bin).ConvertedType
            );

        return TryExtractDelegateEquality(bin);
    }

    /// <summary>
    /// <c>==</c> / <c>!=</c> between two delegate values, compared by invocation
    /// list; a comparison with <c>null</c> keeps the native operator.
    /// </summary>
    private IrExpression? TryExtractDelegateEquality(BinaryExpressionSyntax bin)
    {
        if (!_context.RunsDelegateOperations || !IsDelegateEqualityComparison(bin))
            return null;

        return DelegateEquality(
            Extract(bin.Left),
            Extract(bin.Right),
            negated: bin.IsKind(SyntaxKind.NotEqualsExpression)
        );
    }

    private bool IsDelegateEqualityComparison(BinaryExpressionSyntax bin) =>
        bin.Kind() is SyntaxKind.EqualsExpression or SyntaxKind.NotEqualsExpression
        && ComparesDelegates(bin);

    private bool ComparesDelegates(BinaryExpressionSyntax bin) =>
        IsDelegateType(_semantic.GetTypeInfo(bin.Left).ConvertedType)
        && IsDelegateType(_semantic.GetTypeInfo(bin.Right).ConvertedType)
        && !IsNullLiteral(bin.Left)
        && !IsNullLiteral(bin.Right);

    /// <summary>
    /// <c>delegate.Equals(other)</c> as the runtime comparison; <c>null</c> for
    /// any other call.
    /// </summary>
    private IrExpression? TryExtractDelegateEqualsCall(
        InvocationExpressionSyntax inv,
        IMethodSymbol? method
    )
    {
        if (!_context.RunsDelegateOperations || !IsInstanceEquals(method))
            return null;

        if (inv.Expression is MemberBindingExpressionSyntax)
            return IsDelegateType(method.ContainingType)
                ? ReportDelegateOperation(inv, "test for null, then call Equals")
                : null;

        if (
            inv.Expression is not MemberAccessExpressionSyntax access
            || !IsDelegateType(_semantic.GetTypeInfo(access.Expression).Type)
        )
            return null;

        return DelegateEquality(
            Extract(access.Expression),
            Extract(inv.ArgumentList.Arguments[0].Expression),
            negated: false
        );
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
    /// <c>event += handler</c> / <c>event -= handler</c> as an event
    /// subscription, inside and outside the declaring type; <c>null</c> for any
    /// other assignment. A null-conditional one is lowered by
    /// <see cref="TryLowerNullConditionalAssignment"/>.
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
            MemberAccessExpressionSyntax access => EventSubscriptionOf(
                Extract(access.Expression),
                evt,
                assign
            ),
            IdentifierNameSyntax => EventSubscriptionOf(new IrThisExpression(), evt, assign),
            _ => ReportDelegateOperation(assign, "this event access is not lowered"),
        };
    }

    private IrExpression EventSubscriptionOf(
        IrExpression receiver,
        IEventSymbol evt,
        AssignmentExpressionSyntax assign
    )
    {
        if (MissingAccessorsReason(evt) is { } reason)
            return ReportDelegateOperation(assign, reason);

        var kind = assign.IsKind(SyntaxKind.AddAssignmentExpression)
            ? IrEventSubscriptionKind.Add
            : IrEventSubscriptionKind.Remove;

        return new IrEventSubscription(receiver, evt.Name, kind, Extract(assign.Right));
    }

    /// <summary>
    /// Why <paramref name="evt"/> has no accessors to call; <c>null</c> when it
    /// has them.
    /// </summary>
    private string? MissingAccessorsReason(IEventSymbol evt)
    {
        if (evt.IsStatic)
            return "static events are not lowered";

        return DeclaresEventAccessors(evt.ContainingType)
            ? null
            : "only an event of a transpiled class or of an interface is lowered";
    }

    /// <summary>
    /// Whether the objects behind an event of <paramref name="type"/> declare
    /// its accessors: those of a class the toolchain emits, and those of an
    /// interface the target does not bind to JavaScript, whose implementers are
    /// emitted classes (<c>INotifyPropertyChanged</c> included).
    /// </summary>
    private bool DeclaresEventAccessors(INamedTypeSymbol type) =>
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
    private IrExpression? TryExtractDelegateCombineOrRemoveCall(
        InvocationExpressionSyntax inv,
        IMethodSymbol? method
    )
    {
        if (!IsDelegateCombineOrRemove(method))
            return null;

        if (!_context.RunsDelegateOperations)
            return ReportDelegateOperation(inv, NoMulticastDelegatesReason);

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

    private IrUnsupportedExpression ReportDelegateOperation(ExpressionSyntax node, string reason) =>
        ReportUnsupported(
            node,
            "DelegateOperation",
            $"'{node}' is not supported: {reason}.",
            MetanoDiagnosticSeverity.Error
        );

    /// <summary>
    /// The delegate operation of the operator <paramref name="operation"/> binds
    /// to; <c>null</c> for any other operation.
    /// </summary>
    private static string? DelegateOperationOf(IOperation? operation) =>
        DelegateOperatorKindOf(operation) switch
        {
            BinaryOperatorKind.Add => IrDelegateOperationNames.Combine,
            BinaryOperatorKind.Subtract => IrDelegateOperationNames.Remove,
            _ => null,
        };

    private static BinaryOperatorKind? DelegateOperatorKindOf(IOperation? operation) =>
        operation switch
        {
            IBinaryOperation { Type.TypeKind: TypeKind.Delegate } binary => binary.OperatorKind,
            ICompoundAssignmentOperation { Type.TypeKind: TypeKind.Delegate } compound =>
                compound.OperatorKind,
            _ => null,
        };

    private static bool IsDelegateCombineOrRemove([NotNullWhen(true)] IMethodSymbol? method) =>
        method
            is {
                IsStatic: true,
                Name: nameof(Delegate.Combine) or nameof(Delegate.Remove),
                ContainingType.SpecialType: SpecialType.System_Delegate,
            };

    private static bool IsDelegateType(ITypeSymbol? type) =>
        type
            is { TypeKind: TypeKind.Delegate }
                or {
                    SpecialType: SpecialType.System_Delegate or SpecialType.System_MulticastDelegate
                };

    private static bool IsInstanceEquals([NotNullWhen(true)] IMethodSymbol? method) =>
        method is { Name: nameof(Delegate.Equals), IsStatic: false, Parameters.Length: 1 };

    /// <summary>
    /// Whether <paramref name="method"/> is an extension called on a receiver,
    /// which lowers to a module function rather than a member the receiver
    /// could be bound to. One that JavaScript declares on the receiver
    /// (<c>[External]</c>, <c>[Import]</c>) stays a member.
    /// </summary>
    private static bool IsExtensionOverReceiver(IMethodSymbol method)
    {
        var container = ExtensionContainerOf(method);

        return container is not null
            && !container.IsAmbient()
            && !SymbolHelper.HasImport(container);
    }

    /// <summary>
    /// The static class that declares <paramref name="method"/> as an extension
    /// called on a receiver; <c>null</c> for any other method. Roslyn gives the
    /// type of a C# 14 <c>extension(...)</c> block an empty name.
    /// </summary>
    private static INamedTypeSymbol? ExtensionContainerOf(IMethodSymbol method)
    {
        if (method.ReducedFrom is { } extension)
            return extension.ContainingType;

        return method is { IsStatic: false, ContainingType.Name: "" }
            ? method.ContainingType.ContainingType
            : null;
    }

    private static bool IsAddOrSubtractAssignment(AssignmentExpressionSyntax assign) =>
        assign.Kind()
            is SyntaxKind.AddAssignmentExpression
                or SyntaxKind.SubtractAssignmentExpression;

    private static IrExpression DelegateEquality(
        IrExpression left,
        IrExpression right,
        bool negated
    )
    {
        var call = new IrRuntimeHelperCall(IrDelegateOperationNames.AreEqual, [left, right]);

        return negated ? new IrUnaryExpression(IrUnaryOp.LogicalNot, call) : call;
    }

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
