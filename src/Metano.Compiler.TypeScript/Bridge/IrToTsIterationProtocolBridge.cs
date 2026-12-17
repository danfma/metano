using Metano.Compiler.IR;
using Metano.Compiler.TypeScript.AST;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// Bridges the C# enumeration contracts to the JavaScript iteration protocol.
/// <list type="bullet">
///   <item>A class that implements <c>IEnumerable&lt;T&gt;</c> is declared
///     <c>implements Iterable&lt;T&gt;</c> and consumed by <c>for…of</c>, spread and
///     the LINQ runtime, all of which call <c>[Symbol.iterator]()</c> rather than
///     <c>getEnumerator()</c>. The bridge adds that member, delegating to the member
///     that implements <c>GetEnumerator()</c> (declared on the type or inherited):
///     <code>
///     [Symbol.iterator](): Iterator&lt;T&gt; {
///       return this.getEnumerator();
///     }
///     </code>
///     The call is virtual, so a derived class that overrides <c>GetEnumerator</c>
///     is iterated through its override.</item>
///   <item>A class that implements <c>IEnumerator&lt;T&gt;</c> is declared
///     <c>implements Iterator&lt;T&gt;</c>. The bridge adds <c>next()</c> over the
///     C# cursor:
///     <code>
///     next(): IteratorResult&lt;T&gt; {
///       return this.moveNext() ? { value: this.current, done: false } : { value: undefined, done: true };
///     }
///     </code>
///     When the type already declares a member emitted as <c>next</c>, that member
///     claims the name the protocol reserves: no <c>next()</c> is synthesized and the
///     class is not declared <c>implements Iterator&lt;T&gt;</c>, since the declared
///     member's signature need not match the protocol's
///     (see <see cref="DeclaresConflictingNext"/>).</item>
/// </list>
/// </summary>
public static class IrToTsIterationProtocolBridge
{
    private const string NextMethodName = "next";

    private const string IteratorSymbol = "iterator";

    private const string AsyncIteratorSymbol = "asyncIterator";

    /// <summary>
    /// The iteration-protocol members <paramref name="ir"/> needs: none, or
    /// <c>[Symbol.iterator]()</c> and/or <c>next()</c> for the contracts it takes on
    /// itself (<see cref="IrTypeSemantics.Enumerable"/>,
    /// <see cref="IrTypeSemantics.Enumerator"/>).
    /// </summary>
    public static IEnumerable<TsMethodMember> BuildMembers(
        IrClassDeclaration ir,
        IrToTsTypeOverrides? overrides
    )
    {
        if (ir.Semantics.Enumerable is { } enumerable)
            yield return BuildIteratorMember(
                IteratorSymbol,
                new IrIteratorTypeRef(enumerable.ElementType),
                MethodOfThis(enumerable.GetEnumerator),
                [],
                overrides
            );

        if (ir.Semantics.AsyncEnumerable is { } asyncEnumerable)
        {
            var omittedCancellationToken = new TsIdentifier("undefined");

            yield return BuildIteratorMember(
                AsyncIteratorSymbol,
                new IrIteratorTypeRef(asyncEnumerable.ElementType) { IsAsync = true },
                MethodOfThis(asyncEnumerable.GetEnumerator),
                [omittedCancellationToken],
                overrides
            );
        }

        if (ir.Semantics.Enumerator is { } enumerator && !DeclaresConflictingNext(ir))
            yield return BuildNextMember(enumerator, overrides);
    }

    /// <summary>
    /// <paramref name="ir"/> takes on <c>IEnumerator</c> but declares its own member
    /// emitted as <c>next</c>, so it cannot follow the JavaScript iterator protocol:
    /// it is neither given a synthesized <c>next()</c> nor declared
    /// <c>implements Iterator&lt;T&gt;</c>.
    /// </summary>
    public static bool DeclaresConflictingNext(IrClassDeclaration ir) =>
        ir.Semantics.Enumerator is not null && DeclaresNext(ir);

    /// <summary>
    /// The interfaces <paramref name="ir"/> is declared to implement: all of
    /// <see cref="IrClassDeclaration.Interfaces"/>, without an iterator contract no
    /// <c>next()</c> is synthesized for, which would fail the type check: the
    /// synchronous one when <see cref="DeclaresConflictingNext"/> holds, and the
    /// asynchronous one, whose hand-written cursor is not bridged (#625).
    /// </summary>
    public static IReadOnlyList<IrTypeRef>? ImplementedInterfaces(IrClassDeclaration ir) =>
        ir.Interfaces?.Where(contract => !IsUnbridgedCursor(ir, contract)).ToList();

    /// <summary>
    /// The interfaces an interface is declared to extend: all of
    /// <paramref name="baseInterfaces"/> but the asynchronous cursor, which a class
    /// does not implement either (<see cref="ImplementedInterfaces"/>).
    /// </summary>
    public static IReadOnlyList<IrTypeRef>? ExtendedInterfaces(
        IReadOnlyList<IrTypeRef>? baseInterfaces
    ) => baseInterfaces?.Where(contract => !IsAsyncCursor(contract)).ToList();

    private static bool IsUnbridgedCursor(IrClassDeclaration ir, IrTypeRef contract) =>
        IsAsyncCursor(contract) || (contract is IrIteratorTypeRef && DeclaresConflictingNext(ir));

    private static bool IsAsyncCursor(IrTypeRef contract) =>
        contract is IrIteratorTypeRef { IsAsync: true };

    /// <summary>
    /// <paramref name="ir"/> takes on <c>IEnumerable</c>, <c>IAsyncEnumerable</c> or
    /// <c>IEnumerator</c> itself.
    /// </summary>
    public static bool TakesOnIterationContract(IrClassDeclaration ir) =>
        ir.Semantics.Enumerable is not null
        || ir.Semantics.AsyncEnumerable is not null
        || ir.Semantics.Enumerator is not null;

    /// <summary>
    /// The interfaces a <c>[PlainObject]</c> interface extends: all of
    /// <see cref="IrClassDeclaration.Interfaces"/> but the iteration contracts, since
    /// its instances are object literals that carry only data and no
    /// <c>[Symbol.iterator]()</c> or <c>next()</c> (#340).
    /// </summary>
    public static IReadOnlyList<IrTypeRef>? PlainObjectInterfaces(IrClassDeclaration ir) =>
        ir
            .Interfaces?.Where(contract => contract is not (IrIterableTypeRef or IrIteratorTypeRef))
            .ToList();

    private static TsMethodMember BuildIteratorMember(
        string symbol,
        IrIteratorTypeRef cursorType,
        TsExpression getEnumerator,
        IReadOnlyList<TsExpression> arguments,
        IrToTsTypeOverrides? overrides
    ) =>
        new(
            $"[Symbol.{symbol}]",
            [],
            IrToTsTypeMapper.Map(cursorType, overrides),
            [new TsReturnStatement(new TsCallExpression(getEnumerator, arguments))],
            ComputedKey: new TsPropertyAccess(new TsIdentifier("Symbol"), symbol)
        );

    private static TsMethodMember BuildNextMember(
        IrEnumeratorContract enumerator,
        IrToTsTypeOverrides? overrides
    )
    {
        var current = new TsPropertyAccess(
            new TsIdentifier("this"),
            IrToTsNamingPolicy.ToDeclaredDataMemberName(
                enumerator.Current.Name,
                enumerator.Current.Attributes
            )
        );

        var step = new TsConditionalExpression(
            new TsCallExpression(MethodOfThis(enumerator.MoveNext), []),
            IteratorResult(current, done: false),
            IteratorResult(new TsIdentifier("undefined"), done: true)
        );

        var resultType = new TsNamedType(
            "IteratorResult",
            [IrToTsTypeMapper.Map(enumerator.ElementType, overrides)]
        );

        return new TsMethodMember(NextMethodName, [], resultType, [new TsReturnStatement(step)]);
    }

    private static TsObjectLiteral IteratorResult(TsExpression value, bool done) =>
        new([
            new TsObjectProperty("value", value),
            new TsObjectProperty("done", new TsLiteral(done ? "true" : "false")),
        ]);

    private static TsPropertyAccess MethodOfThis(IrContractMember method) =>
        new(
            new TsIdentifier("this"),
            IrToTsNamingPolicy.ToMethodName(method.Name, method.Attributes)
        );

    /// <summary>
    /// <paramref name="ir"/> declares a member emitted as <c>next</c>, the name the
    /// JavaScript iterator protocol reserves.
    /// </summary>
    public static bool DeclaresNext(IrClassDeclaration ir) =>
        ir.Members?.Any(member => EmittedName(member) == NextMethodName) == true;

    private static string EmittedName(IrMemberDeclaration member) =>
        member is IrMethodDeclaration
            ? IrToTsNamingPolicy.ToMethodName(member.Name, member.Attributes)
            : IrToTsNamingPolicy.ToDeclaredDataMemberName(member.Name, member.Attributes);
}
