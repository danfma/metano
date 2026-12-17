using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Metano.Compiler.Extraction;

/// <summary>
/// Where C# reads a receiver that later code of the same call can assign
/// (#598). C# copies a reference-typed receiver, or delegate callee, before it
/// evaluates the arguments, and so does <c>?.</c> with a nullable value. It
/// passes a value-typed receiver of an instance method by reference, so the
/// call sees what the arguments assigned.
/// </summary>
public sealed partial class IrExpressionExtractor
{
    private readonly Dictionary<SyntaxNode, HashSet<ISymbol>> _assignedByFunctions = [];

    /// <summary>
    /// Where C# reads <paramref name="read"/> relative to the later code of its
    /// call that can assign it.
    /// </summary>
    private IrReceiverRead ReceiverReadOf(IdentifierNameSyntax read, ISymbol? variable)
    {
        if (variable is not (ILocalSymbol or IParameterSymbol))
            return IrReceiverRead.Anywhere;

        if (EvaluatedAfter(read) is not { } laterCode)
            return IrReceiverRead.Anywhere;

        if (!CanBeAssignedBy(laterCode, read, variable))
            return IrReceiverRead.Anywhere;

        var isNullConditional = laterCode.Parent is ConditionalAccessExpressionSyntax;

        if (IsCopiedBeforeLaterCode(_semantic.GetTypeInfo(read).Type, isNullConditional))
            return IrReceiverRead.BeforeRebinding;

        return IsPassedByReference(laterCode)
            ? IrReceiverRead.AfterRebinding
            : IrReceiverRead.Anywhere;
    }

    /// <summary>
    /// Whether <paramref name="code"/> assigns <paramref name="variable"/>, or
    /// runs code while a lambda or local function assigns it.
    /// </summary>
    private bool CanBeAssignedBy(SyntaxNode code, SyntaxNode read, ISymbol variable) =>
        AssignedIn(code).Contains(variable, SymbolEqualityComparer.Default)
        || (
            HasOrderSensitiveArgument(code)
            && ScopesOf(read, variable)
                .Any(scope => AssignedByFunctionsIn(scope).Contains(variable))
        );

    /// <summary>
    /// Whether the call of this argument list is an instance method, whose
    /// value-typed receiver is passed by reference. An extension receiver is
    /// an argument, passed by value.
    /// </summary>
    private bool IsPassedByReference(SyntaxNode laterCode) =>
        laterCode.Parent is InvocationExpressionSyntax call
        && _semantic.GetSymbolInfo(call).Symbol
            is IMethodSymbol
            {
                IsStatic: false,
                ReducedFrom: null,
                ContainingType.IsExtension: false,
            };

    /// <summary>
    /// Deliberately conservative: an argument no order tells apart runs no
    /// code, and any other may call what assigns the variable.
    /// </summary>
    private bool HasOrderSensitiveArgument(SyntaxNode code) =>
        code.DescendantNodesAndSelf()
            .OfType<ArgumentSyntax>()
            .Any(argument =>
                _semantic.GetOperation(argument) is not IArgumentOperation operation
                || !IsOrderInsensitive(operation.Value)
            );

    private HashSet<ISymbol> AssignedByFunctionsIn(SyntaxNode scope)
    {
        if (_assignedByFunctions.TryGetValue(scope, out var known))
            return known;

        var assigned = scope
            .DescendantNodes()
            .Where(node =>
                node is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax
            )
            .SelectMany(AssignedIn)
            .ToHashSet(SymbolEqualityComparer.Default);

        _assignedByFunctions.Add(scope, assigned);

        return assigned;
    }

    private IEnumerable<ISymbol> AssignedIn(SyntaxNode code)
    {
        var model =
            code.SyntaxTree == _semantic.SyntaxTree
                ? _semantic
                : _semantic.Compilation.GetSemanticModel(code.SyntaxTree);

        return code.DescendantNodesAndSelf()
            .OfType<IdentifierNameSyntax>()
            .Where(name => WriteAccess.IsWriteTarget(name, model))
            .Select(name => model.GetSymbolInfo(name).Symbol)
            .OfType<ISymbol>();
    }

    /// <summary>
    /// The code C# evaluates after reading <paramref name="receiver"/> and
    /// before using it: the argument list of the call it is the receiver or
    /// callee of, or the steps after its <c>?.</c>. <c>null</c> when it is
    /// neither.
    /// </summary>
    private SyntaxNode? EvaluatedAfter(ExpressionSyntax receiver)
    {
        var read = OutermostTransparentWrapperOf(receiver);

        return read.Parent switch
        {
            InvocationExpressionSyntax call when call.Expression == read => call.ArgumentList,
            MemberAccessExpressionSyntax { Parent: InvocationExpressionSyntax call } member
                when member.Expression == read && call.Expression == member => call.ArgumentList,
            ConditionalAccessExpressionSyntax access when access.Expression == read =>
                access.WhenNotNull,
            _ => null,
        };
    }

    private ExpressionSyntax OutermostTransparentWrapperOf(ExpressionSyntax expression) =>
        IsTransparentWrapper(expression.Parent)
            ? OutermostTransparentWrapperOf((ExpressionSyntax)expression.Parent!)
            : expression;

    /// <summary>
    /// Parentheses, <c>!</c> or a cast of a reference around the same read. A
    /// cast of a value copies it, so what it wraps is not the receiver.
    /// </summary>
    private bool IsTransparentWrapper(SyntaxNode? node) =>
        node switch
        {
            CastExpressionSyntax cast => _semantic.GetTypeInfo(cast.Expression).Type
                is { IsValueType: false },
            _ => node is ParenthesizedExpressionSyntax
                || node.IsKind(SyntaxKind.SuppressNullableWarningExpression),
        };

    /// <summary>
    /// The code whose lambdas can reach <paramref name="variable"/>: the member
    /// that reads it, or every part of the type for a primary constructor
    /// parameter, which each member sees.
    /// </summary>
    private static IEnumerable<SyntaxNode> ScopesOf(SyntaxNode read, ISymbol variable) =>
        IsPrimaryConstructorParameter(variable)
            ? variable.ContainingType.DeclaringSyntaxReferences.Select(part => part.GetSyntax())
            : [EnclosingMemberOf(read)];

    private static bool IsPrimaryConstructorParameter(ISymbol variable) =>
        variable
            is IParameterSymbol
            {
                ContainingSymbol.DeclaringSyntaxReferences: [var declaration, ..],
            }
        && declaration.GetSyntax() is TypeDeclarationSyntax;

    private static SyntaxNode EnclosingMemberOf(SyntaxNode node) =>
        node.Ancestors()
            .First(ancestor =>
                ancestor
                    is BaseMethodDeclarationSyntax
                        or BasePropertyDeclarationSyntax
                        or BaseFieldDeclarationSyntax
                        or CompilationUnitSyntax
            );

    /// <summary>
    /// C# copies a reference, or a nullable value under <c>?.</c>; any other
    /// value is passed by reference.
    /// </summary>
    private static bool IsCopiedBeforeLaterCode(ITypeSymbol? type, bool isNullConditional) =>
        type is { IsValueType: false }
        || (
            isNullConditional
            && type?.OriginalDefinition.SpecialType is SpecialType.System_Nullable_T
        );
}
