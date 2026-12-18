using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Extraction;

/// <summary>
/// BCL members whose value the lowering cannot model, reported with MS0001 instead of being
/// emitted by name (an undefined property, a missing method). A <c>DateTime</c> lowers to a
/// <c>Temporal.PlainDateTime</c>, which carries no <c>DateTimeKind</c>, so everything that reads
/// or converts by kind has no counterpart; <c>HashCode</c> accumulates through
/// <c>add(value)</c> only.
/// </summary>
public sealed partial class IrExpressionExtractor
{
    private const string DateTimeKindReason =
        "a DateTime lowers to a Temporal.PlainDateTime, which carries no DateTimeKind";

    private const string HashCodeReason =
        "the runtime HashCode accumulates single values through add(value) only";

    private const string WithCancellationReason =
        "a CancellationToken is not supported, so it would never reach the sequence";

    private const string CancellationTokenMemberReason =
        "a CancellationToken is not supported, so nothing can be read from it";

    private const string CancellationSourceReason = "cancellation is not supported";

    private const string BlockingEnumerationReason =
        "the emitted code cannot block on an asynchronous sequence; enumerate with 'await foreach'";

    private const string AsyncLinqReason =
        "the runtime has no LINQ over IAsyncEnumerable; enumerate with 'await foreach'";

    private const string AsyncCursorReason =
        "manual enumeration of an asynchronous sequence is not supported; use 'await foreach'";

    private const string LockTypeMemberReason =
        "a System.Threading.Lock only serves as the gate of a 'lock' statement";

    private static readonly IReadOnlyDictionary<
        (string Type, string Member),
        string
    > UnmodeledBclMembers = new Dictionary<(string, string), string>
    {
        [("System.DateTime", "Kind")] = DateTimeKindReason,
        [("System.DateTime", "ToUniversalTime")] = DateTimeKindReason,
        [("System.DateTime", "ToLocalTime")] = DateTimeKindReason,
        [("System.DateTime", "SpecifyKind")] = DateTimeKindReason,
        [("System.HashCode", "AddBytes")] = HashCodeReason,
        [(AsyncStreamTypes.ExtensionsTypeName, "WithCancellation")] = WithCancellationReason,
        [(AsyncStreamTypes.ExtensionsTypeName, "ToBlockingEnumerable")] = BlockingEnumerationReason,
        [(AsyncStreamTypes.ConfiguredSequenceTypeName, "WithCancellation")] =
            WithCancellationReason,
        [(AsyncStreamTypes.ConfiguredSequenceTypeName, "GetAsyncEnumerator")] = AsyncCursorReason,
        [(AsyncStreamTypes.CursorTypeName, "MoveNextAsync")] = AsyncCursorReason,
        [(AsyncStreamTypes.CursorTypeName, "Current")] = AsyncCursorReason,
        [(ThreadingLockType.TypeName, "Enter")] = LockTypeMemberReason,
        [(ThreadingLockType.TypeName, "TryEnter")] = LockTypeMemberReason,
        [(ThreadingLockType.TypeName, "Exit")] = LockTypeMemberReason,
        [(ThreadingLockType.TypeName, "EnterScope")] = LockTypeMemberReason,
        [(ThreadingLockType.TypeName, "IsHeldByCurrentThread")] = LockTypeMemberReason,
    };

    /// <summary>
    /// BCL types none of whose members can be modeled: every member of a static class,
    /// every instance member of the others.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> UnmodeledBclTypes = new Dictionary<
        string,
        string
    >
    {
        [AsyncStreamTypes.CancellationTokenTypeName] = CancellationTokenMemberReason,
        [AsyncStreamTypes.CancellationTokenSourceTypeName] = CancellationSourceReason,
        [AsyncStreamTypes.ConfiguredCursorTypeName] = AsyncCursorReason,
        ["System.Linq.AsyncEnumerable"] = AsyncLinqReason,
    };

    private const string UnmodeledMethodGroupKind = "UnmodeledBclMethodGroup";

    /// <summary>
    /// Whether extraction reports <paramref name="memberName"/> of
    /// <paramref name="declaringTypeFullName"/> as unmodeled, so a target does not report the
    /// same member again.
    /// </summary>
    public static bool ReportsAsUnmodeled(string declaringTypeFullName, string memberName) =>
        UnmodeledBclMembers.ContainsKey((declaringTypeFullName, memberName));

    /// <summary>
    /// A method group over an unmodeled method (<c>Func&lt;DateTime&gt; f =
    /// d.ToUniversalTime</c>) reports as a call to it does, and lowers to the throwing
    /// placeholder: there is no member to bind. <c>null</c> for any other method, and for a
    /// callee, whose invocation reports.
    /// </summary>
    private IrUnsupportedExpression? UnmodeledMethodGroupOf(
        ExpressionSyntax expression,
        IMethodSymbol method
    )
    {
        if (IsInvokedExpression(expression))
            return null;

        var reported =
            ReportUnmodeledBclMember(expression, method)
            || ReportAsyncCursorDisposal(expression, expression, method);

        if (!reported)
            return null;

        return new IrUnsupportedExpression(UnmodeledMethodGroupKind)
        {
            ResultType = _semantic.GetTypeInfo(expression).ConvertedType is { } delegateType
                ? MapTypeWithReifiedScope(delegateType, expression)
                : null,
        };
    }

    /// <summary>
    /// Reports MS0001 at <paramref name="node"/> when <paramref name="symbol"/> is one of the
    /// <see cref="UnmodeledBclMembers"/>, a member of one of the <see cref="UnmodeledBclTypes"/>,
    /// or the <c>HashCode.Add(value, comparer)</c> overload. Returns whether it reported.
    /// </summary>
    private static bool ReportUnmodeledBclMember(SyntaxNode node, ISymbol? symbol)
    {
        if (
            symbol?.ContainingType is not { } owner
            || UnmodeledMessageOf(owner, symbol) is not { } message
        )
            return false;

        ReportUnsupportedFeature(node, message);

        return true;
    }

    private static string? UnmodeledMessageOf(INamedTypeSymbol owner, ISymbol symbol)
    {
        if (UnmodeledReasonOf(owner, symbol) is { } reason)
            return $"'{MemberDisplayName(owner, symbol)}' is not supported: {reason}.";

        return IsHashCodeAddWithComparer(owner, symbol)
            ? $"'HashCode.Add' with an IEqualityComparer is not supported: {HashCodeReason}."
            : null;
    }

    private static string? UnmodeledReasonOf(INamedTypeSymbol owner, ISymbol symbol)
    {
        var type = owner.OriginalDefinition.ToDisplayString();

        if (UnmodeledBclMembers.TryGetValue((type, symbol.Name), out var memberReason))
            return memberReason;

        return
            IsCoveredByTypeEntry(owner, symbol)
            && UnmodeledBclTypes.TryGetValue(type, out var typeReason)
            ? typeReason
            : null;
    }

    private static string MemberDisplayName(INamedTypeSymbol owner, ISymbol symbol) =>
        symbol is IMethodSymbol { MethodKind: MethodKind.Constructor }
            ? $"new {owner.Name}"
            : $"{owner.Name}.{symbol.Name}";

    /// <summary>
    /// A type-wide entry covers instance members and the members of static classes; a
    /// static member of an instance type (<c>CancellationToken.None</c>) is left to its
    /// declarative mapping.
    /// </summary>
    private static bool IsCoveredByTypeEntry(INamedTypeSymbol owner, ISymbol symbol) =>
        owner.IsStatic || !symbol.IsStatic;

    /// <summary>
    /// <c>DisposeAsync</c> is declared on <c>IAsyncDisposable</c>, so a cursor's is told
    /// by the receiver's type: a JavaScript <c>AsyncIterator</c> has no such member.
    /// </summary>
    private bool ReportAsyncCursorDisposal(
        SyntaxNode node,
        ExpressionSyntax callee,
        IMethodSymbol? method
    )
    {
        if (
            method is not { Name: "DisposeAsync" }
            || QualifiedMemberSyntax.From(callee) is not { } access
            || _semantic.GetTypeInfo(access.Receiver).Type is not INamedTypeSymbol receiver
            || !AsyncStreamTypes.IsCursor(receiver)
        )
            return false;

        ReportUnsupportedFeature(
            node,
            $"'IAsyncEnumerator.DisposeAsync' is not supported: {AsyncCursorReason}."
        );

        return true;
    }

    private static bool IsHashCodeAddWithComparer(INamedTypeSymbol owner, ISymbol symbol) =>
        owner.ToDisplayString() == "System.HashCode"
        && symbol is IMethodSymbol { Name: "Add", Parameters.Length: 2 };
}
