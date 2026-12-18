using Microsoft.CodeAnalysis;

namespace Metano.Compiler.Extraction;

/// <summary>
/// BCL members whose value the lowering cannot model, reported with MS0001 instead of being
/// emitted by name (an undefined property, a missing method). A <c>DateTime</c> lowers to a
/// <c>Temporal.PlainDateTime</c>, which carries no <c>DateTimeKind</c>, so everything that reads
/// or converts by kind has no counterpart; <c>HashCode</c> accumulates through
/// <c>add(value)</c> only.
/// </summary>
public static class UnmodeledBclCatalog
{
    private const string DateTimeTypeName = "System.DateTime";

    private const string HashCodeTypeName = "System.HashCode";

    private const string InvocationListReason =
        "the runtime does not hand out a delegate's invocation list";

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

    private const string NativeIntegerReason =
        "nint and nuint are modeled as long and ulong, which have no such member to reuse "
        + "(spec 012 FR-005)";

    /// <summary>
    /// The message for <c>DisposeAsync</c> of an asynchronous cursor. The member is declared
    /// on <c>IAsyncDisposable</c>, so only the receiver's type tells a cursor's apart.
    /// </summary>
    internal const string AsyncCursorDisposalMessage =
        "'IAsyncEnumerator.DisposeAsync' is not supported: " + AsyncCursorReason + ".";

    private static readonly IReadOnlyDictionary<(string Type, string Member), string> Members =
        new Dictionary<(string, string), string>
        {
            [("System.Delegate", "GetInvocationList")] = InvocationListReason,
            [("System.Delegate", "EnumerateInvocationList")] = InvocationListReason,
            [("System.MulticastDelegate", "GetInvocationList")] = InvocationListReason,
            [(DateTimeTypeName, "Kind")] = DateTimeKindReason,
            [(DateTimeTypeName, "ToUniversalTime")] = DateTimeKindReason,
            [(DateTimeTypeName, "ToLocalTime")] = DateTimeKindReason,
            [(DateTimeTypeName, "SpecifyKind")] = DateTimeKindReason,
            [(HashCodeTypeName, "AddBytes")] = HashCodeReason,
            [(AsyncStreamTypes.ExtensionsTypeName, "WithCancellation")] = WithCancellationReason,
            [(AsyncStreamTypes.ExtensionsTypeName, "ToBlockingEnumerable")] =
                BlockingEnumerationReason,
            [(AsyncStreamTypes.ConfiguredSequenceTypeName, "WithCancellation")] =
                WithCancellationReason,
            [(AsyncStreamTypes.ConfiguredSequenceTypeName, "GetAsyncEnumerator")] =
                AsyncCursorReason,
            [(AsyncStreamTypes.CursorTypeName, "MoveNextAsync")] = AsyncCursorReason,
            [(AsyncStreamTypes.CursorTypeName, "Current")] = AsyncCursorReason,
            [(ThreadingLockType.TypeName, "Enter")] = LockTypeMemberReason,
            [(ThreadingLockType.TypeName, "TryEnter")] = LockTypeMemberReason,
            [(ThreadingLockType.TypeName, "Exit")] = LockTypeMemberReason,
            [(ThreadingLockType.TypeName, "EnterScope")] = LockTypeMemberReason,
            [(ThreadingLockType.TypeName, "IsHeldByCurrentThread")] = LockTypeMemberReason,
        };

    /// <summary>
    /// The <c>IntPtr</c> / <c>UIntPtr</c> members with no <c>long</c> / <c>ulong</c> mapping
    /// to reuse (spec 012 FR-005, #560). Keyed by <see cref="SpecialType"/>: a member reached
    /// through <c>nint</c> displays its type as <c>nint</c>, not <c>System.IntPtr</c>.
    /// </summary>
    private static readonly HashSet<(SpecialType Type, string Member)> NativeIntegerMembers =
    [
        (SpecialType.System_IntPtr, "ToInt32"),
        (SpecialType.System_IntPtr, "ToInt64"),
        (SpecialType.System_IntPtr, "ToPointer"),
        (SpecialType.System_UIntPtr, "ToUInt32"),
        (SpecialType.System_UIntPtr, "ToUInt64"),
        (SpecialType.System_UIntPtr, "ToPointer"),
    ];

    /// <summary>
    /// BCL types none of whose members can be modeled: every member of a static class,
    /// every instance member of the others.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> Types = new Dictionary<
        string,
        string
    >
    {
        [AsyncStreamTypes.CancellationTokenTypeName] = CancellationTokenMemberReason,
        [AsyncStreamTypes.CancellationTokenSourceTypeName] = CancellationSourceReason,
        [AsyncStreamTypes.ConfiguredCursorTypeName] = AsyncCursorReason,
        ["System.Linq.AsyncEnumerable"] = AsyncLinqReason,
    };

    /// <summary>
    /// Whether the catalog lists <paramref name="memberName"/> of
    /// <paramref name="declaringTypeFullName"/> by name. Extraction reports a listed member
    /// with MS0001, so a target must not report it again. Type-wide entries, the
    /// <c>nint</c> / <c>nuint</c> entries and the <c>HashCode.Add</c> comparer overload are
    /// not covered.
    /// </summary>
    public static bool ListsMember(string declaringTypeFullName, string memberName) =>
        Members.ContainsKey((declaringTypeFullName, memberName));

    /// <summary>
    /// The MS0001 message for <paramref name="symbol"/> when it is a listed member, a
    /// <c>nint</c> / <c>nuint</c> entry, a member of a type-wide entry or the
    /// <c>HashCode.Add(value, comparer)</c> overload; otherwise <c>null</c>.
    /// </summary>
    internal static string? MessageFor(ISymbol? symbol)
    {
        if (symbol?.ContainingType is not { } owner)
            return null;

        if (ReasonFor(owner, symbol) is { } reason)
            return $"'{DisplayNameOf(owner, symbol)}' is not supported: {reason}.";

        return IsHashCodeAddWithComparer(owner, symbol)
            ? $"'HashCode.Add' with an IEqualityComparer is not supported: {HashCodeReason}."
            : null;
    }

    private static string? ReasonFor(INamedTypeSymbol owner, ISymbol symbol)
    {
        var type = owner.OriginalDefinition.ToDisplayString();

        if (Members.TryGetValue((type, symbol.Name), out var memberReason))
            return memberReason;

        if (NativeIntegerMembers.Contains((owner.SpecialType, symbol.Name)))
            return NativeIntegerReason;

        return IsCoveredByTypeEntry(owner, symbol) && Types.TryGetValue(type, out var typeReason)
            ? typeReason
            : null;
    }

    private static string DisplayNameOf(INamedTypeSymbol owner, ISymbol symbol) =>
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

    private static bool IsHashCodeAddWithComparer(INamedTypeSymbol owner, ISymbol symbol) =>
        owner.ToDisplayString() == HashCodeTypeName
        && symbol is IMethodSymbol { Name: "Add", Parameters.Length: 2 };
}
