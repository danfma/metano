using Microsoft.CodeAnalysis;

namespace Metano.Compiler.Extraction;

/// <summary>
/// Everything an IR extractor needs beyond its syntax and semantic model:
/// the cross-package type-origin resolver, the compilation (null in
/// shape-only mode), the target's overload-grouping policy (which names the
/// language target), and the target's local-naming
/// decision the local-name disambiguator maps bindings through (#398). One
/// immutable object threads through every extractor — type, member, module
/// function, statement, expression — replacing the
/// <c>originResolver / compilation / target / localNaming</c> parameter
/// clump, so a new extraction input reaches every nested extractor by
/// construction instead of by threading one more optional parameter.
/// </summary>
public sealed record IrExtractionContext(
    IrTypeOriginResolver? OriginResolver = null,
    Compilation? Compilation = null,
    OverloadGroupingPolicy? GroupingPolicy = null,
    LocalNaming? LocalNaming = null
)
{
    private readonly bool _keepsCallEvaluationOrder;

    /// <summary>Shape-only extraction: no resolver, compilation or target.</summary>
    public static IrExtractionContext Empty { get; } = new();

    /// <summary>Whether the target lowers block-scoped callable declarations.</summary>
    public bool LowersLocalFunctions { get; init; }

    /// <summary>Extract raw IR before closing the local-function capture graph.</summary>
    internal bool DefersLocalFunctionCapture { get; init; }

    /// <summary>
    /// What the overload groups depend on besides the symbols (spec 013
    /// FR-039): the language target and the names it emits synthesized
    /// value-equality members under. A target passes its single instance;
    /// without one there is no target and no synthesized member joins a group.
    /// </summary>
    public OverloadGroupingPolicy GroupingPolicy { get; init; } =
        GroupingPolicy ?? OverloadGroupingPolicy.For(null);

    /// <summary>The language target, the one <see cref="GroupingPolicy"/> names.</summary>
    public Metano.Annotations.TargetLanguage? Target => GroupingPolicy.Target;

    /// <summary>The numeric conversions the core makes explicit for <see cref="Target"/>.</summary>
    internal NumericLoweringRules NumericLowering => NumericLoweringRules.For(Target);

    /// <summary>
    /// Whether the target prints the user-defined operator shapes as the
    /// source wrote them, as it did before baseline FR-077 / FR-079 gave
    /// them nodes (Dart, transitionally; see <c>DartUserOperatorForms</c>).
    /// Such a target gets no <c>MS0001</c> for the shapes no target calls
    /// yet (a condition tested through a user <c>true</c> operator, a user
    /// <c>&amp;&amp;</c> / <c>||</c>, an operator or conversion of a
    /// <c>[PlainObject]</c> type, a C# 14 instance compound or increment
    /// operator), and a compound assignment through an operator the
    /// extraction does not apply keeps its instance-helper call
    /// (<c>x = x.$add(y)</c>), so its output and diagnostics stay as they were.
    /// </summary>
    internal bool KeepsUserOperatorSourceForms => Target == Metano.Annotations.TargetLanguage.Dart;

    /// <summary>
    /// Whether the target keeps the operations a <c>dynamic</c> value binds at
    /// run time in the symbol-less form the extraction gave them before
    /// spec 011 FR-030 (Dart until after 3.0.0, D28): no dynamic nodes, no
    /// runtime numeric conversions, no late-bound dispatch and no
    /// <c>MS0053</c>, so its output and diagnostics stay as they were. Only
    /// the <c>dynamic</c> type itself is mapped, which Dart renders as before.
    /// </summary>
    internal bool KeepsDynamicSourceForms => Target == Metano.Annotations.TargetLanguage.Dart;

    /// <summary>
    /// Whether the target keeps <c>GetType()</c> and <c>typeof</c> in the form
    /// the extraction gave them before spec 011 stage 011b (Dart until after
    /// 3.0.0, D28): <c>GetType()</c> as an ordinary call and <c>typeof</c> as an
    /// unsupported expression (MS0001), with no runtime-type node, so its output
    /// and diagnostics stay as they were.
    /// </summary>
    internal bool KeepsReflectionSourceForms => Target == Metano.Annotations.TargetLanguage.Dart;

    /// <summary>
    /// Whether the target's runtime runs C#'s delegate operations (FR-124):
    /// combine, remove, event subscription, equality and method group binding.
    /// Where it does not (Dart, whose tear-offs bind and compare natively), a
    /// combine, remove or subscription is reported instead.
    /// </summary>
    internal bool RunsDelegateOperations => Target != Metano.Annotations.TargetLanguage.Dart;

    /// <summary>
    /// Whether the target can assign a local inside a test expression and go
    /// on testing (an assignment in a comma expression:
    /// <c>($subject0 = next(), true) &amp;&amp; …</c>), so a pattern that binds
    /// nothing can capture a subject it reads more than once in a synthesized
    /// designator (#735). Dart has no such form and keeps the uncaptured one.
    /// </summary>
    internal bool HasAssignmentInTestForm => Target != Metano.Annotations.TargetLanguage.Dart;

    /// <summary>
    /// Whether the target declares <c>System.IDisposable</c>, so a <c>using</c>
    /// statement or declaration lowers to the <c>try</c>/<c>finally</c> the C#
    /// specification defines it as (FR-111). Dart declares none and keeps MS0001.
    /// </summary>
    internal bool LowersUsingStatements => DisposableInterfaces.IsDeclaredBy(Target);

    /// <summary>
    /// Whether the target declares <c>using</c> resources natively, disposing them through
    /// <c>IDisposable</c> when their scope exits (TypeScript's <c>using</c> declaration):
    /// a <c>using</c> whose resource is an <c>IDisposable</c> then stays a declaration
    /// marked <see cref="Metano.Compiler.IR.IrVariableDeclaration.IsUsing"/> instead of
    /// lowering to <c>try</c>/<c>finally</c> (FR-111). <c>false</c>, the default, keeps the
    /// lowering: a target without the form, or one whose project opts out of it.
    /// </summary>
    public bool EmitsUsingDeclarations { get; init; }

    /// <summary>
    /// Whether the target's BCL collections are its native ones (Dart until
    /// spec 011 FR-038, D28): such a target gets the pre-011c lowering of every
    /// collection construct (the 2.x element-access reads, writes and
    /// compound updates, <c>r[length - n]</c>, no array-to-interface
    /// conversion, the 2.x diagnostics), so its output and diagnostics stay as
    /// they were; every other target gets the structured nodes of stage 011c
    /// (spec 011 data-model § 2, W4-31).
    /// </summary>
    internal bool KeepsNativeCollections => KeepsNativeCollectionsFor(Target);

    /// <summary>
    /// Whether the target keeps C#'s argument evaluation order on calls and
    /// constructions. Redirecting <c>: this(...)</c> chains still follow
    /// <see cref="KeepsArgumentEvaluationOrder"/>.
    /// </summary>
    public bool KeepsCallEvaluationOrder
    {
        get => KeepsArgumentEvaluationOrder || _keepsCallEvaluationOrder;
        init => _keepsCallEvaluationOrder = value;
    }

    /// <summary>
    /// Post-extraction fixpoint analysis of reified type parameters (spec 011
    /// FR-024, stage 011d).
    /// </summary>
    public Analysis.ReifiedTypeAnalysisResult ReifiedTypeAnalysis { get; init; } =
        Analysis.ReifiedTypeParameterAnalysis.Disabled;

    /// <summary>
    /// The port through which a target says that it cannot print a value of a
    /// type at a default-text site (an interpolation hole, a concatenation
    /// operand, a <c>ToString()</c> that binds to <c>object</c>'s or a record's
    /// synthesized one): it returns the reason, which the extractor reports as
    /// <c>MS0001</c> (a warning) at the site, or <c>null</c> when the target
    /// prints the type. TypeScript answers for a <c>[PlainObject]</c> type, which
    /// has no class (baseline FR-094.4). <c>null</c>, the default, for a target
    /// that prints every type (Dart): nothing is reported.
    /// </summary>
    public Func<INamedTypeSymbol, string?>? UnprintableTextReason { get; init; }

    /// <summary>
    /// Whether the target gives a struct that declares a constructor a zero
    /// value of its own (#802), so <c>default(S)</c> lowers to a struct-default
    /// construction (<see cref="Metano.Compiler.IR.IrNewExpression.IsStructDefault"/>):
    /// TypeScript reads it from the struct's <c>$default()</c> factory. <c>false</c>,
    /// the default, for a target with no such value: <c>default(S)</c> keeps the
    /// placeholder and its MS0001 warning (Dart).
    /// </summary>
    public bool EmitsStructZeroValue { get; init; }

    /// <summary>
    /// A target capability: whether the target erases <c>CancellationToken</c>, so
    /// <c>default(CancellationToken)</c> needs no literal there (#625). <c>false</c>,
    /// the default, keeps the placeholder and its MS0001 warning (Dart).
    /// </summary>
    public bool ErasesCancellationToken { get; init; }

    /// <summary>
    /// A target capability: whether the target lowers a <c>params</c> parameter to a
    /// rest parameter, which cannot hold <c>null</c> (TypeScript). An array passed to a
    /// transpiled <c>params</c> parameter then counts as empty when it is <c>null</c>
    /// (#739, #756): a constant <c>null</c> is dropped and reported as MS0001, and a
    /// value not proved non-null by construction or by declaration spreads through
    /// <c>?? []</c>. <c>false</c>, the default, for a target whose <c>params</c> is a
    /// plain list parameter that holds <c>null</c> as C# does (Dart).
    /// </summary>
    public bool LowersParamsToRestParameters { get; init; }

    /// <summary>
    /// A target capability: whether the target lowers an interpolated string
    /// converted to a custom interpolated-string handler to the handler pattern
    /// Roslyn bound (FR-112): the construction, one <c>Append*</c> call per
    /// part, then the handler. Opt-in, and a rollout choice rather than an
    /// inability: the lowering uses only nodes every target prints. A target
    /// that leaves it unset gets <c>MS0001</c> (an error) at each such
    /// conversion. Dart leaves it unset until its output is verified (a
    /// <c>dart analyze</c> of a lowered handler and a run against .NET).
    /// </summary>
    public bool LowersInterpolatedStringHandlers { get; init; }

    /// <summary>
    /// Whether the target prints the comments of an empty block (#815), which extraction
    /// then carries as <see cref="Metano.Compiler.IR.IrCommentStatement"/>s. <c>false</c>,
    /// the default, leaves the block without statements (Dart).
    /// </summary>
    public bool KeepsEmptyBlockComments { get; init; }

    /// <summary>The target lowers statically satisfied pattern filters without runtime type tests.</summary>
    public bool LowersStaticallySatisfiedPatterns { get; init; }

    /// <summary>
    /// Whether the target supports sized generic arrays using available reified defaults (#840).
    /// </summary>
    public bool LowersGenericArrayCreation { get; init; }

    /// <summary>
    /// Whether a target rejects rank greater than one at the array creation,
    /// rather than allowing the legacy rank-erasing array-literal path (#840).
    /// Independent of support for sized generic defaults.
    /// </summary>
    public bool RejectsRectangularArrayCreation { get; init; }

    /// <summary>
    /// The port through which a target says which types it emits with an
    /// addressable form per constructor overload — TypeScript a selector and,
    /// for a concrete type, a factory (spec 013 FR-007, FR-008, DECIDED-10),
    /// Dart a named constructor (FR-022, DECIDED-14) — so the extractor
    /// lowers calls into them to the overload Roslyn resolved
    /// (<see cref="DispatchedConstructorCalls"/>). <c>null</c>, the default,
    /// for a target that emits none: every construction and base call then
    /// keeps its source arguments and the target's dispatcher.
    /// </summary>
    public Func<INamedTypeSymbol, bool>? EmitsConstructorSelectors { get; init; }

    /// <summary>
    /// Whether the target declares an addressable fast path for a method of
    /// a <c>[Branded]</c> / <c>[InlineWrapper]</c> type when its group is
    /// dispatched (issue #569), so the extractor binds a call or method
    /// group to the overload Roslyn resolved, as it does for any class. A
    /// port, like <see cref="EmitsConstructorSelectors"/>: how a branded type
    /// lowers — and so which of its members exist to be called — is the
    /// target's own decision. TypeScript answers for the static methods its
    /// companion namespace exports (<c>Tag.sU</c> beside the dispatcher
    /// <c>Tag.s</c>) and for the methods of a wrapper it lowers to a class.
    /// <c>null</c> for a target that declares one member per group: every
    /// such call keeps the source form (Dart).
    /// </summary>
    public Func<IMethodSymbol, bool>? EmitsBrandedFastPath { get; init; }

    /// <summary>
    /// The port through which a target says whether it gives an exception type
    /// without a declaration of its own (a BCL one, mostly) a runtime class
    /// that tells it apart (spec 011 FR-014): TypeScript answers from its
    /// <c>[ExportFromBcl]</c> mapping of the <c>metano-runtime</c> exception
    /// classes. Where it answers <c>false</c>, the extractor reports
    /// <c>MS0001</c> at a construction (the target throws its
    /// <c>Exception</c>) and <c>MS0045</c> at a type test (<c>is</c>,
    /// <c>as</c>, a pattern, a <c>catch</c> clause), which would otherwise take
    /// every exception. <c>null</c>, the default, for a target that tests
    /// every exception type natively (Dart): nothing is reported.
    /// </summary>
    public Func<INamedTypeSymbol, bool>? HasExceptionRuntimeClass { get; init; }

    /// <summary>
    /// The port through which a target that keeps a native collection for
    /// <c>ReadOnlyDictionary&lt;K, V&gt;</c> and <c>FrozenDictionary&lt;K, V&gt;</c>
    /// says how far that collection answers a member of theirs, or a BCL method
    /// that reads or makes one, so the
    /// extractor reports <c>MS0001</c> at a use it cannot answer, at a type test
    /// naming one of them and at a conversion that would let the collection be
    /// written. <c>null</c>, the default, for a target that lowers both to
    /// classes of their own (TypeScript): nothing is reported.
    /// </summary>
    public Func<ISymbol, NativeMemberSupport>? NativeReadOnlyDictionaryMemberSupport { get; init; }

    /// <summary>
    /// The port through which a target says, best effort from the symbol, the
    /// name it declares a member under (its <c>[Name]</c> or its naming
    /// policy: TypeScript camelCases <c>Total</c> to <c>total</c>), so the
    /// extractor can warn when a
    /// verbatim <c>dynamic</c> access on an <c>AsDynamic()</c> result names a
    /// member of the receiver's static type that is emitted under another
    /// name (<c>MS0057</c>, spec 011 FR-036). <c>null</c>, the default, for a
    /// target that reports nothing.
    /// </summary>
    public Func<ISymbol, string>? EmittedMemberName { get; init; }

    /// <summary>
    /// A target capability: whether the target keeps C#'s evaluation order
    /// for a call, construction or <c>: this(...)</c> chain whose named
    /// arguments are out of parameter order
    /// (<see cref="IR.IrSelectedOverload.EvaluationOrder"/> when it is bound
    /// to an overload, <see cref="IR.IrCallExpression.EvaluationOrder"/>
    /// otherwise), binding them in source order. Opt-in. A target that leaves it unset
    /// passes them in parameter order, which cannot differ from C# while at
    /// most one evaluation is order-sensitive; with two or more the extractor
    /// reports <c>MS0001</c> at the call.
    /// </summary>
    public bool KeepsArgumentEvaluationOrder { get; init; }

    /// <summary>
    /// The port through which a target says whether a declarative mapping
    /// (<c>[MapMethod]</c>) of its own lowers the overload a call to a BCL
    /// method binds to when the extracted call passes the given number of
    /// arguments (the count of the IR arguments its BCL mapper filters on:
    /// the written ones, or one per parameter when an argument is named), by
    /// the same overload filter its BCL mapper applies, so the extractor
    /// reports a <c>System.Linq</c> or <c>System.MemoryExtensions</c> method
    /// that nothing lowers instead of leaving it a member call on the
    /// receiver (#648, #657), and an intrinsic lowering (<c>decimal.Parse</c>)
    /// yields to the target's own mapping (#651). <c>null</c>, the default,
    /// for a target that reports none of these calls: every such call keeps
    /// its source form.
    /// <para>
    /// TODO(#657): the answer ignores <c>WhenArg0StringEquals</c>, which the
    /// mapper tests on the lowered arguments, so a call whose only entries
    /// carry that filter counts as lowered. It describes a TypeScript
    /// decision and belongs to that target together with the runtime
    /// signature table.
    /// </para>
    /// </summary>
    public Func<IMethodSymbol, int, bool>? LowersByDeclarativeMapping { get; init; }

    /// <summary>
    /// Whether the target lowers a call to a BCL member, called with the given
    /// number of arguments, through its declarative mappings. Asked for the
    /// members of <c>Span&lt;T&gt;</c> / <c>ReadOnlySpan&lt;T&gt;</c> and for the
    /// <c>string</c> members a <c>ReadOnlySpan&lt;char&gt;</c> lowers to (spec 011
    /// FR-059): a member it does not lower reports <c>MS0001</c> and lowers to the
    /// throwing placeholder, so it never runs a member of the same name on the
    /// viewed value. Narrower than <see cref="LowersByDeclarativeMapping"/>: a target
    /// can answer it without reporting its <c>System.MemoryExtensions</c> calls.
    /// <c>null</c>, the default, lowers every member by name.
    /// </summary>
    public Func<IMethodSymbol, int, bool>? LowersMappedMember { get; init; }

    /// <summary>
    /// The port through which a target says that its own operators do not work on the
    /// values of the Temporal-backed BCL types, so the extractor lowers their C# operators
    /// to calls of the <c>op_</c> methods (#867). TypeScript sets it. <c>false</c>, the
    /// default, keeps the native operators (Dart).
    /// </summary>
    public bool LowersTemporalOperators { get; init; }

    /// <summary>
    /// The port through which a target says that it cannot honor a user-defined operator
    /// C# applies where the IR holds no call for it (see
    /// <see cref="UnappliedOperatorSite"/>): it returns the diagnostic the extractor reports
    /// at the site, or <c>null</c> when the operator does no harm there. TypeScript answers
    /// for the operators of the Temporal-backed types. <c>null</c>, the default, reports
    /// nothing (Dart).
    /// </summary>
    public Func<
        IMethodSymbol,
        UnappliedOperatorSite,
        Location,
        Diagnostics.MetanoDiagnostic?
    >? UnappliedOperatorDiagnostic { get; init; }

    /// <summary>
    /// The port through which a target says which format strings it honors
    /// (baseline FR-051, #323): its runtime's numeric formatters and the
    /// formats a BCL type prints as its clause-free text. <c>null</c>, the default,
    /// fails closed: the extractor reports every interpolation format or
    /// alignment clause and every <c>ToString(format)</c> it governs, naming
    /// <see cref="Target"/>. TypeScript sets it (<c>metano-runtime</c>'s
    /// formatters); Dart honors no clause yet and leaves it unset.
    /// </summary>
    public IFormatStringCapability? FormatStrings { get; init; }

    /// <summary>
    /// <see cref="KeepsNativeCollections"/> for a code path that holds only the
    /// target language (the type mapper, the overload-group reporters).
    /// </summary>
    internal static bool KeepsNativeCollectionsFor(Metano.Annotations.TargetLanguage? target) =>
        target == Metano.Annotations.TargetLanguage.Dart;

    /// <summary>
    /// The context of a constant parameter default: the origin resolver
    /// alone. It names no local, so it needs no local naming, and it drops
    /// the target and the compilation as defaults always have: a constant
    /// needs neither a target-specific rewrite (the Temporal comparisons) nor
    /// a second semantic model. The target capabilities
    /// (<see cref="EmitsConstructorSelectors"/>,
    /// <see cref="EmitsBrandedFastPath"/>,
    /// <see cref="KeepsArgumentEvaluationOrder"/>,
    /// <see cref="HasExceptionRuntimeClass"/>,
    /// <see cref="NativeReadOnlyDictionaryMemberSupport"/>,
    /// <see cref="FormatStrings"/>, <see cref="LowersMappedMember"/>) are dropped
    /// on purpose: each one binds a constructor call, a method call, a call with
    /// named arguments or a formatted value, answers for an exception
    /// construction or type test, or for a mapped member call, and a C# default
    /// value is a constant,
    /// <c>default</c> or a parameterless struct construction, which holds
    /// none of them. <see cref="EmitsStructZeroValue"/> is kept: a <c>default</c>
    /// parameter value of a struct is exactly the zero value it answers for, and
    /// so is <see cref="ReifiedTypeAnalysis"/>, which says which type arguments that
    /// zero value reads (#851). <see cref="ErasesCancellationToken"/> is kept
    /// too: <c>CancellationToken token = default</c> is such a parameter.
    /// </summary>
    public IrExtractionContext ForConstantDefault() =>
        new(OriginResolver)
        {
            EmitsStructZeroValue = EmitsStructZeroValue,
            ErasesCancellationToken = ErasesCancellationToken,
            ReifiedTypeAnalysis = ReifiedTypeAnalysis,
        };
}
