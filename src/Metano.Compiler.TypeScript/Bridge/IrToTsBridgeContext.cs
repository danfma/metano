using Metano.Compiler.IR;
using Metano.Compiler.Mappings;
using Metano.Compiler.TypeScript.AST;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// The one context the TypeScript lowering bridges thread through a file group's
/// emission: the declarative BCL mappings (<see cref="Bcl"/>), the group's cast state
/// (<see cref="Casts"/>) and, inside a class emission, the per-class backing fields
/// of the class being emitted (<see cref="ClassFields"/> —
/// <see cref="PerClassBackingFieldScope.None"/> outside any class emission).
/// <para>
/// Replacing the registry + scope parameter pair with one object keeps every internal
/// bridge method explicit about the whole context, and the non-nullable scope makes
/// forgetting it a compile error rather than a silent no-scope lowering.
/// </para>
/// </summary>
/// <param name="Bcl">The declarative BCL mappings, or <c>null</c> to emit raw
/// member accesses and calls.</param>
/// <param name="ClassFields">The backing fields in scope; never <c>null</c>.</param>
/// <param name="TypeOverrides">The <c>[ExportFromBcl]</c> type overrides
/// (<c>decimal</c> → <c>Decimal</c>) the overload dispatchers apply to the
/// parameter types and runtime checks they emit, matching the class
/// emitter's own signatures. Required, so a class emission cannot forget it;
/// <c>null</c> (outside class emission, see <see cref="For"/>) falls back to
/// the running transform's overrides (<see cref="IrToTsTypeMapper.BclOverrides"/>,
/// #525).</param>
internal sealed record IrToTsBridgeContext(
    DeclarativeMappingRegistry? Bcl,
    PerClassBackingFieldScope ClassFields,
    IrToTsTypeOverrides? TypeOverrides
)
{
    /// <summary>
    /// The cast state of the file group being transformed
    /// (<see cref="ReferenceCastLowering"/>): which classes its casts assert,
    /// and which local classes they check. <c>null</c> outside a group's
    /// transform, where every cast to a class is checked and none is recorded.
    /// </summary>
    public GroupCasts? Casts { get; private init; }

    /// <summary>
    /// The runtime type descriptors the transform emits (spec 011 D29), which
    /// every descriptor read the group renders is checked against;
    /// <see cref="Analysis.RuntimeTypeReachabilityResult.Empty"/> outside a
    /// group's transform.
    /// </summary>
    public Analysis.RuntimeTypeReachabilityResult RuntimeTypes { get; private init; } =
        Analysis.RuntimeTypeReachabilityResult.Empty;

    /// <summary>
    /// The registrations of the file group being transformed (see
    /// <see cref="RuntimeTypeRegistrationSite"/>); <c>null</c> when no <c>GetType()</c> of the
    /// compilation registers a class.
    /// </summary>
    public RuntimeTypeRegistrationSite? RuntimeTypeRegistrations { get; private init; }

    /// <summary>
    /// The active reified type-parameter scope for the member/constructor/body
    /// being lowered (spec 011 W5-5(g)).
    /// </summary>
    public TsTypeParameterScope TypeParameters { get; init; } = TsTypeParameterScope.Empty;

    /// <summary>
    /// The identifier <c>this</c> lowers to: <c>this</c> itself, or the
    /// explicit receiver parameter of a free function that stands for an
    /// instance member (the <c>self</c> of a <c>[PlainObject]</c> helper), so
    /// every <c>this</c> of the body — in any statement or expression — names
    /// the receiver (#652).
    /// </summary>
    public string ThisReceiver { get; private init; } = "this";

    /// <summary>
    /// The closed type being emitted when its family lowers to a union (spec 010
    /// FR-C5): its <c>this</c> read as a value is asserted to the union, and its own
    /// name in value position names the runtime class. <c>null</c> elsewhere.
    /// </summary>
    public ClosedSelfLowering? ClosedSelf { get; init; }

    /// <summary>
    /// Whether the class being emitted tests an exact class through <c>isSameClass</c>
    /// (<see cref="IrClassDeclaration.ComparesTypeArguments"/>), which compares no type
    /// arguments while they live in the instance slot.
    /// </summary>
    public bool ComparesTypeArguments { get; init; }

    /// <summary>
    /// The number of types on the <c>BaseType</c> chain of the class being
    /// emitted, <c>System.Object</c> included; only its uniqueness along one
    /// chain matters (<see cref="TsHoistedBodyMember.IteratorNameOf"/>).
    /// </summary>
    public int InheritanceDepth { get; init; }

    /// <summary>The exact access being mapped as a call target: its invocation already
    /// reports an unmapped Temporal or collection member. Cleared before mapping its
    /// receiver, so receiver and method-group reads still report.</summary>
    public IrMemberAccess? CallTargetReportedByInvocation { get; init; }

    /// <summary>
    /// The imported names a constructor parameter or local shadows, each with
    /// the alias a read of the import spells instead (W10-1b): the instance
    /// initializers a constructor stores run in its scope. Empty outside a
    /// class's constructor and instance member initializers.
    /// </summary>
    public System.Collections.Immutable.ImmutableDictionary<
        string,
        string
    > ShadowedImports { get; init; } =
        System.Collections.Immutable.ImmutableDictionary<string, string>.Empty;

    public IrToTsBridgeContext WithTypeParameters(TsTypeParameterScope scope) =>
        this with
        {
            TypeParameters = scope,
        };

    /// <summary>
    /// The context of a free function whose instance receiver is the
    /// parameter <paramref name="receiver"/> (see <see cref="ThisReceiver"/>).
    /// </summary>
    public IrToTsBridgeContext WithThisReceiver(string receiver) =>
        this with
        {
            ThisReceiver = receiver,
        };

    /// <summary>
    /// Whether the class being emitted overrides <c>Message</c>, so its
    /// <c>base.Message</c> reads lower to the kept base message
    /// (<see cref="IrToTsExceptionConstructionBridge.TryMapKeptBaseMessageRead"/>).
    /// </summary>
    public bool KeepsBaseMessage { get; init; }

    /// <summary>
    /// The generated locals (<c>$</c>-names) the enclosing lowered loops
    /// declare, which no temporary of a nested statement list may reuse
    /// (<see cref="TsTemporaries"/>).
    /// </summary>
    public System.Collections.Immutable.ImmutableHashSet<string> ReservedLocals { get; init; } =
        System.Collections.Immutable.ImmutableHashSet<string>.Empty;

    /// <summary>
    /// The statement list being lowered, whose head declares the temporaries
    /// an expression in it needs (spec 011 contracts/runtime-collections.md §
    /// Indexer compound assignments); <c>null</c> outside a statement list (a
    /// field or static initializer, a constructor-initializer argument).
    /// </summary>
    public TsTemporaries? Temporaries { get; init; }

    /// <summary>
    /// What each bound current-element name of an enclosing
    /// <c>IrIndexerUpdateExpression</c> renders as (the element read, or the
    /// temporary that holds it).
    /// </summary>
    public System.Collections.Immutable.ImmutableDictionary<
        string,
        TsExpression
    > BoundElements { get; init; } =
        System.Collections.Immutable.ImmutableDictionary<string, TsExpression>.Empty;

    /// <summary>
    /// The parameter of the JS <c>catch</c> the position is lowered into, which
    /// a <c>throw;</c> rethrows; <c>null</c> outside a catch clause's body.
    /// </summary>
    public string? CaughtValue { get; private init; }

    /// <summary>
    /// The context of a catch clause's body, whose <c>throw;</c> statements
    /// rethrow <paramref name="caughtValue"/>: the parameter of the JS
    /// <c>catch</c> the clause lowers into.
    /// </summary>
    public IrToTsBridgeContext Rethrowing(string caughtValue) =>
        this with
        {
            CaughtValue = caughtValue,
        };

    /// <summary>
    /// The root context of one file group's transform: the context of a
    /// position outside class emission (module functions, plain objects,
    /// branded structs, static operators, JSX components, entry-point bodies),
    /// where no backing field is ever recognized and the type mapper applies
    /// the transform's ambient type overrides,
    /// carrying the group's <paramref name="casts"/> and the transform's
    /// <paramref name="runtimeTypes"/>. A class emission derives
    /// its own context from it.
    /// </summary>
    public static IrToTsBridgeContext ForGroup(
        DeclarativeMappingRegistry? bclRegistry,
        GroupCasts casts,
        Analysis.RuntimeTypeReachabilityResult runtimeTypes,
        RuntimeTypeRegistrationSite? runtimeTypeRegistrations = null
    ) =>
        For(bclRegistry) with
        {
            Casts = casts,
            RuntimeTypes = runtimeTypes,
            RuntimeTypeRegistrations = runtimeTypeRegistrations,
        };

    /// <summary>
    /// A context outside any file group's transform: no backing field, no type
    /// override, no group cast state. Besides tests, it lowers only positions
    /// that cannot hold an explicit reference cast, so the missing
    /// <see cref="Casts"/> cannot change their output: the parameterless
    /// <c>new S()</c> of a struct's default value and the constant default of
    /// an <c>[ObjectArgs]</c> parameter. Every other position inside a group
    /// lowers through a context derived from <see cref="ForGroup"/>.
    /// </summary>
    public static IrToTsBridgeContext For(DeclarativeMappingRegistry? bclRegistry) =>
        new(bclRegistry, PerClassBackingFieldScope.None, TypeOverrides: null);
}
