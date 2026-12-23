using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Metano.Annotations;
using Metano.Compiler.Analysis;
using Metano.Compiler.Diagnostics;
using Metano.Compiler.Frontend.Roslyn;
using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Metano.Compiler.Extraction;

/// <summary>
/// Extracts a Roslyn <see cref="ExpressionSyntax"/> into a semantic
/// <see cref="IrExpression"/>. The extractor covers the foundational subset —
/// literals, identifiers, <c>this</c>/<c>base</c>, binary/unary operators, member
/// access, invocation, object creation, assignment, conditionals. Features that
/// require specialized handling (patterns, LINQ, lambdas, string interpolation)
/// are emitted as <see cref="IrUnsupportedExpression"/> placeholders until later
/// phases add explicit support — this keeps the API total while letting callers
/// detect and fall back to legacy handling.
/// </summary>
public sealed partial class IrExpressionExtractor
{
    /// <summary>The <c>not null</c> pattern a nullable relational pattern implies.</summary>
    private static readonly IrPattern NotNullPattern = new IrLogicalPattern(
        IrLogicalOp.Not,
        new IrConstantPattern(new IrLiteral(null, IrLiteralKind.Null)),
        null
    );

    private const string CallerArgumentExpressionAttribute =
        "System.Runtime.CompilerServices.CallerArgumentExpressionAttribute";

    private readonly SemanticModel _semantic;
    private readonly IrExtractionContext _context;
    private readonly ExceptionRuntimeClassReporter _exceptionClassReporter;

    // Shorthands for the two context inputs read at dozens of type-mapping
    // sites across the partial files.
    private readonly IrTypeOriginResolver? _originResolver;
    private readonly Metano.Annotations.TargetLanguage? _target;

    /// <summary>
    /// The local-binding renames of the body being extracted (#398), handed
    /// in by the extractor that computed them so identifier reads, lambda
    /// parameters, pattern designators and out-vars name the same symbol the
    /// declarations named. Null until a map is supplied: a standalone
    /// initializer then computes its own (<see cref="ExtractStandalone"/>).
    /// </summary>
    private LocalBindingNames? _localNames;

    /// <summary>
    /// Tracks the set of <c>[Inline]</c> members currently being
    /// expanded so cyclic references (<c>[Inline] A =&gt; B</c>,
    /// <c>[Inline] B =&gt; A</c>) bail out rather than recurse
    /// indefinitely. Shared across nested extractors spawned during
    /// an <c>[Inline]</c> expansion so the cycle set survives the
    /// jump to the initializer's semantic model — an earlier
    /// iteration created a fresh set per nested extractor, which
    /// defeated the guard.
    /// </summary>
    private readonly HashSet<ISymbol> _inlineExpanding;

    private static readonly AsyncLocal<PrimaryCtorExtractionScope?> _primaryCtorScope = new();

    /// <summary>
    /// The primary-constructor facts of the type whose members are being
    /// extracted: the captured parameters whose reads are rewritten to
    /// <c>this._field</c> (so the emitted code goes through the synthesized
    /// field instead of an out-of-scope parameter binding), and whether the
    /// initializers run in the constructor body. Stored in an
    /// <see cref="AsyncLocal{T}"/> to scope it to a single type's member-body
    /// extraction without threading an extra parameter through every
    /// extractor constructor; tests run concurrently each see their own
    /// value. <c>null</c> outside that scope.
    /// </summary>
    internal static PrimaryCtorExtractionScope? PrimaryCtorScope
    {
        get => _primaryCtorScope.Value;
        set => _primaryCtorScope.Value = value;
    }

    /// <summary>
    /// When an <c>[Inline]</c> method is being expanded, the outer
    /// extractor binds each of the method's parameter symbols to the
    /// caller's argument expressions here. Identifier resolution
    /// checks this map first so parameter uses inside the body
    /// substitute to the caller's IR instead of re-resolving to the
    /// (uninvokable) parameter symbol.
    /// </summary>
    private readonly IReadOnlyDictionary<ISymbol, IrExpression>? _inlineParameterSubs;

    /// <summary>
    /// The allocator of the synthesized <see cref="Metano.Compiler.IR.IrLetExpression"/>
    /// temporaries of one body (<c>receiver$temp$N</c>, <c>tuple$temp$N</c>).
    /// Every kind draws from it, so each nested binding gets a unique suffix
    /// and an inner one cannot shadow an outer one; an extractor that lowers
    /// part of the same body (a PlainObject chain hop) shares it.
    /// </summary>
    private readonly TemporaryNames _temporaries;

    /// <summary>
    /// Counter for the synthesized <c>$subjectN</c> locals that capture an
    /// <c>is</c> subject evaluated once (see <c>ExtractIsPattern</c>).
    /// <c>$</c> keeps them clear of every C# identifier.
    /// </summary>
    private int _patternSubjectCounter;

    /// <summary>
    /// The receiver syntax of the null-conditional access whose steps
    /// <see cref="LowerConditionalContinuation"/> is extracting; <c>null</c>
    /// outside one. Kept as extractor state rather than threaded through
    /// <see cref="Extract"/> because every receiver-aware lowering reaches
    /// the receiver by extracting its syntax: <see cref="Extract"/> answers
    /// that syntax with an <see cref="IrConditionalReceiver"/>, so the
    /// receiver is never re-extracted.
    /// </summary>
    private ExpressionSyntax? _conditionalReceiverSyntax;

    /// <summary>The syntax origins take their <see cref="IrMemberOrigin.Span"/> from.</summary>
    private SyntaxNode? _memberUseSite;

    /// <summary>
    /// Whether the target lowers a construction through the <c>create({...})</c>
    /// factory (#739): TypeScript only, since Dart has no object-literal expression.
    /// </summary>
    private bool HonorsObjectArgsConstructors =>
        _target is null or Metano.Annotations.TargetLanguage.TypeScript;

    private string NextReceiverTempName() => _temporaries.Next("receiver$temp$");

    /// <summary>A fresh temporary holding one operand value of a tuple comparison.</summary>
    private string NextTupleOperandTempName() => _temporaries.Next("tuple$temp$");

    /// <summary>A fresh name for the element a converted spread maps over.</summary>
    private string NextSpreadElementName() => _temporaries.Next("element$temp$");

    public IrExpressionExtractor(SemanticModel semanticModel, IrExtractionContext context)
        : this(semanticModel, context, localNames: null) { }

    internal IrExpressionExtractor(
        SemanticModel semanticModel,
        IrExtractionContext context,
        LocalBindingNames? localNames,
        HashSet<ISymbol>? inlineExpanding = null,
        IReadOnlyDictionary<ISymbol, IrExpression>? inlineParameterSubs = null,
        TemporaryNames? temporaries = null
    )
    {
        _semantic = semanticModel;
        _context = context;
        _exceptionClassReporter = new ExceptionRuntimeClassReporter(context);
        _originResolver = context.OriginResolver;
        _target = context.Target;
        _localNames = localNames;
        _inlineExpanding = inlineExpanding ?? new HashSet<ISymbol>(SymbolEqualityComparer.Default);
        _inlineParameterSubs = inlineParameterSubs;
        _temporaries = temporaries ?? new TemporaryNames();

        // Invocation rewriter chain (#221 — invocation rewriter
        // extraction). Order is load-bearing — see each rewriter's
        // class doc for the priority tier the entry occupies.
        //
        // Pre-pass concerns (LINQ chain detection, queryable-trigger
        // diagnostics) stay above the chain in ExtractInvocation
        // because they don't share the "match-or-decline" contract.
        //
        // [Emit] templates, [Import] facades, [Inline] expansion,
        // and extension-method lowering stay BELOW the chain in the
        // inline cascade for now. They each own mutable state
        // (inline-expansion recursion guard, attribute-driven facade
        // builders) that's still threaded through extractor fields;
        // migrating them into rewriters needs that state ownership
        // sorted first and lands in later PRs of #221.
        var helpers = new Invocation.InvocationLoweringHelpers(
            ApplyParamsSpread: ApplyParamsSpread,
            BuildOrigin: BuildOrigin,
            InParameterOrder: InParameterOrder,
            MapTypeRef: t => IrTypeRefMapper.Map(t, _originResolver, _target),
            Target: _target
        );

        _invocationRewriters = new Invocation.IInvocationRewriter[]
        {
            // The Metano interop surface (Js.Code, UnsafeCast, AsDynamic) first:
            // no other lowering applies to it.
            new Invocation.InteropCallRewriter(RewriteInteropCall),
            new Invocation.DelegateInvokeRewriter(helpers),
            new Invocation.DictionaryKeysContainsRewriter(helpers),
            new Invocation.IntrinsicBclLoweringTable(
                semanticModel.Compilation,
                helpers,
                context.LowersByDeclarativeMapping
            ),
            new Invocation.EmitOrImportRewriter(helpers),
            // Bespoke callback (not via helpers) — inline expansion is tied
            // to the extractor's mutable recursion-guard state; see the
            // rewriter's class doc for the ownership rationale.
            new Invocation.InlineMethodExpansionRewriter(TryExpandInlineMethod),
            // Bespoke callback — extension-call resolution shares helpers
            // (`IsTranspilableExtensionContainer`, `BuildExtensionHelperCall`)
            // with the property-access and assignment paths; threading
            // those through the rewriter façade would touch 5+ call sites
            // for one rewriter's benefit.
            new Invocation.ExtensionMethodRewriter(TryRewriteExtensionCall),
            // Governs `ToString(format)` of a BCL type: reports a format the
            // target does not format as .NET does (#323).
            new Invocation.UnsupportedFormatCallRewriter(RewriteUnsupportedFormatCall),
            // These three must stay last: they lower or report the span member
            // (#730), LINQ (#648) and MemoryExtensions (#657) calls none of the
            // entries above lowered.
            new Invocation.SpanCallRewriter(RewriteSpanCall),
            new Invocation.UnsupportedLinqCallRewriter(RewriteUnsupportedLinqCall),
            new Invocation.UnsupportedSpanCallRewriter(RewriteUnloweredSpanCall),
        };
    }

    private readonly Invocation.IInvocationRewriter[] _invocationRewriters;

    internal HashSet<ISymbol> InlineExpandingSet => _inlineExpanding;

    /// <summary>
    /// Adopts the local-binding renames of the body a statement extractor is
    /// about to extract (#398): it shares this extractor across the bodies of
    /// one member (a property's getter and setter), each with its own map.
    /// </summary>
    internal void AdoptLocalNames(LocalBindingNames names) => _localNames = names;

    private LocalBindingNames LocalNames => _localNames ?? LocalBindingNames.Empty;

    /// <summary>
    /// The IR name of a local binding's declaration site: its disambiguated
    /// name when the body's map renamed it (#398), otherwise the fallback.
    /// </summary>
    private string LocalIrNameOf(ISymbol? symbol, string identifier) =>
        LocalNames.NameOf(symbol, identifier);

    public IrExpression Extract(ExpressionSyntax expression)
    {
        ReportImplicitTupleElementOperators(expression);

        return WithForgivenNullStateAssertion(
            expression,
            WithImplicitTupleConversion(expression, ExtractWithoutTupleConversion(expression))
        );
    }

    /// <summary>
    /// <paramref name="value"/> asserted non-null where C# flow analysis proves
    /// the read non-null by a construct a static checker does not follow
    /// (<c>stack!.Value</c> earlier in the flow, #775), and the read is used as
    /// non-null; see <see cref="ForgivenNullStateReads"/>.
    /// </summary>
    private IrExpression WithForgivenNullStateAssertion(
        ExpressionSyntax expression,
        IrExpression value
    ) =>
        value is not IrUnaryExpression { Operator: IrUnaryOp.NonNullAssertion }
        && ForgivenNullStateReads.ProofOf(_semantic, expression) is { } proof
            ? new IrUnaryExpression(IrUnaryOp.NonNullAssertion, value, IsPrefix: false)
            {
                FlowProof = proof,
            }
            : value;

    /// <summary>
    /// <paramref name="expression"/> with its scalar conversions, but not
    /// rebuilt as the tuple type Roslyn converts it to: for a consumer that
    /// converts the elements itself (a tuple <c>==</c>).
    /// </summary>
    private IrExpression ExtractWithoutTupleConversion(ExpressionSyntax expression) =>
        ReportedAt(MemberUseSiteOf(expression), () =>
            ExtractWithoutTupleConversionCore(expression)
        );

    /// <summary>
    /// <paramref name="extract"/> with its member uses reported at <paramref name="site"/>.
    /// </summary>
    private T ReportedAt<T>(SyntaxNode site, Func<T> extract)
    {
        var enclosingSite = _memberUseSite;
        _memberUseSite = site;

        try
        {
            return extract();
        }
        finally
        {
            _memberUseSite = enclosingSite;
        }
    }

    /// <summary>
    /// The syntax a diagnostic about a member <paramref name="expression"/> uses points at:
    /// the member's name where one is written, so the calls of a chain stay apart.
    /// </summary>
    private static SyntaxNode MemberUseSiteOf(ExpressionSyntax expression) =>
        expression switch
        {
            InvocationExpressionSyntax invocation => MemberUseSiteOf(invocation.Expression),
            MemberAccessExpressionSyntax access => access.Name,
            MemberBindingExpressionSyntax binding => binding.Name,
            _ => expression,
        };

    private IrExpression ExtractWithoutTupleConversionCore(ExpressionSyntax expression)
    {
        if (_conditionalReceiverSyntax is not null && expression == _conditionalReceiverSyntax)
            return new IrConditionalReceiver();

        if (ProbedElementOf(expression) is { } probedElement)
            return probedElement;

        if (!_context.KeepsNativeCollections)
        {
            ReportNestedArrayAsListInterface(expression);

            if (
                ReportImmutableAsMutableInterface(expression)
                | ReportImmutableAsMutableConstraint(expression)
            )
                return new IrUnsupportedExpression("ImmutableMutableBinding")
                {
                    ResultType = _semantic.GetTypeInfo(expression).ConvertedType is { } result
                        ? MapElementType(result)
                        : null,
                };
        }

        // A 64-bit constant folds to one literal, and a constant inside
        // checked / unchecked takes Roslyn's wrapped value; see
        // IrExpressionExtractor.NumericConversions.cs and .CheckedContext.cs.
        var value = UnsupportedUserTruthTest(expression)
            ?? CharSpanConversionOf(expression)
            ?? SpanValueOf(expression)
            ?? UnsupportedNativeReadOnlyDictionaryUse(expression)
            ?? UnsupportedRuntimeDictionaryCall(expression)
            ?? UnsupportedInteropUse(expression)
            ?? UnsupportedDynamicUserConversion(expression)
            ?? ImportFacadeMethodGroupOf(expression)
            ?? FoldedInt64Constant(expression)
            ?? FoldedPrimitiveLimit(expression)
            ?? FoldedCheckedContextConstant(expression)
            ?? FoldedNumberStylesConstant(expression)
            ?? InterpolatedStringHandlerOf(expression)
            ?? ExtractUnbound(expression);

        var viewedValue = WithEmptySpanForNull(expression, value);

        var collectionValue = _context.KeepsNativeCollections
            ? viewedValue
            : WithArrayToCollectionConversion(expression, viewedValue);

        return WithImplicitUserConversion(expression, viewedValue)
            ?? WithTemporalConversion(expression, value)
            ?? WithBoxingConversion(
                expression,
                WithImplicitNumericConversion(expression, collectionValue)
            );
    }

    private IrExpression ExtractUnbound(ExpressionSyntax expression) =>
        expression switch
        {
            LiteralExpressionSyntax { RawKind: (int)SyntaxKind.DefaultLiteralExpression } lit =>
                DefaultValueOf(lit, _semantic.GetTypeInfo(lit).ConvertedType),
            DefaultExpressionSyntax defaultExpr => DefaultValueOf(
                defaultExpr,
                _semantic.GetTypeInfo(defaultExpr).Type
            ),
            LiteralExpressionSyntax lit => ExtractLiteral(lit),
            IdentifierNameSyntax id => ExtractIdentifierName(id),
            FieldExpressionSyntax field => ExtractBackingFieldAccess(field),
            GenericNameSyntax generic => ExtractGenericName(generic),
            ThisExpressionSyntax => new IrThisExpression(),
            BaseExpressionSyntax => new IrBaseExpression(),
            ParenthesizedExpressionSyntax paren => Extract(paren.Expression),
            // `checked(e)` / `unchecked(e)` lowers to its operand; see
            // IrExpressionExtractor.CheckedContext.cs.
            CheckedExpressionSyntax context => Extract(context.Expression),
            BinaryExpressionSyntax bin => WithEnumResultType(bin, ExtractBinary(bin)),
            AssignmentExpressionSyntax assign
                when !assign.IsKind(SyntaxKind.SimpleAssignmentExpression) => WithEnumResultType(
                assign,
                ExtractAssignment(assign)
            ),
            AssignmentExpressionSyntax assign when IsDiscardAssignment(assign) => Extract(
                assign.Right
            ),
            AssignmentExpressionSyntax assign => ExtractAssignment(assign),
            MemberAccessExpressionSyntax member => ExtractMemberAccess(
                QualifiedMemberSyntax.Of(member)
            ),
            InvocationExpressionSyntax inv => ExtractInvocation(inv),
            BaseObjectCreationExpressionSyntax creation => ExtractCreation(creation),
            ConditionalExpressionSyntax cond => new IrConditionalExpression(
                Extract(cond.Condition),
                Extract(cond.WhenTrue),
                Extract(cond.WhenFalse)
            ),
            PrefixUnaryExpressionSyntax pre => WithEnumResultType(
                pre,
                ExtractUnary(pre, isPrefix: true)
            ),
            PostfixUnaryExpressionSyntax post => WithEnumResultType(
                post,
                ExtractUnary(post, isPrefix: false)
            ),
            CastExpressionSyntax cast => ExtractCast(cast),
            TypeOfExpressionSyntax typeOf => ExtractTypeOf(typeOf),
            AwaitExpressionSyntax aw => new IrAwaitExpression(Extract(aw.Expression)),
            ThrowExpressionSyntax throwExpr => new IrThrowExpression(Extract(throwExpr.Expression)),
            ElementAccessExpressionSyntax elem => ExtractElementAccess(elem),
            InterpolatedStringExpressionSyntax interp => ExtractInterpolatedString(interp),
            SimpleLambdaExpressionSyntax simpleLambda => ExtractSimpleLambda(simpleLambda),
            ParenthesizedLambdaExpressionSyntax parenLambda => ExtractParenthesizedLambda(
                parenLambda
            ),
            IsPatternExpressionSyntax isPattern => ExtractIsPattern(isPattern),
            SwitchExpressionSyntax switchExpr => ExtractSwitchExpression(switchExpr),
            WithExpressionSyntax withExpr => ExtractWithExpression(withExpr),
            CollectionExpressionSyntax coll => ExtractCollectionExpression(coll),
            TupleExpressionSyntax tuple => ExtractTupleLiteral(tuple),
            ConditionalAccessExpressionSyntax cond => ExtractConditionalAccess(cond),
            MemberBindingExpressionSyntax binding
                when _conditionalReceiverSyntax is not null
                    && QualifiedMemberSyntax.From(binding) is { } boundMember =>
                ExtractMemberAccess(boundMember),
            ElementBindingExpressionSyntax elementBinding
                when _conditionalReceiverSyntax is not null
                    && QualifiedMemberSyntax.ConditionalReceiverOf(elementBinding)
                        is { } receiver => ExtractElementRead(
                elementBinding,
                receiver,
                elementBinding.ArgumentList
            ),
            ArrayCreationExpressionSyntax arr
                when arr.Initializer is not null && CanExtractArrayLiteral(arr) => ArrayLiteralOf(
                arr,
                arr.Initializer
            ),
            ArrayCreationExpressionSyntax sized when TryExtractSizedArray(sized) is { } creation =>
                creation,
            ImplicitArrayCreationExpressionSyntax iarr when CanExtractArrayLiteral(iarr) =>
                ArrayLiteralOf(iarr, iarr.Initializer),
            StackAllocArrayCreationExpressionSyntax
            or ImplicitStackAllocArrayCreationExpressionSyntax
                when StackAllocatedSpanOf(expression) is { } buffer => buffer,
            // `int[] a = { 1, 2 };`: the declaration's shorthand for `new int[] { 1, 2 }`.
            InitializerExpressionSyntax
            {
                RawKind: (int)SyntaxKind.ArrayInitializerExpression,
                Parent: EqualsValueClauseSyntax,
            } shorthand when CanExtractArrayLiteral(shorthand) => ArrayLiteralOf(
                shorthand,
                shorthand
            ),
            // C# language keywords used as expressions — `string.Concat(…)`,
            // `int.Parse(…)`, etc. Resolve to the underlying BCL type so the
            // member-access lookup that wraps the expression can route to the
            // correct declarative mapping (e.g. `System.String`).
            PredefinedTypeSyntax pred => ExtractPredefinedType(pred),
            _ => ReportUnsupported(expression, expression.Kind().ToString()),
        };

    /// <summary>
    /// Reports MS0001 (UnsupportedFeature) at <paramref name="node"/> and
    /// returns the <see cref="IrUnsupportedExpression"/> placeholder the
    /// backends render as a parseable expression that throws at runtime, so
    /// one unsupported construct never aborts the whole build.
    /// </summary>
    private IrUnsupportedExpression ReportUnsupported(
        SyntaxNode node,
        string kind,
        string? message = null,
        MetanoDiagnosticSeverity severity = MetanoDiagnosticSeverity.Warning
    )
    {
        ReportUnsupportedFeature(
            node,
            message ?? $"Expression '{node}' ({kind}) is not supported by the transpiler.",
            SeverityAt(node, severity)
        );

        return new IrUnsupportedExpression(kind);
    }

    /// <summary>
    /// The severity of a report at <paramref name="node"/>: an unlowered delegate
    /// operation fails the build, whoever reports it.
    /// </summary>
    private MetanoDiagnosticSeverity SeverityAt(
        SyntaxNode node,
        MetanoDiagnosticSeverity requested
    ) => IsDelegateOperation(node) ? MetanoDiagnosticSeverity.Error : requested;

    private static void ReportUnsupportedFeature(
        SyntaxNode node,
        string message,
        MetanoDiagnosticSeverity severity = MetanoDiagnosticSeverity.Warning
    ) =>
        ExtractionDiagnostics.Report(
            new MetanoDiagnostic(
                severity,
                DiagnosticCodes.UnsupportedFeature,
                message,
                node.GetLocation()
            )
        );

    /// <summary>The neutral <see cref="IrSourceLocation"/> of <paramref name="node"/>.</summary>
    private static IrSourceLocation SourceLocationOf(SyntaxNode node)
    {
        var lines = node.GetLocation().GetLineSpan();

        return new IrSourceLocation(
            lines.Path,
            node.Span.Start,
            node.Span.Length,
            lines.StartLinePosition.Line,
            lines.StartLinePosition.Character,
            lines.EndLinePosition.Line,
            lines.EndLinePosition.Character
        );
    }

    /// <summary>
    /// Lowers a null-conditional access (<c>a?.B</c>, <c>a?.B(x).C</c>,
    /// <c>a?[i]</c>, <c>a?.B?.C</c>, <c>a?.B = c</c>). Every step after the
    /// <c>?.</c> goes through <see cref="LowerConditionalContinuation"/>;
    /// a delegate <c>?.Invoke(args)</c> and an assignment keep dedicated
    /// shapes.
    /// </summary>
    private IrExpression ExtractConditionalAccess(ConditionalAccessExpressionSyntax cond)
    {
        var target = Extract(cond.Expression);
        return LowerConditionalBinding(target, cond.Expression, cond.WhenNotNull);
    }

    private IrExpression LowerConditionalBinding(
        IrExpression receiver,
        ExpressionSyntax receiverSyntax,
        ExpressionSyntax whenNotNull
    )
    {
        switch (whenNotNull)
        {
            case InvocationExpressionSyntax inv
                when inv.Expression is MemberBindingExpressionSyntax
                    && TryLowerOptionalDelegateInvoke(receiver, inv) is { } delegateCall:
                return delegateCall;

            case MemberBindingExpressionSyntax
            or ElementBindingExpressionSyntax
            or MemberAccessExpressionSyntax
            or InvocationExpressionSyntax
            or ElementAccessExpressionSyntax:
                return LowerConditionalContinuation(receiver, receiverSyntax, whenNotNull);

            case ConditionalAccessExpressionSyntax nested:
                var head = LowerConditionalBinding(receiver, receiverSyntax, nested.Expression);

                return LowerConditionalBinding(head, nested.Expression, nested.WhenNotNull);

            case AssignmentExpressionSyntax assign
                when TryLowerNullConditionalAssignment(receiver, assign) is { } shortCircuit:
                return shortCircuit;

            default:
                return ReportUnsupported(whenNotNull, $"ConditionalAccess({whenNotNull.Kind()})");
        }
    }

    /// <summary>
    /// <c>handler?.Invoke(args)</c> lowers to a delegate optional call. The
    /// <c>.Invoke</c> member binding has no runtime counterpart in JS/TS —
    /// the delegate is the function — so the IR drops the binding name and
    /// marks the call as optional. Only an explicit <c>?.Invoke</c>
    /// qualifies: <c>holder?.Get()</c> on a delegate-typed member keeps
    /// the <c>.Get</c> binding (#337). The Dart bridge re-introduces the
    /// explicit <c>.call</c> segment because Dart's optional-call shape is
    /// <c>receiver?.call(...)</c>. <c>[This]</c>-bearing delegates fall
    /// through: the first parameter rebinds JS <c>this</c>, so the binding
    /// must remain visible to whatever lowering wires the receiver argument
    /// into the runtime trampoline.
    /// </summary>
    private IrCallExpression? TryLowerOptionalDelegateInvoke(
        IrExpression receiver,
        InvocationExpressionSyntax inv
    )
    {
        if (
            _semantic.GetSymbolInfo(inv).Symbol is not IMethodSymbol method
            || !Invocation.InvocationLoweringHelpers.IsDroppableDelegateInvoke(
                method,
                inv.Expression,
                _semantic
            )
        )
            return null;

        var args = inv.ArgumentList.Arguments.Select(ExtractArgument).ToList();
        ApplyParamsSpread(args, method, inv.ArgumentList.Arguments);

        // TODO(#611): named arguments out of parameter order bind their
        // parameters but are evaluated in parameter order: a null delegate
        // evaluates none of them, so they cannot be bound ahead of the call.
        var passed = WithOmittedParamsValue(
            inv,
            method,
            WithCallerArgumentExpressions(
                _semantic.GetOperation(inv),
                InParameterOrder(args, method),
                method
            )
        );

        return new IrCallExpression(receiver, passed, Origin: BuildOrigin(method), IsOptional: true)
        {
            InvokesDelegate = true,
        };
    }

    /// <summary>
    /// Lowers the steps after a <c>?.</c> (<c>a?.B</c>, <c>a?.B.C(x)</c>,
    /// <c>a?[0].B</c>) to an <see cref="IrNullConditionalAccess"/>. The
    /// steps go through the regular <see cref="Extract"/> pipeline with
    /// <paramref name="receiverSyntax"/> read as an
    /// <see cref="IrConditionalReceiver"/>, so every step — the leading one
    /// included — keeps its own lowering (extension rewrites, <c>[Emit]</c>,
    /// <c>[Inline]</c>, LINQ chains, type arguments, member origins).
    /// </summary>
    private IrExpression LowerConditionalContinuation(
        IrExpression receiver,
        ExpressionSyntax receiverSyntax,
        ExpressionSyntax whenNotNull
    )
    {
        var enclosingReceiverSyntax = _conditionalReceiverSyntax;
        _conditionalReceiverSyntax = receiverSyntax;

        try
        {
            return new IrNullConditionalAccess(receiver, Extract(whenNotNull));
        }
        finally
        {
            _conditionalReceiverSyntax = enclosingReceiverSyntax;
        }
    }

    /// <summary>
    /// Lowers <c>a?.b = c</c> (and nested forms like
    /// <c>a?.b.c = d</c> or <c>a?.items[0] = e</c>) into the
    /// short-circuit shape
    /// <c>a != null &amp;&amp; (a.b = c)</c> when the receiver shape
    /// supports duplicate evaluation. Returns <c>null</c> when the
    /// rewrite is unsafe — the caller falls through to
    /// <see cref="IrUnsupportedExpression"/> with the original
    /// diagnostic message so a future slice can broaden the
    /// supported surface without touching this path again.
    /// <para>
    /// Guards in place:
    /// </para>
    /// <list type="bullet">
    ///   <item>The lowering uses TypeScript's <c>&amp;&amp;</c> short-circuit
    ///   semantics (assignment expression evaluates to the value);
    ///   Dart requires a boolean RHS, so the rewrite only fires for
    ///   the TypeScript target (or when no target was specified —
    ///   matches the existing extractor convention).</item>
    ///   <item>The receiver is referenced twice in the emitted code
    ///   (null-check + member write). Side-effecting receivers
    ///   (method calls, property accesses with a getter, indexers)
    ///   would re-evaluate. Restrict the rewrite to receivers whose
    ///   IR shape is a chain of pure identifier / <c>this</c> /
    ///   member-access nodes; complex receivers fall through to
    ///   the unsupported path until the IR grows a let-binding
    ///   shape that can host the temp.</item>
    ///   <item>An event's <c>+=</c> / <c>-=</c> calls its accessor, as
    ///   <see cref="TryExtractEventSubscription"/> does.</item>
    /// </list>
    /// </summary>
    private IrExpression? TryLowerNullConditionalAssignment(
        IrExpression receiver,
        AssignmentExpressionSyntax assign
    )
    {
        if (TryReportUnloweredDelegateOperation(assign) is { } unlowered)
            return unlowered;

        if (_target is not null && _target != Metano.Annotations.TargetLanguage.TypeScript)
            return null;

        if (!IrEvaluationTraits.IsReusableReceiver(receiver))
            return null;

        var isValueUsed = !IsValueUnused(OutermostConditionalAccess(assign));

        if (
            TryBuildExtensionIndexerStoreForNullConditional(receiver, assign, isValueUsed) is
            { } indexerWrite
        )
            return GuardedExtensionStore(receiver, indexerWrite, isValueUsed);

        if (RebindAssignmentTarget(assign.Left, receiver) is not { } rebound)
            return null;

        if (_semantic.GetSymbolInfo(assign.Left).Symbol is IEventSymbol evt)
        {
            if (!IsAddOrSubtractAssignment(assign) || rebound is not IrMemberAccess subscribed)
                return null;

            return WhenNotNull(receiver, EventSubscriptionOf(subscribed.Target, evt, assign));
        }

        // Null-conditional extension property write — the rebound LHS is
        // a member access whose symbol resolves to an extension property
        // with a setter. Build the helper call directly so the inner
        // assignment also benefits from the `$set` lowering; the
        // surrounding null check stays exactly as the legacy form.
        if (
            TryBuildExtensionPropertyAssignmentForNullConditional(receiver, assign, isValueUsed) is
            { } propertyWrite
        )
            return GuardedExtensionStore(receiver, propertyWrite, isValueUsed);

        var memberWrite = (
            _context.KeepsNativeCollections
                ? null
                : TryExtractConditionalElementUpdate(rebound, assign, CompoundStoreOf(assign))
        ) ?? CompoundStoreOf(assign)(rebound);

        return WhenNotNull(receiver, memberWrite);
    }

    /// <summary>
    /// A null-conditional extension accessor store: <c>receiver != null &amp;&amp; store</c>
    /// when its value is discarded, else <c>receiver == null ? null : store</c>,
    /// whose store yields the stored value, as C#'s <c>r?[i] op= v</c> does.
    /// </summary>
    private static IrExpression GuardedExtensionStore(
        IrExpression receiver,
        IrExpression store,
        bool isValueUsed
    ) =>
        isValueUsed
            ? new IrConditionalExpression(IsNull(receiver), NullLiteral, store)
            : WhenNotNull(receiver, store);

    /// <summary>
    /// The outermost null-conditional access whose chain ends in
    /// <paramref name="assign"/>: the expression whose value C# yields.
    /// </summary>
    private static ExpressionSyntax OutermostConditionalAccess(AssignmentExpressionSyntax assign)
    {
        ExpressionSyntax node = assign;

        while (
            node.Parent is ConditionalAccessExpressionSyntax access && access.WhenNotNull == node
        )
            node = access;

        return node;
    }

    /// <summary><c>receiver != null &amp;&amp; write</c>, a null-conditional assignment's shape.</summary>
    private static IrBinaryExpression WhenNotNull(IrExpression receiver, IrExpression write) =>
        new(
            new IrBinaryExpression(
                receiver,
                IrBinaryOp.NotEqual,
                new IrLiteral(null, IrLiteralKind.Null)
            ),
            IrBinaryOp.LogicalAnd,
            write
        );

    /// <summary>
    /// The inner write of a null-conditional compound assignment over its
    /// rebound target.
    /// </summary>
    private Func<IrExpression, IrExpression> CompoundStoreOf(AssignmentExpressionSyntax assign) =>
        target =>
            TryExtractNullableBooleanCompoundAssignment(assign, target)
            ?? TryExtractLiftedCompoundAssignment(assign, target)
            ?? BuildCompoundAssignment(target, assign);

    /// <summary>
    /// Resolves the property-getter lowering metadata for a property
    /// symbol without a syntactic <see cref="MemberAccessExpressionSyntax"/>
    /// receiver — needed for null-conditional writes where the LHS is a
    /// <see cref="MemberBindingExpressionSyntax"/>. Replicates the type
    /// guards from <see cref="TryResolveExtensionPropertyLowering"/>.
    /// </summary>
    private ExtensionPropertyLowering? TryResolveExtensionPropertyLoweringForSymbol(
        IPropertySymbol prop
    )
    {
        if (prop.IsIndexer)
            return null;
        var containing = prop.ContainingType;
        if (containing is null)
            return null;

        if (
            string.IsNullOrEmpty(containing.Name)
            && containing.ContainingType is { IsStatic: true } parentStatic
            && IsTranspilableExtensionContainer(parentStatic)
        )
        {
            return new ExtensionPropertyLowering(
                IrExtensionConventions.GetterName(prop, _target),
                ResolvePropertyEmittedName(prop),
                parentStatic
            );
        }

        if (
            containing.IsStatic
            && prop.Parameters.Length > 0
            && IsTranspilableExtensionContainer(containing)
        )
        {
            return new ExtensionPropertyLowering(
                IrExtensionConventions.GetterName(prop, _target),
                ResolvePropertyEmittedName(prop),
                containing
            );
        }

        return null;
    }

    /// <summary>
    /// Recursively rewrites a null-conditional assignment's
    /// left-hand side (which carries an
    /// <see cref="MemberBindingExpressionSyntax"/> at its leaf) into
    /// an <see cref="IrMemberAccess"/> / <see cref="IrElementAccess"/>
    /// chain rooted on the supplied receiver. Returns <c>null</c>
    /// when the shape is outside the covered subset (e.g., a
    /// pointer-element-binding, a conditional access nested inside
    /// the assignment target).
    /// </summary>
    private IrExpression? RebindAssignmentTarget(ExpressionSyntax target, IrExpression receiver) =>
        target switch
        {
            MemberBindingExpressionSyntax mb => new IrMemberAccess(
                receiver,
                mb.Name.Identifier.ValueText,
                BuildOrigin(_semantic.GetSymbolInfo(mb).Symbol)
            ),
            MemberAccessExpressionSyntax ma
                when RebindAssignmentTarget(ma.Expression, receiver) is { } inner =>
                new IrMemberAccess(
                    inner,
                    ma.Name.Identifier.ValueText,
                    BuildOrigin(_semantic.GetSymbolInfo(ma).Symbol)
                ),
            ElementAccessExpressionSyntax ea
                when RebindAssignmentTarget(ea.Expression, receiver) is { } inner =>
                new IrElementAccess(
                    inner,
                    Extract(ea.ArgumentList.Arguments[0].Expression),
                    _context.KeepsNativeCollections
                        ? MapExpressionType(ea.Expression)
                        : ElementReceiverTypeOf(ea.Expression),
                    ArrayIndexKind(ea.Expression, ea.ArgumentList)
                ),
            _ => null,
        };

    /// <summary>
    /// Evaluates <paramref name="receiver"/> once when <paramref name="build"/>
    /// needs to reference it more than once: a simple receiver is reused
    /// as-is, anything else is let-bound to a fresh temporary.
    /// </summary>
    private IrExpression BindReceiverOnce(
        IrExpression receiver,
        Func<IrExpression, IrExpression> build
    ) => BindOnce(receiver, IrEvaluationTraits.IsReusableReceiver(receiver), build);

    /// <summary>
    /// Like <see cref="BindReceiverOnce"/> for a value that is not a receiver
    /// (an index offset): reused as-is when it has no side effects, so the
    /// common <c>x[^1]</c> stays flat, and let-bound otherwise.
    /// </summary>
    private IrExpression BindValueOnce(
        IrExpression value,
        Func<IrExpression, IrExpression> build
    ) => BindOnce(value, IrEvaluationTraits.IsSideEffectFree(value), build);

    /// <summary>
    /// The single "evaluate once" lowering: a reusable value is passed to
    /// <paramref name="build"/> as-is, anything else is bound once by an
    /// <see cref="IrLetExpression"/>. Every binding gets a fresh name, so a
    /// nested rewrite (a setter whose new value triggers another setter)
    /// never shadows an enclosing one.
    /// </summary>
    private IrExpression BindOnce(
        IrExpression value,
        bool isReusable,
        Func<IrExpression, IrExpression> build
    )
    {
        if (isReusable)
            return build(value);

        var tempName = NextReceiverTempName();

        return new IrLetExpression(tempName, value, build(new IrIdentifier(tempName)));
    }

    /// <summary>
    /// An unsupported (already reported) placeholder is not an assignable
    /// location, so when it is the target of an assignment or an increment it
    /// stands in for the whole write — <c>(...)() = v</c> would not parse.
    /// </summary>
    private static bool IsUnsupportedPlaceholder(IrExpression expression) =>
        expression is IrUnsupportedExpression;

    /// <summary>
    /// Lowers a C# <c>with</c> expression (<c>source with { X = expr }</c>)
    /// into an <see cref="IrWithExpression"/>. Each
    /// <see cref="AssignmentExpressionSyntax"/> inside the initializer becomes
    /// an <see cref="IrWithAssignment"/> with the left-hand identifier as the
    /// member name and the right-hand expression as the new value.
    /// </summary>
    private IrWithExpression ExtractWithExpression(WithExpressionSyntax withExpr)
    {
        var assignments = new List<IrWithAssignment>();
        foreach (var expr in withExpr.Initializer.Expressions)
        {
            if (expr is not AssignmentExpressionSyntax assign)
                continue;
            var memberName = assign.Left switch
            {
                IdentifierNameSyntax id => id.Identifier.ValueText,
                _ => assign.Left.ToString(),
            };

            assignments.Add(
                new IrWithAssignment(
                    memberName,
                    Extract(assign.Right),
                    ResolveMemberNameOverride(assign.Left)
                )
            );
        }
        // Mark [PlainObject] sources so backends that emit object literals
        // (TypeScript's `{ ...source, k: v }` form) can pick the right shape.
        // For non-plain sources, the with method on the class prototype is
        // used instead.
        var sourceType = _semantic.GetTypeInfo(withExpr.Expression).Type;
        var isPlainObject =
            sourceType is INamedTypeSymbol named && SymbolHelper.HasPlainObject(named);

        // A record whose copy joined a group calls its fast path (spec 013
        // FR-043): the dispatcher's `with` also serves a user `With(...)`.
        var copy =
            sourceType is INamedTypeSymbol record && !isPlainObject
                ? SynthesizedRefOf(record, IrSynthesizedValueMember.Copy)
                : null;

        return new IrWithExpression(Extract(withExpr.Expression), assignments, isPlainObject)
        {
            Overload = copy is null
                ? null
                : new IrSelectedOverload(copy) { Synthesized = IrSynthesizedValueMember.Copy },
        };
    }

    /// <summary>
    /// Folds an invocation the compiler evaluates at compile time — in C#
    /// that is <c>nameof(x)</c>, whose value is the string <c>"x"</c> — into
    /// a string literal, so no target ever emits a call to a function that
    /// does not exist at runtime.
    /// </summary>
    private IrLiteral? TryExtractConstantInvocation(InvocationExpressionSyntax inv) =>
        _semantic.GetConstantValue(inv) is { HasValue: true, Value: string value }
            ? new IrLiteral(value, IrLiteralKind.String)
            : null;

    /// <summary>
    /// Lowers a C# <c>switch</c> expression into <see cref="IrSwitchExpression"/>.
    /// Each <see cref="SwitchExpressionArmSyntax"/> becomes an <see cref="IrSwitchArm"/>
    /// carrying the pattern, an optional <c>when</c> guard, and the arm's result
    /// expression.
    /// </summary>
    private IrSwitchExpression ExtractSwitchExpression(SwitchExpressionSyntax switchExpr)
    {
        var arms = switchExpr
            .Arms.Select(a => new IrSwitchArm(
                ExtractPattern(a.Pattern),
                a.WhenClause is not null ? Extract(a.WhenClause.Condition) : null,
                Extract(a.Expression)
            ))
            .ToList();

        var scrutineeType = _semantic.GetTypeInfo(switchExpr.GoverningExpression).Type;

        return new IrSwitchExpression(Extract(switchExpr.GoverningExpression), arms)
        {
            ScrutineeIsClosed = RoslynTypeQueries.IsClosedHierarchy(scrutineeType),
        };
    }

    /// <summary>
    /// Converts a C# pattern syntax into the IR hierarchy. Covers the foundational
    /// subset (constant, type with optional designator, var, discard); anything
    /// else surfaces as <see cref="IrUnsupportedPattern"/> so backends can emit a
    /// visible TODO without silently producing wrong code.
    /// </summary>
    private IrPattern ExtractPattern(PatternSyntax pattern)
    {
        ReportNativeDictionaryPattern(pattern);

        return ExtractPatternByKind(pattern);
    }

    private IrPattern ExtractPatternByKind(PatternSyntax pattern) =>
        pattern switch
        {
            ConstantPatternSyntax constant when NamedPatternType(constant.Expression) is { } type =>
                ExtractTypePattern(constant, type),
            ConstantPatternSyntax constant => ExtractConstantPattern(constant),
            DeclarationPatternSyntax decl => ExtractTypePattern(
                decl,
                ResolvePatternType(decl.Type),
                ResolveOptionalDesignator(decl.Designation)
            ),
            TypePatternSyntax typeOnly => ExtractTypePattern(
                typeOnly,
                ResolvePatternType(typeOnly.Type)
            ),
            VarPatternSyntax { Designation: SingleVariableDesignationSyntax single } =>
                new IrVarPattern(ResolveDesignator(single)),
            DiscardPatternSyntax => new IrDiscardPattern(),
            RecursivePatternSyntax recursive => ExtractRecursivePattern(recursive),
            RelationalPatternSyntax rel => ExtractRelationalPattern(rel),
            BinaryPatternSyntax bin => ExtractBinaryLogicalPattern(bin),
            UnaryPatternSyntax un when un.OperatorToken.Text == "not" => new IrLogicalPattern(
                IrLogicalOp.Not,
                ExtractPattern(un.Pattern),
                null
            ),
            ParenthesizedPatternSyntax paren => ExtractPattern(paren.Pattern),
            ListPatternSyntax list => ExtractListPattern(list),
            _ => new IrUnsupportedPattern(pattern.Kind().ToString()),
        };

    /// <summary>
    /// A type test, or — when the target has no runtime test for
    /// <paramref name="type"/> — a report and an
    /// <see cref="IrUnsupportedPattern"/>, so no backend lowers a test against
    /// a type that does not exist at runtime (see <see cref="UntestablePattern"/>).
    /// </summary>
    private IrPattern ExtractTypePattern(
        SyntaxNode pattern,
        IrTypeRef type,
        IrPatternDesignator? designator = null
    ) =>
        UntestablePattern(pattern, type, binds: designator is not null)
            is IrUnsupportedPattern unsupported
            ? unsupported with
            {
                TypePattern = new IrTypePattern(type, designator)
                {
                    InputType = PatternInputType(pattern),
                },
            }
            : new IrTypePattern(type, designator)
            {
                InputType = PatternInputType(pattern),
                IsStaticallySatisfied = PatternTypeSatisfaction.IsSatisfied(_semantic, pattern),
            };

    /// <summary>
    /// The placeholder a type test in <paramref name="pattern"/> lowers to when
    /// the target cannot answer it — <c>MS0045</c> for an exception without a
    /// runtime class (<see cref="ExceptionRuntimeClassReporter"/>), <c>MS0001</c>
    /// for any other type without a runtime test — or <c>null</c> when it can.
    /// </summary>
    private IrPattern? UntestablePattern(SyntaxNode pattern, IrTypeRef type, bool binds)
    {
        if (
            _context.LowersStaticallySatisfiedPatterns
            && PatternTypeSatisfaction.IsSatisfied(_semantic, pattern)
        )
            return null;

        if (
            MatchedType(pattern) is { } matched
            && _exceptionClassReporter.LacksRuntimeClass(matched)
        )
            return ReportUnanswerableExceptionPattern(matched, pattern);

        if (!HasRuntimeTypeTest(type))
            return ReportUnsupportedPattern(pattern);

        return
            binds
            && ReportsImmutableTestedAsMutableInterface(
                pattern,
                MatchedType(pattern),
                (_semantic.GetOperation(pattern) as IPatternOperation)?.InputType
            )
            ? new IrUnsupportedPattern(pattern.Kind().ToString())
            : null;
    }

    /// <summary>
    /// Reports <c>MS0045</c> for a pattern testing an exception without a
    /// runtime class and returns the placeholder it lowers to.
    /// </summary>
    private IrUnsupportedPattern ReportUnanswerableExceptionPattern(
        ITypeSymbol exceptionType,
        SyntaxNode pattern
    )
    {
        _exceptionClassReporter.ReportUnanswerableTest(exceptionType, pattern);

        return new IrUnsupportedPattern(pattern.Kind().ToString());
    }

    /// <summary>The type a type, declaration or recursive pattern tests for.</summary>
    private ITypeSymbol? MatchedType(SyntaxNode pattern) =>
        _semantic.GetOperation(pattern) switch
        {
            ITypePatternOperation typePattern => typePattern.MatchedType,
            IDeclarationPatternOperation declaration => declaration.MatchedType,
            IRecursivePatternOperation recursive => recursive.MatchedType,
            _ => null,
        };

    private static IrUnsupportedPattern ReportUnsupportedPattern(SyntaxNode pattern)
    {
        ReportUnsupportedFeature(pattern, NoRuntimeTypeTestMessage("Pattern", pattern));

        return new IrUnsupportedPattern(pattern.Kind().ToString());
    }

    /// <summary>
    /// Lowers <c>[p1, p2, .., pN]</c>. Roslyn represents the slice (<c>..</c>)
    /// as a <see cref="SlicePatternSyntax"/> entry in the list; at the IR
    /// level we strip it out and record its position in
    /// <see cref="IrListPattern.SliceIndex"/>. Inner slice sub-patterns
    /// (<c>.. var tail</c>) are not captured yet — callers that need them
    /// fall through to <see cref="IrUnsupportedPattern"/>.
    /// </summary>
    private IrListPattern ExtractListPattern(ListPatternSyntax list)
    {
        var elements = new List<IrPattern>();
        int? sliceIndex = null;
        IrPattern? slicePattern = null;
        for (var i = 0; i < list.Patterns.Count; i++)
        {
            var p = list.Patterns[i];
            if (p is SlicePatternSyntax slice)
            {
                sliceIndex = elements.Count;
                if (slice.Pattern is not null)
                    slicePattern = ExtractPattern(slice.Pattern);
                continue;
            }
            elements.Add(ExtractPattern(p));
        }

        var operation = _semantic.GetOperation(list) as IListPatternOperation;

        return new IrListPattern(
            elements,
            sliceIndex,
            slicePattern,
            ListSubjectMayBeNull(list, operation?.InputType),
            _context.KeepsNativeCollections ? null : ListPatternCollectionOf(operation?.InputType)
        );
    }

    /// <summary>
    /// The stage 011c collection a list pattern matches; <c>null</c> for any
    /// other input.
    /// </summary>
    private IrCollectionTypeRef? ListPatternCollectionOf(ITypeSymbol? inputType) =>
        inputType is null ? null : MapNonNullType(inputType) as IrCollectionTypeRef;

    /// <summary>
    /// <c>&lt;</c> / <c>&lt;=</c> / <c>&gt;</c> / <c>&gt;=</c> against a
    /// constant. A relational pattern never matches <c>null</c>, so a pattern
    /// whose input is a nullable value (<c>int? x; x is &lt;= 0</c>) carries
    /// that implicit non-null test explicitly: <c>not null and &lt;= 0</c>. An
    /// input already narrowed (the right side of <c>&gt; 0 and &lt; 10</c>)
    /// needs none.
    /// </summary>
    private IrPattern ExtractRelationalPattern(RelationalPatternSyntax rel)
    {
        if (StringEnumRelationalPattern(rel) is { } membership)
            return membership;

        var relational = new IrRelationalPattern(RelationalOpOf(rel), Extract(rel.Expression))
        {
            ComparesDecimal = IsDecimalComparand(rel.Expression),
        };

        if (relational.ComparesDecimal)
            return GuardDecimalComparison(relational, rel, PatternInputSymbol(rel));

        if (RelationalTypeTest(rel) is { } typeTest)
            return new IrLogicalPattern(IrLogicalOp.And, typeTest, relational);

        return MatchesNullableValue(rel)
            ? new IrLogicalPattern(IrLogicalOp.And, NotNullPattern, relational)
            : relational;
    }

    /// <summary>
    /// The type test a relational pattern over a reference input implies:
    /// <c>object? o; o is &lt; 3</c> matches only an <c>int</c> below 3, so a
    /// backend must not compare the raw value (<c>null &lt; 3</c> is true in
    /// JS). The test of the constant's type also rejects <c>null</c>. Null
    /// when the input is a value type, handled by the nullable test.
    /// </summary>
    private IrPattern? RelationalTypeTest(RelationalPatternSyntax rel) =>
        _semantic.GetOperation(rel)
            is IRelationalPatternOperation
            {
                InputType.IsValueType: false,
                NarrowedType: var narrowed
            }
            ? ExtractTypePattern(rel, IrTypeRefMapper.Map(narrowed, _originResolver, _target))
            : null;

    private static IrRelationalOp RelationalOpOf(RelationalPatternSyntax rel) =>
        rel.OperatorToken.Kind() switch
        {
            SyntaxKind.LessThanToken => IrRelationalOp.LessThan,
            SyntaxKind.LessThanEqualsToken => IrRelationalOp.LessThanOrEqual,
            SyntaxKind.GreaterThanToken => IrRelationalOp.GreaterThan,
            SyntaxKind.GreaterThanEqualsToken => IrRelationalOp.GreaterThanOrEqual,
            _ => throw new InvalidOperationException(
                $"Unexpected relational pattern operator '{rel.OperatorToken.Text}'."
            ),
        };

    private ITypeSymbol? PatternInputSymbol(PatternSyntax pattern) =>
        _semantic.GetOperation(pattern) is IPatternOperation { InputType: var input }
            ? input
            : null;

    private bool MatchesNullableValue(PatternSyntax pattern) =>
        _semantic.GetOperation(pattern) is IPatternOperation { InputType: var input }
        && input.IsNullableValueType();

    private IrPattern ExtractBinaryLogicalPattern(BinaryPatternSyntax bin)
    {
        if (StringEnumCombinedPattern(bin) is { } membership)
            return membership;

        var op = bin.OperatorToken.Text switch
        {
            "and" => IrLogicalOp.And,
            "or" => IrLogicalOp.Or,
            _ => IrLogicalOp.And,
        };

        return new IrLogicalPattern(op, ExtractPattern(bin.Left), ExtractPattern(bin.Right));
    }

    /// <summary>
    /// Roslyn uses <see cref="RecursivePatternSyntax"/> for both property
    /// patterns (<c>{ X: 0 }</c>, <c>Point { X: 0 }</c>) and positional
    /// patterns (<c>(0, var y)</c>). Only the property-pattern form is
    /// modeled today; a positional-only shape or a positional + property
    /// mix falls back to <see cref="IrUnsupportedPattern"/> so we don't
    /// silently drop positional elements.
    /// </summary>
    private IrPattern ExtractRecursivePattern(RecursivePatternSyntax recursive)
    {
        var type = recursive.Type is not null
            ? ResolvePatternType(recursive.Type)
            : (IrTypeRef?)null;
        var designator = ResolveOptionalDesignator(recursive.Designation);

        if (
            type is not null
            && UntestablePattern(recursive, type, binds: designator is not null) is { } untestable
        )
            return untestable;

        // Positional pattern — `(x, y)` or `Point(x, y)` — decomposes a
        // tuple or calls Deconstruct on a record. Property patterns land on
        // the same syntax node but use PropertyPatternClause instead.
        if (recursive.PositionalPatternClause is not null)
        {
            var elements = recursive
                .PositionalPatternClause.Subpatterns.Select(s => ExtractPattern(s.Pattern))
                .ToList();

            var operation = _semantic.GetOperation(recursive) as IRecursivePatternOperation;

            return new IrPositionalPattern(
                type,
                elements,
                designator,
                ResolvePositionalElementMembers(recursive, operation),
                InputMayBeNull(operation?.InputType)
            )
            {
                IsStaticallySatisfied =
                    type is not null && PatternTypeSatisfaction.IsSatisfied(_semantic, recursive),
            };
        }

        var subpatterns = recursive.PropertyPatternClause?.Subpatterns ?? [];
        var extractedSubpatterns = subpatterns.Select(ExtractPropertySubpattern).ToList();

        // A null entry is a member path that is not a chain of simple names.
        if (extractedSubpatterns.Any(sub => sub is null))
            return ReportUnsupportedPattern(recursive);

        return new IrPropertyPattern(
            type,
            extractedSubpatterns.OfType<IrPropertySubpattern>().ToList(),
            designator
        )
        {
            InputType = PatternInputType(recursive),
            IsStaticallySatisfied = PatternTypeSatisfaction.IsSatisfied(_semantic, recursive),
        };
    }

    /// <summary>
    /// Extracts one <c>Name: pattern</c> entry of a property pattern. The
    /// C# 10 extended form <c>A.B.C: pattern</c> is defined by the language
    /// as <c>A: { B: { C: pattern } }</c>, so it is desugared into nested
    /// type-less property patterns; each intermediate level keeps the
    /// non-null test a <c>{ … }</c> pattern implies. Returns <c>null</c> when
    /// the member path is not a chain of simple names (only reachable on
    /// code with compile errors).
    /// </summary>
    private IrPropertySubpattern? ExtractPropertySubpattern(SubpatternSyntax subpattern)
    {
        var memberPath = subpattern.NameColon?.Name ?? subpattern.ExpressionColon?.Expression;

        var segments = memberPath is null ? null : MemberPathSegments(memberPath);

        if (segments is null)
            return null;

        ReportNativeDictionaryPropertySubpattern(segments);

        var current = PropertySubpattern(segments[^1], ExtractPattern(subpattern.Pattern));

        // Wrap from the innermost member outward: `A.B.C: p` → `A: { B: { C: p } }`.
        for (var index = segments.Count - 2; index >= 0; index--)
        {
            current = PropertySubpattern(
                segments[index],
                new IrPropertyPattern(Type: null, [current])
                {
                    InputType = MemberTypeOf(segments[index]),
                }
            );
        }

        return current;
    }

    private IrTypeRef? MemberTypeOf(SimpleNameSyntax member) =>
        _semantic.GetSymbolInfo(member).Symbol switch
        {
            IPropertySymbol prop => IrTypeRefMapper.Map(prop.Type, _originResolver, _target),
            IFieldSymbol field => IrTypeRefMapper.Map(field.Type, _originResolver, _target),
            _ => null,
        };

    private IrPropertySubpattern PropertySubpattern(SimpleNameSyntax member, IrPattern pattern)
    {
        var symbol = _semantic.GetSymbolInfo(member).Symbol;

        return new IrPropertySubpattern(
            member.Identifier.ValueText,
            CaptureComputedRead(member, symbol, pattern),
            ResolveMemberNameOverride(member),
            IsTranspiledDataMember(symbol)
        )
        {
            Origin = BuildOrigin(symbol),
        };
    }

    /// <summary>
    /// A property pattern reads the member's value once in C#, but a backend
    /// reads it once per test and designator. When the member may compute its
    /// value (see <see cref="IsStableSymbol"/>) and the pattern reads the value
    /// more than once, the value is captured first by a synthesized
    /// <c>var</c> designator, as for an unstable <c>is</c> subject:
    /// <c>Inner: Circle { R: &gt; 0 }</c> becomes
    /// <c>Inner: var $subject0 and Circle { R: &gt; 0 }</c>.
    /// </summary>
    private IrPattern CaptureComputedRead(
        SyntaxNode memberSyntax,
        ISymbol? member,
        IrPattern pattern
    )
    {
        if (
            !NeedsCapturedRead(member, pattern, out var property) || !IsInIsExpression(memberSyntax)
        )
            return pattern;

        var capture = new IrVarPattern(
            new IrPatternDesignator(
                $"$subject{_patternSubjectCounter++}",
                IrTypeRefMapper.Map(property.Type, _originResolver, _target)
            )
        );

        return new IrLogicalPattern(IrLogicalOp.And, capture, pattern);
    }

    /// <summary>
    /// Whether the pattern belongs to an <c>is</c> expression. Only there does
    /// the lowering assign a captured designator as the test runs; the labels
    /// and arms of a <c>switch</c> rebind designators from the subject path,
    /// so a capture would be one more read.
    /// </summary>
    private static bool IsInIsExpression(SyntaxNode node) =>
        node.FirstAncestorOrSelf<SyntaxNode>(node =>
            node
                is IsPatternExpressionSyntax
                    or CasePatternSwitchLabelSyntax
                    or SwitchExpressionArmSyntax
        ) is IsPatternExpressionSyntax;

    private static bool NeedsCapturedRead(
        ISymbol? member,
        IrPattern pattern,
        [NotNullWhen(true)] out IPropertySymbol? property
    )
    {
        property = member as IPropertySymbol;

        return property is not null && !IsStableSymbol(property) && !ReadsValueOnce(pattern);
    }

    /// <summary>
    /// Whether testing <paramref name="pattern"/> reads the matched value a
    /// single time: a constant, relational, <c>var</c> or discard pattern, or
    /// a type test that binds nothing.
    /// </summary>
    private static bool ReadsValueOnce(IrPattern pattern) =>
        pattern
            is IrConstantPattern
                or IrRelationalPattern
                or IrVarPattern
                or IrDiscardPattern
                or IrTypePattern { Designator: null };

    /// <summary>
    /// The simple names of a member path, outermost first:
    /// <c>Text.Length</c> → <c>[Text, Length]</c>. Returns <c>null</c> for
    /// any other expression shape.
    /// </summary>
    private static IReadOnlyList<SimpleNameSyntax>? MemberPathSegments(ExpressionSyntax path) =>
        path switch
        {
            IdentifierNameSyntax name => [name],
            MemberAccessExpressionSyntax
            {
                RawKind: (int)SyntaxKind.SimpleMemberAccessExpression,
                Name: IdentifierNameSyntax name,
            } access => MemberPathSegments(access.Expression) is { } receiver
                ? [.. receiver, name]
                : null,
            _ => null,
        };

    /// <summary>
    /// The member each positional element reads, or <c>null</c> to read the
    /// elements by position:
    /// <list type="bullet">
    ///   <item>A matched value that lowers to an array tuple — <c>ValueTuple</c>,
    ///   <c>Tuple</c> (deconstructed by the <c>TupleExtensions</c> extension),
    ///   <c>KeyValuePair</c>, a <c>[JsTuple]</c> record — is read by
    ///   position.</item>
    ///   <item>A record's compiler-synthesized <c>Deconstruct</c> returns its
    ///   positional members, so each out parameter resolves to the property
    ///   or field of the same name.</item>
    ///   <item>A user-written <c>Deconstruct</c> may compute its outputs.</item>
    /// </list>
    /// Every element left unresolved (<c>null</c> entry) is reported as an
    /// MS0001 error (the element would read nothing), never dropped silently.
    /// </summary>
    private IReadOnlyList<IrPositionalElementMember?>? ResolvePositionalElementMembers(
        RecursivePatternSyntax recursive,
        IRecursivePatternOperation? operation
    )
    {
        if (operation?.DeconstructSymbol is not IMethodSymbol deconstruct)
            return null;

        if (LowersToArrayTuple(operation.MatchedType ?? operation.InputType))
            return null;

        var outParameters = deconstruct.Parameters.Where(p => p.RefKind == RefKind.Out);

        var members = outParameters
            .Select(p =>
                deconstruct.IsImplicitlyDeclared
                    ? ToPositionalElementMember(deconstruct.ContainingType, p.Name)
                    : null
            )
            .ToList();

        if (members.Any(m => m is null))
            ReportUnresolvedPositionalElements(recursive, deconstruct);

        return members;
    }

    private bool LowersToArrayTuple(ITypeSymbol type) =>
        SymbolHelper.HasJsTuple(type)
        || IrTypeRefMapper.Map(type, _originResolver, _target)
            is IrTupleTypeRef
                or IrKeyValuePairTypeRef;

    /// <summary>
    /// Whether a list pattern's subject may be <c>null</c>. Where the subject
    /// is an expression of the statement (<c>x is [..]</c>, a <c>switch</c>
    /// governing expression), the declared type of the subject decides (null-state
    /// analysis is optimistic, see <see cref="ReferenceNullability"/>), so an
    /// array declared non-nullable needs no test. A list pattern nested in another
    /// pattern falls back to its input type, which admits <c>null</c> for any
    /// reference type.
    /// </summary>
    private bool ListSubjectMayBeNull(ListPatternSyntax list, ITypeSymbol? inputType)
    {
        if (PatternSubject(list) is not { } subject)
            return InputMayBeNull(inputType);

        return ReferenceNullability.MayBeNull(_semantic, subject) && InputMayBeNull(inputType);
    }

    /// <summary>
    /// The expression a top-level pattern is matched against, or <c>null</c>
    /// when <paramref name="pattern"/> is nested in a recursive or list
    /// pattern.
    /// </summary>
    private static ExpressionSyntax? PatternSubject(PatternSyntax pattern)
    {
        var parent = pattern.Parent;

        while (parent is BinaryPatternSyntax or ParenthesizedPatternSyntax or UnaryPatternSyntax)
            parent = parent.Parent;

        return parent switch
        {
            IsPatternExpressionSyntax isPattern => isPattern.Expression,
            CasePatternSwitchLabelSyntax { Parent.Parent: SwitchStatementSyntax sw } =>
                sw.Expression,
            SwitchExpressionArmSyntax { Parent: SwitchExpressionSyntax sw } =>
                sw.GoverningExpression,
            _ => null,
        };
    }

    private static bool InputMayBeNull(ITypeSymbol? type) =>
        type switch
        {
            null => false,
            { IsReferenceType: true } => true,
            { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } => true,
            ITypeParameterSymbol parameter => !parameter.HasValueTypeConstraint,
            _ => false,
        };

    private static void ReportUnresolvedPositionalElements(
        RecursivePatternSyntax recursive,
        IMethodSymbol deconstruct
    ) =>
        DroppedCodeDiagnostics.Report(
            $"Positional pattern over '{deconstruct.ContainingType.Name}.Deconstruct' is not "
                + "supported: some of its outputs cannot be mapped to members.",
            recursive.GetLocation()
        );

    private IrPositionalElementMember? ToPositionalElementMember(ITypeSymbol record, string name) =>
        SymbolHelper.FindInstanceDataMemberInHierarchy(record, name) is { } member
            ? new IrPositionalElementMember(
                member.Name,
                member.GetNameOverride(_target),
                IsTranspiledDataMember(member)
            )
            : null;

    /// <summary>
    /// The target's <c>[Name]</c> override of the member a property pattern
    /// entry or a <c>with</c> assignment names, when the semantic model
    /// resolves one.
    /// </summary>
    private string? ResolveMemberNameOverride(ExpressionSyntax memberReference) =>
        _semantic.GetSymbolInfo(memberReference).Symbol?.GetNameOverride(_target);

    /// <summary>
    /// A bare type in pattern position without a designator (<c>ImageClip =&gt; …</c>,
    /// <c>{ Head: ImageClip }</c>, <c>ImageClip or SilenceClip</c>) parses as a
    /// constant pattern whose expression names a type; semantically it is a
    /// type pattern.
    /// </summary>
    private IrTypeRef? NamedPatternType(ExpressionSyntax expression) =>
        _semantic.GetSymbolInfo(expression).Symbol is ITypeSymbol type
            ? IrTypeRefMapper.Map(type, _originResolver, _target)
            : null;

    private IrTypeRef ResolvePatternType(TypeSyntax typeSyntax)
    {
        var resolved = _semantic.GetTypeInfo(typeSyntax).Type;
        return resolved is not null
            ? MapTypeWithReifiedScope(resolved, typeSyntax)
            : new IrUnknownTypeRef();
    }

    private IrTypeParameterRef MapTypeParameterWithScope(ITypeParameterSymbol tp, SyntaxNode site)
    {
        if (!_context.ReifiedTypeAnalysis.IsEnabled)
            return new IrTypeParameterRef(tp.Name) { IsValueType = tp.IsValueType };

        var enclosing = _semantic.GetEnclosingSymbol(site.SpanStart);
        var (scope, cause) = _context.ReifiedTypeAnalysis.ResolveScope(tp, enclosing);

        if (cause is not null && IsUncheckedStaticRead(enclosing!, site))
            cause = null;

        return new IrTypeParameterRef(tp.Name)
        {
            IsValueType = tp.IsValueType,
            Scope = scope,
            Unheld = cause is { } why ? UnheldTypeParameterOf(tp, why, enclosing!, site) : null,
        };
    }

    /// <summary>
    /// Whether <paramref name="site"/> is a cast, or a test of a generic type, in a static
    /// member: both already run without the descriptor, unchecked (MS0055) or erased
    /// (MS0046), so a static member of a nested type keeps them.
    /// </summary>
    private bool IsUncheckedStaticRead(ISymbol enclosing, SyntaxNode site)
    {
        if (!Analysis.ReifiedTypeAnalysisResult.IsReadByStaticMember(enclosing))
            return false;

        var type = site;

        while (type.Parent is TypeSyntax or TypeArgumentListSyntax)
            type = type.Parent;

        return type.Parent switch
        {
            CastExpressionSyntax cast => cast.Type == type,
            BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.AsExpression) =>
                binary.Right == type,
            BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.IsExpression) =>
                binary.Right == type && IsGenericallyTyped(type),
            PatternSyntax => IsGenericallyTyped(type),
            _ => false,
        };
    }

    private bool IsGenericallyTyped(SyntaxNode type) =>
        _semantic.GetTypeInfo(type).Type is not (null or ITypeParameterSymbol);

    private static IrUnheldTypeParameter UnheldTypeParameterOf(
        ITypeParameterSymbol tp,
        IrUnheldTypeParameterCause cause,
        ISymbol reader,
        SyntaxNode site
    ) =>
        new(
            DescriptionOfReader(ReifiedSymbols.MemberOf(reader)),
            cause,
            tp.DeclaringType!.Name,
            IrSourceSpanLocations.From(site.GetLocation())
        );

    /// <summary>
    /// How a message names <paramref name="member"/>: the constructor of its type, or
    /// <c>'Type.Member'</c>, under the property or event an accessor or backing field serves.
    /// </summary>
    private static string DescriptionOfReader(ISymbol member)
    {
        var type = member.ContainingType;
        var owner = type is { IsExtension: true } ? type.ContainingType : type;

        var served = member switch
        {
            IMethodSymbol { AssociatedSymbol: { } associated } => associated,
            IFieldSymbol { AssociatedSymbol: { } associated } => associated,
            _ => member,
        };

        return member switch
        {
            IMethodSymbol { MethodKind: MethodKind.Constructor } =>
                $"The constructor of '{owner?.Name}'",
            IMethodSymbol { MethodKind: MethodKind.StaticConstructor } =>
                $"The static constructor of '{owner?.Name}'",
            IMethodSymbol { MethodKind: MethodKind.UserDefinedOperator or MethodKind.Conversion } =>
                $"An operator of '{owner?.Name}'",
            _ when owner is null => $"'{served.Name}'",
            _ => $"'{owner.Name}.{served.Name}'",
        };
    }

    private IrTypeRef MapTypeWithReifiedScope(ITypeSymbol type, SyntaxNode site)
    {
        var mapped = IrTypeRefMapper.Map(type, _originResolver, _target);

        if (!_context.ReifiedTypeAnalysis.IsEnabled)
            return mapped;

        return StampTypeParameterScopes(mapped, type, site);
    }

    private IrTypeRef StampTypeParameterScopes(
        IrTypeRef mapped,
        ITypeSymbol symbol,
        SyntaxNode site
    )
    {
        switch (mapped)
        {
            case IrTypeParameterRef when symbol is ITypeParameterSymbol tp:
                return MapTypeParameterWithScope(tp, site);
            case IrNullableTypeRef nullable
                when symbol is INamedTypeSymbol { TypeArguments: [var innerSym] }:
                return nullable with
                {
                    Inner = StampTypeParameterScopes(nullable.Inner, innerSym, site),
                };
            case IrArrayTypeRef arr when symbol is IArrayTypeSymbol arrSym:
                return arr with
                {
                    ElementType = StampTypeParameterScopes(
                        arr.ElementType,
                        arrSym.ElementType,
                        site
                    ),
                };
            case IrCollectionTypeRef col
                when symbol is INamedTypeSymbol colSym
                    && col.TypeArguments.Count == colSym.TypeArguments.Length:
                return col with
                {
                    TypeArguments = col
                        .TypeArguments.Select(
                            (a, i) => StampTypeParameterScopes(a, colSym.TypeArguments[i], site)
                        )
                        .ToList(),
                };
            case IrNamedTypeRef named when symbol is INamedTypeSymbol namedSym:
                return named with
                {
                    TypeArguments = StampTypeArgumentScopes(
                        named.TypeArguments,
                        namedSym.TypeArguments,
                        site
                    ),
                    ContainerTypeArguments = StampTypeArgumentScopes(
                        named.ContainerTypeArguments,
                        GenericContainers.TypeArgumentsOf(namedSym),
                        site
                    ),
                };
            default:
                return mapped;
        }
    }

    /// <summary>
    /// <paramref name="mapped"/> with each type argument's reified scopes stamped, or
    /// unchanged when it does not line up with <paramref name="argumentSymbols"/>: the
    /// arguments of a named type, or those of its generic containers (#915), which a
    /// runtime descriptor of the type reads too.
    /// </summary>
    private IReadOnlyList<IrTypeRef>? StampTypeArgumentScopes(
        IReadOnlyList<IrTypeRef>? mapped,
        IReadOnlyList<ITypeSymbol> argumentSymbols,
        SyntaxNode site
    ) =>
        mapped is { Count: > 0 } && mapped.Count == argumentSymbols.Count
            ?
            [
                .. mapped.Select(
                    (argument, position) =>
                        StampTypeParameterScopes(argument, argumentSymbols[position], site)
                ),
            ]
            : mapped;

    /// <summary>
    /// The local a pattern designation declares, typed as C# declared it, or
    /// <c>null</c> for no designation or a discard (<c>Foo _</c>).
    /// </summary>
    private IrPatternDesignator? ResolveOptionalDesignator(
        VariableDesignationSyntax? designation
    ) => designation is SingleVariableDesignationSyntax single ? ResolveDesignator(single) : null;

    private IrPatternDesignator ResolveDesignator(SingleVariableDesignationSyntax designation)
    {
        var symbol = _semantic.GetDeclaredSymbol(designation);

        IrTypeRef type = symbol is ILocalSymbol local
            ? IrTypeRefMapper.Map(local.Type, _originResolver, _target)
            : new IrUnknownTypeRef();

        return new IrPatternDesignator(
            LocalIrNameOf(symbol, designation.Identifier.ValueText),
            type
        );
    }

    /// <summary>
    /// <c>OperationResult&lt;Issue&gt;</c> used as an expression (e.g., the
    /// receiver of <c>OperationResult&lt;Issue&gt;.Ok(…)</c>). Roslyn surfaces
    /// this as <see cref="GenericNameSyntax"/>; the semantic model still
    /// resolves it to a type or method symbol, so we reuse the identifier
    /// path to apply the same type-reference / implicit-this / static-
    /// qualifier rewrites.
    /// </summary>
    private IrExpression ExtractGenericName(GenericNameSyntax generic)
    {
        var symbol = _semantic.GetSymbolInfo(generic).Symbol;
        if (symbol is ITypeSymbol or INamespaceSymbol)
            return TypeReferenceFromIdentifier(symbol, generic.Identifier.ValueText);

        if (IsLocalFunction(symbol))
            return _context.LowersLocalFunctions
                ? WrapMethodGroupForDelegate(
                    generic,
                    symbol,
                    new IrIdentifier(LocalNames.NameOf(symbol, generic.Identifier.ValueText))
                )
                : ReportUnboundLocalFunction(generic, generic.Identifier.ValueText);

        if (
            symbol
                is { IsStatic: false }
                    and (IPropertySymbol or IFieldSymbol or IEventSymbol or IMethodSymbol)
            && symbol.ContainingType is not null
            && !IsLocalLikeSymbol(symbol)
        )
            return WrapMethodGroupForDelegate(
                generic,
                symbol,
                new IrMemberAccess(
                    new IrThisExpression(),
                    generic.Identifier.ValueText,
                    BuildOrigin(symbol)
                )
            );

        if (
            symbol is { IsStatic: true } and (IPropertySymbol or IFieldSymbol or IMethodSymbol)
            && symbol.ContainingType is not null
        )
            return WrapMethodGroupForDelegate(
                generic,
                symbol,
                new IrMemberAccess(
                    TypeReferenceTo(symbol.ContainingType),
                    generic.Identifier.ValueText,
                    BuildOrigin(symbol)
                )
            );

        return WrapMethodGroupForDelegate(
            generic,
            symbol,
            new IrIdentifier(generic.Identifier.ValueText)
        );
    }

    /// <summary>
    /// An identifier can refer to a local, parameter, field, property, method, <em>or
    /// a type</em>. The semantic model tells us which — we emit <see cref="IrTypeReference"/>
    /// when the symbol is a type so backends can keep PascalCase for it (e.g., Dart's
    /// <c>Counter.zero</c> needs <c>Counter</c> preserved).
    /// <para>
    /// When the identifier resolves to an instance member of the containing type
    /// (C# allows the implicit-<c>this</c> shorthand), the extractor synthesizes
    /// an explicit <see cref="IrMemberAccess"/> with an <see cref="IrThisExpression"/>
    /// target. That keeps every backend that lowers the IR from having to
    /// reconstruct the member-vs-local distinction.
    /// </para>
    /// </summary>
    private IrExpression ExtractIdentifierName(IdentifierNameSyntax id)
    {
        var symbol = _semantic.GetSymbolInfo(id).Symbol;
        if (symbol is ITypeSymbol or INamespaceSymbol)
            return TypeReferenceFromIdentifier(symbol, id.Identifier.ValueText);

        if (IsLocalFunction(symbol))
            return _context.LowersLocalFunctions
                ? WrapMethodGroupForDelegate(
                    id,
                    symbol,
                    new IrIdentifier(IdentifierNameOf(id, symbol))
                )
                : ReportUnboundLocalFunction(id, id.Identifier.ValueText);

        // Inline method expansion: when the enclosing extractor is
        // lowering an `[Inline]` method body, each use of a method
        // parameter (including the extension receiver) substitutes to
        // the caller's argument IR instead of resolving to the
        // parameter symbol — parameters cannot exist at the call site.
        if (symbol is not null && _inlineParameterSubs?.TryGetValue(symbol, out var sub) is true)
            return sub;

        // Captured primary-constructor parameter referenced from a
        // member body: the bare reference becomes `this._field`, the
        // auto-synthesized storage. Paired with the aliased-parameter
        // read right after it.
        if (TryReadCapturedParameter(symbol, id) is { } capturedRead)
            return capturedRead;

        if (TryReadAliasedParameter(symbol, id) is { } aliasedRead)
            return aliasedRead;

        // `[Inline]` member referenced without an explicit qualifier
        // (same-type static access, extension receiver, etc.). Expand
        // before synthesizing any member-access wrapper so the
        // initializer flows through as if it had been written at the
        // call site.
        if (TryExpandInlineAccess(symbol) is { } inlined)
            return inlined;

        // Instance member reached through the implicit-this shorthand: promote to
        // an explicit this.Member access so backends don't have to rediscover the
        // elision.
        if (
            symbol
                is { IsStatic: false }
                    and (IPropertySymbol or IFieldSymbol or IEventSymbol or IMethodSymbol)
            && symbol.ContainingType is not null
            && !IsLocalLikeSymbol(symbol)
        )
        {
            var memberAccess = new IrMemberAccess(
                new IrThisExpression(),
                id.Identifier.ValueText,
                BuildOrigin(symbol)
            )
            {
                IsStorageRead = IsStorageMember(symbol),
            };

            return WrapMethodGroupForDelegate(id, symbol, memberAccess);
        }

        // Static member of the enclosing (or any other) type reached without a
        // qualifier: C# allows `StaticMethod(…)` from within a class to mean
        // `ClassName.StaticMethod(…)`, but TS/Dart don't. Synthesize the
        // qualifier as `IrMemberAccess(IrTypeReference(ClassName), name)` so
        // backends emit the fully-qualified form.
        if (
            symbol is { IsStatic: true } and (IPropertySymbol or IFieldSymbol or IMethodSymbol)
            && symbol.ContainingType is not null
        )
        {
            var staticAccess = new IrMemberAccess(
                TypeReferenceTo(symbol.ContainingType),
                id.Identifier.ValueText,
                BuildOrigin(symbol)
            );
            return WrapMethodGroupForDelegate(id, symbol, staticAccess);
        }

        return WrapMethodGroupForDelegate(
            id,
            symbol,
            new IrIdentifier(IdentifierNameOf(id, symbol))
            {
                ReceiverRead = ReceiverReadOf(id, symbol),
            }
        );
    }

    /// <summary>
    /// C# 14's <c>field</c>: the backing field of the enclosing property, reached
    /// through <c>this</c> (or the type, for a static property) under the name the
    /// property is declared with.
    /// </summary>
    private IrExpression ExtractBackingFieldAccess(FieldExpressionSyntax field)
    {
        if (
            _semantic.GetSymbolInfo(field).Symbol
            is not IFieldSymbol { AssociatedSymbol: IPropertySymbol property }
        )
            return ReportUnsupported(field, field.Kind().ToString());

        var target = BackingFieldOwner(property);

        var declaredName = ExplicitImplementationLowering.ImplementedInterfaceMember(property)?.Name
            ?? property.Name;

        return new IrMemberAccess(target, declaredName)
        {
            IsBackingFieldAccess = true,
            IsStorageRead = true,
        };
    }

    private IrExpression BackingFieldOwner(IPropertySymbol property) =>
        property.IsStatic ? TypeReferenceTo(property.ContainingType) : new IrThisExpression();

    /// <summary>
    /// The IR name of a local or parameter read: its disambiguated name when
    /// the body's map renamed it (#398) — looked up through
    /// <see cref="LocalBindingNames.TryGetRenamed"/>; a parameter
    /// that a flattened static member would shadow is renamed (see
    /// <see cref="IrParameterNaming"/>).
    /// </summary>
    private string IdentifierNameOf(IdentifierNameSyntax id, ISymbol? symbol)
    {
        if (LocalNames.TryGetRenamed(symbol, out var renamed))
            return renamed;

        return symbol is IParameterSymbol parameter
            ? IrParameterNaming.IrNameOf(parameter, _semantic.Compilation, _context.GroupingPolicy)
            : id.Identifier.ValueText;
    }

    private static bool IsLocalFunction(ISymbol? symbol) =>
        symbol is IMethodSymbol { MethodKind: MethodKind.LocalFunction };

    /// <summary>
    /// A reference to a local function. Its declaration statement is not
    /// lowered (it reports MS0001 itself), so the name binds to nothing the
    /// output declares: resolving it as a member of the enclosing type would
    /// print <c>C.local(...)</c>, a call that fails when it runs. The
    /// reference reports MS0001 and becomes the throwing placeholder instead.
    /// </summary>
    private IrUnsupportedExpression ReportUnboundLocalFunction(SyntaxNode node, string name) =>
        ReportUnsupported(
            node,
            "LocalFunction",
            $"Local function '{name}' is not supported by the transpiler, so a reference to it "
                + "has nothing to bind to."
        );

    private static bool IsLocalLikeSymbol(ISymbol symbol) =>
        symbol is ILocalSymbol or IParameterSymbol or IRangeVariableSymbol;

    /// <summary>
    /// Builds the value-position reference to <paramref name="type"/>. A nested type
    /// is qualified with its containers (<c>Outer.Inner</c>) — the same dotted shape
    /// <see cref="IrNamedTypeRef"/> carries in type positions — because C# lets the
    /// container's members name it unqualified while the emitted declaration lives in
    /// the container's companion namespace (#264). Segments honor <c>[Name]</c> overrides
    /// exactly like the type-position name. Top-level types keep their simple name.
    /// A type from another <c>[EmitPackage]</c> package carries its cross-assembly
    /// origin so the backend can import it from a value position.
    /// </summary>
    private IrTypeReference TypeReferenceTo(INamedTypeSymbol type) =>
        new(
            QualifiedNestedName(type) ?? EmittedTopLevelName(type, type.Name),
            CrossAssemblyOriginOf(type),
            IrTypeRefMapper.PrivateNestedSegmentCount(type),
            IrTypeRefMapper.NamespaceOf(type),
            type.IsAmbient()
        );

    /// <summary>
    /// Overload for identifier positions: a nested named type is qualified, anything
    /// else (top-level type, type parameter, namespace) keeps the source
    /// <paramref name="spelling"/>. Only a named type carries an origin.
    /// </summary>
    private IrTypeReference TypeReferenceFromIdentifier(ISymbol symbol, string spelling)
    {
        if (symbol is not INamedTypeSymbol type)
            return new(spelling);

        return new(
            QualifiedNestedName(type) ?? EmittedTopLevelName(type, spelling),
            CrossAssemblyOriginOf(type),
            IrTypeRefMapper.PrivateNestedSegmentCount(type),
            IrTypeRefMapper.NamespaceOf(type),
            type.IsAmbient()
        );
    }

    /// <summary>
    /// The name a top-level type is declared under: its <c>[Name]</c> override, as in a
    /// type position. A <paramref name="spelling"/> that is not the type's own name (a
    /// <c>using</c> alias) is kept, since the alias machinery resolves it by that text.
    /// </summary>
    private string EmittedTopLevelName(INamedTypeSymbol type, string spelling) =>
        spelling == type.Name ? SymbolHelper.GetNameOverride(type, _target) ?? spelling : spelling;

    /// <summary>
    /// The cross-assembly origin of <paramref name="type"/> — the same lookup the
    /// type-position mapper performs — or null for an intra-project or BCL type.
    /// </summary>
    private IrTypeOrigin? CrossAssemblyOriginOf(INamedTypeSymbol type) =>
        _originResolver.ResolveThroughOutermost(type);

    /// <summary>
    /// The container-qualified name of a nested type, or <c>null</c> for a top-level
    /// type (callers fall back to their own spelling on <c>null</c>).
    /// </summary>
    private string? QualifiedNestedName(INamedTypeSymbol type) =>
        type.ContainingType is null ? null : IrTypeRefMapper.BuildQualifiedName(type, _target);

    /// <summary>
    /// True when the identifier runs while a field or property initializer
    /// runs (<see cref="MemberInitializerSyntax.Contains"/>, stopping at
    /// executable bodies: a block lambda inside the initializer runs later).
    /// Captured primary-ctor parameter references must not be rewritten in
    /// these positions because field initializers execute before the
    /// constructor body assigns the synthesized backing field.
    /// </summary>
    private static bool IsInsideInitializer(SyntaxNode node) =>
        MemberInitializerSyntax.Contains(node, stopAtExecutableBodies: true);

    /// <summary>
    /// A member-body read of a primary-constructor parameter captured into a
    /// synthesized backing field (Roslyn synthesizes the same field on the C#
    /// side): the read becomes <c>this._field</c>, so the emitted code goes
    /// through the field instead of an out-of-scope parameter binding.
    /// <c>null</c> for any other identifier, and inside an initializer, which
    /// keeps the bare parameter: a field initializer executes before the
    /// constructor body assigns the synthesized field, so reading
    /// <c>this._field</c> there would observe <c>undefined</c> — unless the
    /// initializer is deferred into the constructor body after the assignment
    /// (<see cref="PrimaryCtorExtractionScope.InitializersRunInConstructor"/>).
    /// </summary>
    private IrMemberAccess? TryReadCapturedParameter(ISymbol? symbol, SyntaxNode id)
    {
        if (symbol is not IParameterSymbol parameter || PrimaryCtorScope is not { } scope)
            return null;

        if (!scope.CapturedParams.TryGetValue(parameter, out var fieldName))
            return null;

        return scope.InitializersRunInConstructor || !IsInsideInitializer(id)
            ? new IrMemberAccess(new IrThisExpression(), fieldName)
            : null;
    }

    /// <summary>
    /// An aliased-parameter read: a member body reads a primary-constructor
    /// parameter folded into the property that only exposes it
    /// (<c>A { get; } = a</c>), and the property the backends emit as a
    /// parameter property is the parameter's only storage, so the read
    /// becomes <c>this.A</c>. <c>null</c> for any other identifier, and
    /// inside an initializer, which keeps the bare parameter as captured
    /// parameters do: it is in scope when the initializer is deferred into
    /// the constructor body
    /// (<see cref="PrimaryCtorExtractionScope.InitializersRunInConstructor"/>),
    /// and a field initializer cannot read the parameter property either,
    /// since it runs before the constructor assigns it.
    /// </summary>
    private IrMemberAccess? TryReadAliasedParameter(ISymbol? symbol, SyntaxNode id)
    {
        if (symbol is not IParameterSymbol parameter || PrimaryCtorScope is not { } scope)
            return null;

        if (!scope.AliasedParams.TryGetValue(parameter, out var property))
            return null;

        return IsInsideInitializer(id)
            ? null
            : new IrMemberAccess(new IrThisExpression(), property.Name, BuildOrigin(property));
    }

    // ── Literals ──────────────────────────────────────────────────────────

    private IrLiteral ExtractLiteral(LiteralExpressionSyntax lit)
    {
        var literal = ExtractLiteralValue(lit);

        return ImplicitEnumTargetOf(lit) is { } enumType
            ? literal with
            {
                EnumConversionType = IrTypeRefMapper.Map(enumType, _originResolver, _target),
            }
            : literal;
    }

    /// <summary>
    /// The enum a literal converts to implicitly: only a constant <c>0</c>
    /// does (C#'s implicit enumeration conversion).
    /// </summary>
    private ITypeSymbol? ImplicitEnumTargetOf(LiteralExpressionSyntax lit)
    {
        var conversion = _semantic.GetConversion(lit);

        if (!conversion.IsEnumeration || !conversion.IsImplicit)
            return null;

        var converted = _semantic.GetTypeInfo(lit).ConvertedType;

        return
            converted
                is INamedTypeSymbol
                {
                    OriginalDefinition.SpecialType: SpecialType.System_Nullable_T,
                } nullable
            ? nullable.TypeArguments[0]
            : converted;
    }

    private IrLiteral ExtractLiteralValue(LiteralExpressionSyntax lit)
    {
        var value = _semantic.GetConstantValue(lit).Value;
        return lit.Kind() switch
        {
            SyntaxKind.NullLiteralExpression => new IrLiteral(null, IrLiteralKind.Null),
            SyntaxKind.TrueLiteralExpression => new IrLiteral(true, IrLiteralKind.Boolean),
            SyntaxKind.FalseLiteralExpression => new IrLiteral(false, IrLiteralKind.Boolean),
            SyntaxKind.NumericLiteralExpression => ClassifyNumericInContext(lit, value),
            SyntaxKind.StringLiteralExpression => new IrLiteral(value, IrLiteralKind.String),
            SyntaxKind.CharacterLiteralExpression => new IrLiteral(value, IrLiteralKind.Char),
            _ => new IrLiteral(value, IrLiteralKind.Default),
        };
    }

    /// <summary>
    /// Classifies a numeric literal based on the target type the SemanticModel
    /// inferred at the call site. C#'s implicit conversions — `100` in a
    /// `decimal` context, `150` in a `BigInteger` context — carry through the
    /// `ConvertedType`, and the backend needs that info to pick the right
    /// runtime representation (<c>new Decimal("100")</c>, <c>150n</c>): those
    /// two carry their digits through <see cref="ConstantLiteralOfKind"/>; a
    /// literal in any other slot keeps its own kind (a 64-bit slot folds
    /// before, in <see cref="FoldedInt64Constant"/>).
    /// </summary>
    private IrLiteral ClassifyNumericInContext(LiteralExpressionSyntax lit, object? value) =>
        value is null
            ? ClassifyNumeric(value)
            : ConstantLiteralOfKind(
                value,
                DigitCarryingTarget(_semantic.GetTypeInfo(lit).ConvertedType)
            );

    /// <summary>
    /// The endpoint of <paramref name="convertedType"/>, nullable or not, when
    /// it is <c>decimal</c> or <c>BigInteger</c>: a literal in a
    /// <c>decimal?</c> slot (<c>decimal? d = 5</c>) is a decimal value too,
    /// since no conversion node follows a literal (#606).
    /// </summary>
    private static IrNumericEndpoint? DigitCarryingTarget(ITypeSymbol? convertedType) =>
        NumericEndpoints.Of(convertedType)
            is { Kind: IrNumericKind.Decimal or IrNumericKind.BigInteger, IsEnum: false } endpoint
            ? endpoint
            : null;

    private static IrLiteral ClassifyNumeric(object? value) =>
        value switch
        {
            int i => new IrLiteral(i, IrLiteralKind.Int32),
            long l => new IrLiteral(l, IrLiteralKind.Int64),
            ulong u => new IrLiteral(u, IrLiteralKind.UInt64),
            double d => new IrLiteral(d, IrLiteralKind.Float64),
            float f => new IrLiteral((double)f, IrLiteralKind.Float64),
            decimal dec => new IrLiteral(dec, IrLiteralKind.Decimal),
            _ => new IrLiteral(value, IrLiteralKind.Int32),
        };

    // ── Operators ─────────────────────────────────────────────────────────

    private IrExpression ExtractBinary(BinaryExpressionSyntax bin)
    {
        // Roslyn parses bare `o is Foo` (type test without designator) as a
        // BinaryExpressionSyntax of kind IsExpression, not as an IsPatternExpression.
        // Normalize to IrIsPatternExpression so backends see a single pattern shape.
        if (
            bin.Kind() == SyntaxKind.IsExpression
            && !_context.KeepsReflectionSourceForms
            && _semantic.GetOperation(bin)
                is IIsPatternOperation { Pattern: IConstantPatternOperation pattern }
        )
            return new IrIsPatternExpression(
                Extract(bin.Left),
                GuardedConstantPattern(
                    ExtractConstantName(bin.Right),
                    bin.Right,
                    bin.Right,
                    pattern.InputType
                )
            );

        if (bin.Kind() == SyntaxKind.IsExpression && bin.Right is TypeSyntax typeRhs)
            return ExtractIsTypeTest(bin, typeRhs);

        if (bin.Kind() == SyntaxKind.AsExpression && bin.Right is TypeSyntax asType)
            return ExtractAsCast(bin, asType);

        if (MapBinaryOp(bin.Kind()) is not { } mappedOp)
            return ReportUnsupported(bin, bin.Kind().ToString());

        // Ahead of the dynamic lowering, which takes a delegate for a number or text.
        if (TryExtractDelegateBinary(bin) is { } delegateBinary)
            return delegateBinary;

        if (TryExtractDynamicBinary(bin, mappedOp) is { } dynamicBinary)
            return dynamicBinary;

        var op = NarrowBuiltinOperator(mappedOp, bin);

        return TryExtractUserBinary(bin, op)
            ?? TryExtractValueEquality(bin)
            ?? TryExtractNullableBooleanLogic(bin, op)
            ?? TryExtractLiftedBinary(bin, op)
            ?? TryExtractStringConcatenation(bin)
            ?? ReduceOverflow(
                _semantic.GetOperation(bin),
                BuildBinary(bin, op, LeftOperandOf(bin), OperandOf(bin.Right), isLifted: false)
            );
    }

    /// <summary>
    /// Records the enum type of a built-in enum operator's result on the
    /// lowered operator (<see cref="IrBinaryExpression.EnumResultType"/>,
    /// <see cref="IrUnaryExpression.EnumResultType"/>): an arithmetic or
    /// bitwise operator, a compound assignment or an increment whose C# type
    /// is an enum, so a target whose enum type is narrower than the underlying
    /// integer can type the value. A comparison yields a <c>bool</c> and is
    /// left as it is; a user-defined operator lowers to a call.
    /// </summary>
    private IrExpression WithEnumResultType(ExpressionSyntax node, IrExpression lowered)
    {
        if (EnumResultTypeOf(node) is not { } enumType)
            return lowered;

        return IrEnumResultTypes.With(
            lowered,
            IrTypeRefMapper.Map(enumType, _originResolver, _target)
        );
    }

    /// <summary>
    /// The enum type of <paramref name="node"/>'s value: <c>E</c> for an
    /// <c>E</c> or an <c>E?</c> (a lifted operator computes the non-null
    /// case as an <c>E</c>); <c>null</c> for any other type.
    /// </summary>
    private ITypeSymbol? EnumResultTypeOf(ExpressionSyntax node)
    {
        var type = _semantic.GetTypeInfo(node).Type;

        var underlying = type
            is INamedTypeSymbol
            {
                OriginalDefinition.SpecialType: SpecialType.System_Nullable_T,
            } nullable
            ? nullable.TypeArguments[0]
            : type;

        return underlying is { TypeKind: TypeKind.Enum } ? underlying : null;
    }

    /// <summary>
    /// The ordinary lowering of <c>left op right</c> over already extracted
    /// operands, whose syntax gives their types; <paramref name="operatorSyntax"/>
    /// (the binary expression or compound assignment) gives the operator a
    /// numeric node carries. A lifted operator reuses it
    /// for its non-null case: <paramref name="isLifted"/> peels
    /// <c>Nullable&lt;T&gt;</c> from the operand types. It stays false for
    /// an unlifted operator such as <c>a == null</c> on a <c>decimal?</c>,
    /// which is not a Decimal method call.
    /// </summary>
    private IrExpression BuildBinary(
        ExpressionSyntax operatorSyntax,
        IrBinaryOp op,
        OperatorOperand left,
        OperatorOperand right,
        bool isLifted
    )
    {
        if (isLifted && UserBinaryOver(operatorSyntax, op, left.Value, right.Value) is { } user)
            return user;

        if (TryBuildTemporalBinary(operatorSyntax, op, left.Value, right.Value) is { } temporal)
            return temporal;

        // decimal arithmetic needs a special lowering: legacy emits
        // `a.plus(b)` / `.times(b)` / `.div(b)` / etc. on the decimal.js
        // Decimal class rather than raw `+` / `*` / `/`. Detect via
        // SemanticModel and normalize to an IrCallExpression so every
        // backend that supports BCL-style dispatch produces the same
        // shape without re-walking types later.
        if (
            MapDecimalBinaryMethod(op) is { } decimalMethod
            && AreDecimalOperands(left, right, isLifted)
        )
        {
            return BuildDecimalBinaryCall(left.Value, right.Value, decimalMethod);
        }

        // Temporal types reject the built-in relational operators at
        // runtime ("TypeError: Do not use built-in arithmetic operators
        // with Temporal objects"). Rewrite `a > b` to
        // `Temporal.PlainDate.compare(a, b) > 0` (and the other three
        // relational operators) so the generated code runs. Equality
        // stays on the existing library-helper path. The lowering is
        // TypeScript-specific — Dart uses a native `DateTime` with
        // working relational operators and Kotlin consumers will
        // surface different receivers entirely — so the rewrite only
        // fires for the TypeScript target or when the extractor is
        // running target-agnostic (unit tests that do not pin a
        // specific backend).
        if (
            (_target is null or Metano.Annotations.TargetLanguage.TypeScript)
            && op.IsRelational()
            && TemporalOperandType(left.Syntax, right.Syntax) is { } temporalType
        )
        {
            return BuildTemporalCompareCall(left.Value, right.Value, op, temporalType);
        }

        return BuildNumericBinary(operatorSyntax, op, left.Value, right);
    }

    private bool AreDecimalOperands(OperatorOperand left, OperatorOperand right, bool isLifted) =>
        isLifted
            ? IsDecimalOrNullableDecimalOperand(left.Syntax)
                && IsDecimalOrNullableDecimalOperand(right.Syntax)
            : IsDecimalOperand(left.Syntax) && IsDecimalOperand(right.Syntax);

    /// <summary>
    /// Lowers <c>x as T</c> to its definition, <c>x is T ? (T)x : null</c>,
    /// over the existing type-pattern and conditional IR so every backend
    /// reuses its own <c>is</c> lowering. A nullable target (<c>int?</c>,
    /// <c>Person?</c>) tests its underlying type, and a non-stable <c>x</c>
    /// is bound once. A target with no runtime type test reports MS0001
    /// instead, and an exception without a runtime class MS0045
    /// (<see cref="ExceptionRuntimeClassReporter"/>).
    /// </summary>
    private IrExpression ExtractAsCast(BinaryExpressionSyntax asCast, TypeSyntax typeSyntax)
    {
        var castType = ResolvePatternType(typeSyntax);
        var testedType = castType is IrNullableTypeRef nullable ? nullable.Inner : castType;

        if (UntestableTypeTest(asCast, typeSyntax, testedType, binds: true) is { } untestable)
            return untestable;

        var inputType = StaticTypeOf(asCast.Left);

        return BindValueOnce(Extract(asCast.Left), value => new IrConditionalExpression(
            new IrIsPatternExpression(
                value,
                new IrTypePattern(testedType) { InputType = inputType }
            ),
            new IrCastExpression(value, castType),
            new IrLiteral(null, IrLiteralKind.Null)
        )
        {
            AsTarget = castType,
        });
    }

    /// <summary>
    /// <c>x is T</c> without a designator, normalized to the
    /// <see cref="IrIsPatternExpression"/> shape a pattern takes.
    /// </summary>
    private IrExpression ExtractIsTypeTest(BinaryExpressionSyntax isTest, TypeSyntax typeSyntax)
    {
        var type = ResolvePatternType(typeSyntax);

        if (UntestableTypeTest(isTest, typeSyntax, type, binds: false) is { } untestable)
            return untestable;

        return BuildIsPattern(
            isTest.Left,
            Extract(isTest.Left),
            new IrTypePattern(type) { InputType = StaticTypeOf(isTest.Left) }
        );
    }

    /// <summary>
    /// The placeholder an <c>x is T</c> / <c>x as T</c> <paramref name="test"/>
    /// lowers to when the target cannot test <paramref name="testedType"/> —
    /// reported as <c>MS0045</c> for an exception without a runtime class
    /// (<see cref="ExceptionRuntimeClassReporter"/>), <c>MS0001</c> for any
    /// other type without a runtime test — or <c>null</c> when it can.
    /// </summary>
    private IrUnsupportedExpression? UntestableTypeTest(
        BinaryExpressionSyntax test,
        TypeSyntax typeSyntax,
        IrTypeRef testedType,
        bool binds
    )
    {
        if (
            _semantic.GetTypeInfo(typeSyntax).Type is { } written
            && _exceptionClassReporter.LacksRuntimeClass(written)
        )
            return ReportUnanswerableExceptionTest(written, test);

        if (!HasRuntimeTypeTest(testedType))
            return ReportUnsupported(
                test,
                test.Kind().ToString(),
                NoRuntimeTypeTestMessage("Expression", test)
            );

        return
            binds
            && ReportsImmutableTestedAsMutableInterface(
                test,
                _semantic.GetTypeInfo(typeSyntax).Type,
                _semantic.GetTypeInfo(test.Left).Type
            )
            ? new IrUnsupportedExpression(test.Kind().ToString()) { ResultType = testedType }
            : null;
    }

    /// <summary>
    /// Reports <c>MS0045</c> for a test against an exception without a
    /// runtime class and returns the placeholder it lowers to.
    /// </summary>
    private IrUnsupportedExpression ReportUnanswerableExceptionTest(
        ITypeSymbol exceptionType,
        BinaryExpressionSyntax test
    )
    {
        _exceptionClassReporter.ReportUnanswerableTest(exceptionType, test);

        return new IrUnsupportedExpression(test.Kind().ToString());
    }

    private static string NoRuntimeTypeTestMessage(string construct, SyntaxNode node) =>
        $"{construct} '{node}' cannot be lowered: its type has no runtime type test in the "
        + "target (type parameters and collections are erased).";

    /// <summary>
    /// TypeScript erases static types, so a type test exists only where
    /// <see cref="IrRuntimeTypeTest"/> finds a runtime representation to test.
    /// Dart reifies types and tests any type natively.
    /// </summary>
    private bool HasRuntimeTypeTest(IrTypeRef type) =>
        _target is not (null or Metano.Annotations.TargetLanguage.TypeScript)
        || IrRuntimeTypeTest.ExistsFor(type);

    private IrExpression ExtractAssignment(AssignmentExpressionSyntax assign)
    {
        if (
            (
                TryReportTupleElementWrite(assign, assign.Left)
                ?? TryReportImmutableArrayBuilderCountWrite(assign, assign.Left)
            ) is
            { } unsupportedWrite
        )
            return unsupportedWrite;

        if (TryReportUnloweredDelegateOperation(assign) is { } unloweredDelegate)
            return unloweredDelegate;

        if (
            !_context.KeepsNativeCollections
            && TryExtractCollectionElementUpdate(assign) is { } elementUpdate
        )
            return elementUpdate;

        // Extension property assignment (`receiver.Prop = value` or any
        // compound form) — rewrite to a helper call against the property's
        // `$set` companion. Compound operators (`+=`, `++` via this path is
        // never reached but `+=` is) and the simple assign use the same
        // lowering shape; the receiver-once IR (IrLetExpression) protects
        // impure receivers from double evaluation.
        if (
            assign.Left is MemberAccessExpressionSyntax setterMember
            && _semantic.GetSymbolInfo(setterMember).Symbol is IPropertySymbol setterProp
            && TryResolveExtensionPropertyLowering(setterProp, setterMember.Expression)
                is { } setterLowering
        )
        {
            return BuildExtensionPropertyAssignment(
                setterMember,
                setterProp,
                setterLowering,
                assign
            );
        }

        // Extension indexer assignment (`receiver[i] = value`, `+=`, etc.) —
        // routes through the same `$set` companion / receiver-once pattern
        // as extension properties. The index expression is also captured
        // once for compound forms so an impure index (`xs[NextIndex()]`)
        // doesn't fire twice.
        if (
            assign.Left is ElementAccessExpressionSyntax indexerLeft
            && _semantic.GetSymbolInfo(indexerLeft).Symbol is IPropertySymbol indexerProp
            && indexerProp.IsIndexer
            && TryResolveExtensionIndexerLowering(indexerProp, indexerLeft) is { } indexerLowering
        )
        {
            return BuildExtensionIndexerAssignment(
                indexerLeft,
                indexerProp,
                indexerLowering,
                assign
            );
        }

        if (TryExtractUserCompoundAssignment(assign) is { } userCompound)
            return userCompound;

        if (TryExtractEventSubscription(assign) is { } subscription)
            return subscription;

        if (TryExtractDynamicCompoundAssignment(assign) is { } dynamicCompound)
            return dynamicCompound;

        var target = Extract(assign.Left);

        if (IsUnsupportedPlaceholder(target))
            return target;

        var assignment = TryExtractNullableBooleanCompoundAssignment(assign, target)
            ?? TryExtractLiftedCompoundAssignment(assign, target)
            ?? TryExtractStringCompoundConcatenation(assign, target)
            ?? BuildCompoundAssignment(target, assign);

        return WithElementStoreLocation(assign, assignment);
    }

    /// <summary>
    /// <paramref name="assignment"/> with its <see cref="IrBinaryExpression.Location"/>
    /// when it stores through an element access (<c>r[i] = v</c>,
    /// <c>r[^n] = v</c>) for a target whose collections are runtime classes,
    /// which may report the store where its value is used.
    /// </summary>
    private IrExpression WithElementStoreLocation(
        AssignmentExpressionSyntax assign,
        IrExpression assignment
    ) =>
        !_context.KeepsNativeCollections
        && assignment
            is IrBinaryExpression
            {
                Operator: IrBinaryOp.Assign,
                Left: IrElementAccess or IrFromEndElementAccess,
            } store
            ? store with
            {
                Location = SourceLocationOf(assign),
            }
            : assignment;

    private IrExpression ExtractUnary(ExpressionSyntax node, bool isPrefix)
    {
        // `x!` (SuppressNullableWarning) is null-forgiving in C# but
        // has no JS / TS analogue — pass the operand through
        // untouched. UnaryPlus (`+x`) is a numeric identity; collapse
        // to the operand for the same reason.
        if (
            node is PostfixUnaryExpressionSyntax suppress
            && suppress.IsKind(SyntaxKind.SuppressNullableWarningExpression)
        )
            return AssertNonNull(suppress);

        if (node is PrefixUnaryExpressionSyntax prefix && TryExtractUserUnary(prefix) is { } user)
            return user;

        if (node is PrefixUnaryExpressionSyntax plus && plus.IsKind(SyntaxKind.UnaryPlusExpression))
            return Extract(plus.Operand);

        if (
            IncrementedOperand(node) is { } incremented
            && (
                TryReportTupleElementWrite(node, incremented)
                ?? TryReportImmutableArrayBuilderCountWrite(node, incremented)
            )
                is { } unsupportedWrite
        )
            return unsupportedWrite;

        var (mappedOp, operand) = node switch
        {
            PrefixUnaryExpressionSyntax pre => (MapUnaryOp(pre.Kind()), pre.Operand),
            PostfixUnaryExpressionSyntax post => (MapUnaryOp(post.Kind()), post.Operand),
            _ => throw new ArgumentException("Not a unary expression", nameof(node)),
        };

        // `^n` outside an element access (`Index i = ^1;`), pointer `&x` /
        // `*p`: no IR operator models them.
        if (mappedOp is not { } op)
            return ReportUnsupported(node, node.Kind().ToString());

        var isIncrementOrDecrement = op is IrUnaryOp.Increment or IrUnaryOp.Decrement;

        if (!isIncrementOrDecrement)
            return TryExtractLiftedUnary(node, op, operand)
                ?? ReduceOverflow(
                    _semantic.GetOperation(node),
                    BuildUnary(node, op, Extract(operand), operand)
                );

        if (
            !_context.KeepsNativeCollections
            && TryExtractCollectionElementIncrement(node, operand, isPrefix) is { } elementUpdate
        )
            return elementUpdate;

        // `receiver.Prop++` against an extension property rewrites to a
        // let-bound setter call so the receiver evaluates exactly once
        // (a used value yields the stored or previous one, #695).
        if (
            operand is MemberAccessExpressionSyntax incMember
            && _semantic.GetSymbolInfo(incMember).Symbol is IPropertySymbol incProp
            && TryResolveExtensionPropertyLowering(incProp, incMember.Expression) is { } incLowering
        )
        {
            return BuildExtensionPropertyIncrement(node, incMember, incProp, incLowering, op);
        }

        // `receiver[i]++` against an extension indexer — same receiver-once
        // lowering as compound assignment, with the increment expressed as
        // `item$set(r, i, item$get(r, i) + 1)`.
        if (
            operand is ElementAccessExpressionSyntax incIndexer
            && _semantic.GetSymbolInfo(incIndexer).Symbol is IPropertySymbol incIndexerProp
            && incIndexerProp.IsIndexer
            && TryResolveExtensionIndexerLowering(incIndexerProp, incIndexer)
                is { } incIndexerLowering
        )
        {
            return BuildExtensionIndexerIncrement(
                node,
                incIndexer,
                incIndexerProp,
                incIndexerLowering,
                op
            );
        }

        var extractedOperand = Extract(operand);

        if (IsUnsupportedPlaceholder(extractedOperand))
            return extractedOperand;

        return TryExtractUserIncrement(node, op, extractedOperand, isPrefix, () =>
            ExtractBuiltinIncrement(node, operand, op, extractedOperand, isPrefix)
        ) ?? ExtractBuiltinIncrement(node, operand, op, extractedOperand, isPrefix);
    }

    /// <summary>
    /// <c>x++</c>, <c>++x</c>, <c>x--</c> or <c>--x</c> through the built-in
    /// operator of the operand's type: lifted over a nullable value, stored
    /// through the code of a <c>char</c> or the methods of a <c>decimal</c>,
    /// rounded to a <c>float</c>, reduced to an integer kind, or the native
    /// operator.
    /// </summary>
    private IrExpression ExtractBuiltinIncrement(
        ExpressionSyntax node,
        ExpressionSyntax operand,
        IrUnaryOp op,
        IrExpression extractedOperand,
        bool isPrefix
    )
    {
        if (IsCharStoreTarget(operand))
            return ExtractCharIncrement(node, operand, op, extractedOperand, isPrefix);

        if (IsNullableValueOperand(operand))
            return LiftIncrement(node, operand, op, extractedOperand, isPrefix);

        if (IsDecimalStoreTarget(operand))
            return ExtractDecimalIncrement(node, op, extractedOperand, isPrefix);

        if (RoundsToSingle(_semantic.GetOperation(node)))
            return ExtractSingleIncrement(node, op, extractedOperand, isPrefix);

        return TryExtractReducedIncrement(node, operand, op, extractedOperand, isPrefix)
            ?? NativeOrSteppedIncrement(node, operand, op, extractedOperand, isPrefix);
    }

    /// <summary>
    /// The increment of an operand no type needs a reduction for: the native operator,
    /// unless the write has to go past the getter it reads through.
    /// </summary>
    private IrExpression NativeOrSteppedIncrement(
        ExpressionSyntax node,
        ExpressionSyntax operand,
        IrUnaryOp op,
        IrExpression extractedOperand,
        bool isPrefix
    )
    {
        if (ReadsThroughGetterAndWritesPastIt(operand))
            return ExtractSteppedStore(node, operand, op, extractedOperand, isPrefix);

        return new IrUnaryExpression(op, extractedOperand, isPrefix);
    }

    /// <summary>An increment with a native operator spelled as <c>f = f ± 1</c>.</summary>
    private IrExpression ExtractSteppedStore(
        ExpressionSyntax node,
        ExpressionSyntax operand,
        IrUnaryOp op,
        IrExpression target,
        bool isPrefix
    ) =>
        WriteIncrement(node, target, isPrefix, current =>
            WithEnumResultType(
                node,
                new IrBinaryExpression(current, StepOperatorOf(op), OneOf(operand))
            )
        );

    /// <summary>
    /// <c>f++</c>, <c>++f</c>, <c>f--</c> or <c>--f</c> on a <c>float</c>
    /// the target rounds (#695): <c>f = round(f ± 1)</c>. A postfix form
    /// whose value is used binds the previous value, since the step is not
    /// invertible once rounded.
    /// </summary>
    private IrExpression ExtractSingleIncrement(
        ExpressionSyntax node,
        IrUnaryOp op,
        IrExpression target,
        bool isPrefix
    ) =>
        WriteIncrement(node, target, isPrefix, current =>
            SinglePrecisionRounding.Round(
                new IrBinaryExpression(current, StepOperatorOf(op), OneLiteral)
            )
        );

    /// <summary>
    /// <c>x!</c>: a reference or type-parameter value keeps the assertion so a
    /// target that checks nullability statically reads it as non-null. A
    /// <c>null!</c> / <c>default!</c> (a <c>null</c> literal for a reference type)
    /// keeps it unless its destination accepts <c>null</c>, which a static check
    /// would otherwise reject the bare <c>null</c> for (#794; see
    /// <see cref="WithLiteralAssertion"/>). A nullable value type keeps its nullable type in
    /// C#, any other literal has no value to assert on, and any other operand
    /// has nothing to assert, so those pass through.
    /// </summary>
    private IrExpression AssertNonNull(PostfixUnaryExpressionSyntax suppress)
    {
        var operand = suppress.Operand;
        var value = Extract(operand);

        return value is IrLiteral { Kind: IrLiteralKind.Null }
                ? WithLiteralAssertion(suppress, value)
            : value is not IrLiteral
            && !IsUnsupportedPlaceholder(value)
            && MayBeNullReference(operand)
                ? new IrUnaryExpression(IrUnaryOp.NonNullAssertion, value, IsPrefix: false)
            : value;
    }

    /// <summary>
    /// Whether the assertion changes what the target sees: the operand is a
    /// reference or type-parameter value, other than a variable, parameter,
    /// field or property declared non-nullable (<c>string s; s!</c>), which
    /// the target already reads as non-null.
    /// </summary>
    private bool MayBeNullReference(ExpressionSyntax operand) =>
        _semantic.GetTypeInfo(operand).Type is { IsReferenceType: true } or ITypeParameterSymbol
        && !IsDeclaredNonNullable(_semantic.GetSymbolInfo(operand).Symbol);

    private static bool IsDeclaredNonNullable(ISymbol? symbol) =>
        symbol switch
        {
            IParameterSymbol parameter => IsNonNullableReference(parameter.Type),
            ILocalSymbol local => IsNonNullableReference(local.Type),
            IFieldSymbol field => IsNonNullableReference(field.Type),
            IPropertySymbol { IsIndexer: false } property => IsNonNullableReference(property.Type),
            _ => false,
        };

    private static bool IsNonNullableReference(ITypeSymbol type) =>
        type is { IsReferenceType: true, NullableAnnotation: NullableAnnotation.NotAnnotated };

    /// <summary>
    /// The ordinary lowering of a prefix <c>-x</c>, <c>!x</c> or <c>~x</c>
    /// over an extracted operand, which a lifted operator reuses for its
    /// non-null case. Decimal negation is not a JS unary operator — the value
    /// is a Decimal instance — so it becomes <c>x.neg()</c>.
    /// </summary>
    private IrExpression BuildUnary(
        ExpressionSyntax unarySyntax,
        IrUnaryOp op,
        IrExpression operand,
        ExpressionSyntax operandSyntax
    )
    {
        if (TemporalOperatorOf(_semantic.GetOperation(unarySyntax)) is { } temporal)
            return TemporalOperatorCall(temporal, operand);

        return op is IrUnaryOp.Negate && IsDecimalOrNullableDecimalOperand(operandSyntax)
            ? new IrCallExpression(new IrMemberAccess(operand, "neg"), [])
            : new IrUnaryExpression(op, operand);
    }

    private static IrBinaryOp? MapBinaryOp(SyntaxKind kind) =>
        kind switch
        {
            SyntaxKind.AddExpression => IrBinaryOp.Add,
            SyntaxKind.SubtractExpression => IrBinaryOp.Subtract,
            SyntaxKind.MultiplyExpression => IrBinaryOp.Multiply,
            SyntaxKind.DivideExpression => IrBinaryOp.Divide,
            SyntaxKind.ModuloExpression => IrBinaryOp.Modulo,
            SyntaxKind.EqualsExpression => IrBinaryOp.Equal,
            SyntaxKind.NotEqualsExpression => IrBinaryOp.NotEqual,
            SyntaxKind.LessThanExpression => IrBinaryOp.LessThan,
            SyntaxKind.LessThanOrEqualExpression => IrBinaryOp.LessThanOrEqual,
            SyntaxKind.GreaterThanExpression => IrBinaryOp.GreaterThan,
            SyntaxKind.GreaterThanOrEqualExpression => IrBinaryOp.GreaterThanOrEqual,
            SyntaxKind.LogicalAndExpression => IrBinaryOp.LogicalAnd,
            SyntaxKind.LogicalOrExpression => IrBinaryOp.LogicalOr,
            SyntaxKind.BitwiseAndExpression => IrBinaryOp.BitwiseAnd,
            SyntaxKind.BitwiseOrExpression => IrBinaryOp.BitwiseOr,
            SyntaxKind.ExclusiveOrExpression => IrBinaryOp.BitwiseXor,
            SyntaxKind.LeftShiftExpression => IrBinaryOp.LeftShift,
            SyntaxKind.RightShiftExpression => IrBinaryOp.RightShift,
            SyntaxKind.UnsignedRightShiftExpression => IrBinaryOp.UnsignedRightShift,
            SyntaxKind.CoalesceExpression => IrBinaryOp.NullCoalescing,
            // Unmapped binary kinds surface as null rather than silently
            // miscompiling as IrBinaryOp.Add; the caller reports MS0001 at
            // the expression.
            _ => null,
        };

    private static IrBinaryOp MapAssignmentOp(SyntaxKind kind) =>
        kind switch
        {
            SyntaxKind.SimpleAssignmentExpression => IrBinaryOp.Assign,
            SyntaxKind.AddAssignmentExpression => IrBinaryOp.AddAssign,
            SyntaxKind.SubtractAssignmentExpression => IrBinaryOp.SubtractAssign,
            SyntaxKind.MultiplyAssignmentExpression => IrBinaryOp.MultiplyAssign,
            SyntaxKind.DivideAssignmentExpression => IrBinaryOp.DivideAssign,
            SyntaxKind.ModuloAssignmentExpression => IrBinaryOp.ModuloAssign,
            SyntaxKind.AndAssignmentExpression => IrBinaryOp.BitwiseAndAssign,
            SyntaxKind.OrAssignmentExpression => IrBinaryOp.BitwiseOrAssign,
            SyntaxKind.ExclusiveOrAssignmentExpression => IrBinaryOp.BitwiseXorAssign,
            SyntaxKind.LeftShiftAssignmentExpression => IrBinaryOp.LeftShiftAssign,
            SyntaxKind.RightShiftAssignmentExpression => IrBinaryOp.RightShiftAssign,
            SyntaxKind.UnsignedRightShiftAssignmentExpression =>
                IrBinaryOp.UnsignedRightShiftAssign,
            SyntaxKind.CoalesceAssignmentExpression => IrBinaryOp.NullCoalescingAssign,
            // Internal invariant: the arms above cover every assignment kind
            // Roslyn parses, so this only fires if a new kind is introduced.
            _ => throw new ArgumentOutOfRangeException(
                nameof(kind),
                kind,
                $"Unsupported assignment syntax kind '{kind}'."
            ),
        };

    private static IrUnaryOp? MapUnaryOp(SyntaxKind kind) =>
        kind switch
        {
            SyntaxKind.UnaryMinusExpression => IrUnaryOp.Negate,
            SyntaxKind.LogicalNotExpression => IrUnaryOp.LogicalNot,
            SyntaxKind.BitwiseNotExpression => IrUnaryOp.BitwiseNot,
            SyntaxKind.PreIncrementExpression or SyntaxKind.PostIncrementExpression =>
                IrUnaryOp.Increment,
            SyntaxKind.PreDecrementExpression or SyntaxKind.PostDecrementExpression =>
                IrUnaryOp.Decrement,
            _ => null,
        };

    /// <summary>
    /// Resolves a C# keyword type (<c>string</c>, <c>int</c>, etc.) used as an
    /// expression — typically the receiver of a static call like
    /// <c>string.Concat(…)</c> or <c>decimal.Round(…)</c> — to the underlying
    /// BCL type name. The semantic model knows what the keyword aliases to;
    /// we surface that as an <see cref="IrTypeReference"/> so the bridge can
    /// apply BCL mappings or fall back to the literal name, carrying the
    /// reference's package origin so the collector imports the BCL export the
    /// keyword resolves to, not a project type of the same name (issue #477).
    /// </summary>
    private IrExpression ExtractPredefinedType(PredefinedTypeSyntax pred)
    {
        var typeSymbol = _semantic.GetTypeInfo(pred).Type;
        if (typeSymbol is not null)
            return TypeReferenceFromIdentifier(typeSymbol, typeSymbol.Name);
        // The semantic model failed to resolve the keyword — fall back to the
        // raw token text so downstream code at least sees something useful.
        return new IrTypeReference(pred.Keyword.ValueText);
    }

    // ── Member access / invocation ────────────────────────────────────────

    private IrExpression ExtractMemberAccess(QualifiedMemberSyntax member)
    {
        if (TryExtractDynamicMemberAccess(member) is { } dynamicMember)
            return dynamicMember;

        // `decimal.Zero` / `.One` / `.MinusOne` — no static counterpart in
        // decimal.js, so synthesize `new Decimal(N)` matching the legacy
        // BclMapper behavior. Similarly `decimal.Parse(s)` rewrites to
        // `new Decimal(s)`.
        var symbol = _semantic.GetSymbolInfo(member.Node).Symbol;
        ReportUnmodeledBclMember(member.Node, symbol as IPropertySymbol);

        if (symbol is IFieldSymbol { IsStatic: true } field)
        {
            var displayName = field.ContainingType?.ToDisplayString();
            if (displayName == "decimal")
            {
                var value = field.Name switch
                {
                    "Zero" => (object)0,
                    "One" => 1,
                    "MinusOne" => -1,
                    _ => null,
                };
                if (value is not null)
                    return new IrNewExpression(
                        new IrPrimitiveTypeRef(IrPrimitive.Decimal),
                        [new IrArgument(new IrLiteral(value, IrLiteralKind.Int32))]
                    );
            }
        }

        // Extension property read: `receiver.Prop` against a classic
        // `(this T)` extension property or a C# 14 `extension(T) { T Prop }`
        // block lowers to the module-level helper `prop$get(receiver)`.
        // Static extension property reads (`Type.Prop`) drop the receiver
        // — the helper has no parameter list at all.
        if (
            symbol is IPropertySymbol propSymbol
            && TryResolveExtensionPropertyLowering(propSymbol, member.Receiver) is { } propLowering
        )
        {
            var propArgs = propLowering.IsStatic
                ? Array.Empty<IrArgument>()
                : new[] { new IrArgument(Extract(member.Receiver)) };

            var propCall = BuildExtensionHelperCall(
                propLowering.HelperContainer,
                propLowering.HelperName,
                propLowering.EmittedName,
                propArgs,
                typeArguments: null
            );

            return propLowering.IsStatic
                ? StatingBlockTypeArguments(propCall, propSymbol)
                : propCall;
        }

        // A qualified name naming a type — `Outer.Inner` (receiver of
        // `Outer.Inner.Create()` or `Outer.Kind.A`) or a namespace-qualified
        // `Acme.Domain.Kind` — is a type reference, not a static member read. Lowering
        // it as a member access would camel-case the type segment (`Outer.inner`) and
        // keep namespace segments, which are not value bindings (`Acme.domain`).
        if (symbol is INamedTypeSymbol qualifiedType)
            return TypeReferenceTo(qualifiedType);

        if (TryExtractDictionaryCount(member, symbol) is { } dictionaryCount)
            return dictionaryCount;

        if (TryExtractSortedSetBound(member, symbol) is { } sortedSetBound)
            return sortedSetBound;

        if (TryExtractImmutableEmpty(symbol) is { } immutableEmpty)
            return immutableEmpty;

        var target = Extract(member.Receiver);
        var name = member.Name.Identifier.ValueText;

        if (TryExtractNullableValueMember(member, target) is { } nullableValueMember)
            return nullableValueMember;

        // Property-getter `[Emit]` template: a property whose getter (or the
        // property itself) carries `[Emit("…$0…")]` lowers its read to the
        // template with the receiver threaded as `$0` (e.g. `ISignal<T>.Value`
        // → `$0[0]()` → `count[0]()`). The invocation rewriter handles the
        // method/`Set` side; a getter read has no invocation syntax, so the
        // substitution is wired here. A coexisting `[Import]` on the member is
        // threaded as an external dependency so the helper module is imported.
        if (
            symbol is IPropertySymbol emitProp
            && GetPropertyEmitTemplate(emitProp) is { } propTemplate
        )
        {
            IReadOnlyList<IrExternalImport>? propExternalImports = null;
            if (SymbolHelper.GetImport(emitProp) is { } propImport)
                propExternalImports =
                [
                    new IrExternalImport(
                        propImport.Name,
                        propImport.From,
                        propImport.AsDefault,
                        propImport.Version
                    ),
                ];
            return new IrTemplateExpression(
                propTemplate,
                Receiver: null,
                [target],
                ExternalImports: propExternalImports
            );
        }

        // `[Inline]` fields and properties substitute their initializer
        // (or getter body) at every access site. When expansion
        // succeeds, the member access is replaced by the extracted
        // initializer expression; otherwise fall through to the normal
        // access path so diagnostics still surface at validation time.
        if (TryExpandInlineAccess(symbol) is { } inlined)
            return inlined;

        // PlainObject property fold: `new T(value).Prop` reduces to
        // `value` when `T` is `[PlainObject]` and `Prop` binds to that
        // constructor parameter. Inline method expansion can leave a
        // PlainObject literal in receiver position (e.g. the extension
        // receiver/parameter substitution) with an immediate field
        // access; folding keeps the lowered expression as compact as
        // the original source would have been.
        if (
            target
                is IrNewExpression
                {
                    IsPlainObject: true,
                    ParameterNames: { } parameterNames,
                    Arguments: { } newArgs,
                }
            && TryMatchPlainObjectMember(parameterNames, newArgs, name) is { } folded
        )
            return folded;

        var origin = BuildOrigin(_semantic.GetSymbolInfo(member.Node).Symbol);
        var receiverType = _semantic.GetTypeInfo(member.Receiver).Type;

        var targetType = receiverType is not null
            ? MapTypeWithReifiedScope(receiverType, member.Receiver)
            : null;

        var memberAccess = new IrMemberAccess(target, name, origin)
        {
            TargetType = targetType,
            IsStorageRead = IsStorageMember(symbol),
        };

        return WrapMethodGroupForDelegate(member.Node, symbol, memberAccess);
    }

    /// <summary>
    /// Method-group conversion to a delegate type. C# captures the
    /// instance receiver implicitly so any later invocation runs the
    /// body with the original <c>this</c>; JS does not — a bare
    /// <c>obj.method</c> reference loses its receiver as soon as it
    /// leaves the access expression. This wrapper normalizes the IR
    /// so the emitted TS preserves the C# semantics in two layers:
    /// <list type="bullet">
    ///   <item><c>delegateBind(receiver, method)</c> on every instance method
    ///   group assigned to a delegate slot. Static methods skip the bind
    ///   (no instance to capture). Type-qualified references
    ///   (<c>Class.StaticMember</c>) skip too.</item>
    ///   <item><c>bindReceiver(...)</c> trampoline added on top when
    ///   the delegate's first parameter carries <c>[This]</c>: the
    ///   trampoline rebinds JS <c>this</c> from the call-site
    ///   dispatcher into the method's first parameter, matching the
    ///   <c>[This]</c> lambda lowering.</item>
    /// </list>
    /// Plain identifier references (calls or non-delegate uses)
    /// fall through unchanged. The Dart target is opted out — Dart
    /// tear-offs auto-bind, so the JS-only runtime helpers would only get
    /// in the way.
    /// </summary>
    private IrExpression WrapMethodGroupForDelegate(
        ExpressionSyntax expression,
        ISymbol? symbol,
        IrExpression reference
    )
    {
        if ((symbol ?? NaturalTypeMethodOf(expression)) is not IMethodSymbol method)
            return reference;

        if (ReportAndLowerUnmodeledMethodGroup(expression, method) is { } unmodeled)
            return unmodeled;

        var dispatched = WithDispatchedFastPath(method, reference, expression);

        if (DelegateSignatureOf(expression) is not { } invoke)
            return dispatched;

        if (DelegateInvokeGroupValue(expression, method, invoke, reference) is { } invoked)
            return invoked;

        if (!_context.RunsDelegateOperations)
            return dispatched;

        if (IsExtensionOverReceiver(method))
            return ReportDelegateOperation(
                expression,
                "a method group over an extension method is not lowered; pass a lambda that calls it"
            );

        var hasThisDelegate = Invocation.InvocationLoweringHelpers.HasThisParameter(invoke);

        if (
            !hasThisDelegate
            && _context.ReifiedTypeAnalysis.ReifiedTypeArgumentsForCall(method, t =>
                MapTypeWithReifiedScope(t, expression)
            )
                is { } reifiedArgs
        )
        {
            return WrapReifiedMethodGroupForDelegate(dispatched, method, invoke, reifiedArgs);
        }

        var boundReference = ShouldBindInstanceReceiver(method, dispatched, out var instanceAccess)
            ? BuildBoundReference(instanceAccess)
            : dispatched;

        return hasThisDelegate
            ? new IrCallExpression(
                new IrIdentifier("bindReceiver"),
                [new IrArgument(boundReference)]
            )
            : boundReference;
    }

    /// <summary>
    /// The method of a method group converted to <c>System.Delegate</c>, which
    /// binds through its natural type and has no symbol of its own.
    /// </summary>
    private IMethodSymbol? NaturalTypeMethodOf(ExpressionSyntax expression) =>
        (_semantic.GetOperation(expression) as IMethodReferenceOperation)?.Method;

    /// <summary>
    /// The signature a method group converted at <paramref name="expression"/>
    /// takes: the delegate type's, or that of the delegate C# creates first
    /// where the target is <c>System.Delegate</c>
    /// (<c>Delegate.Combine(a.Run, b.Run)</c>); <c>null</c> where it is not
    /// converted to a delegate.
    /// </summary>
    private IMethodSymbol? DelegateSignatureOf(ExpressionSyntax expression)
    {
        var converted = _semantic.GetTypeInfo(expression).ConvertedType;

        var created = converted is INamedTypeSymbol { TypeKind: TypeKind.Delegate }
            ? converted
            : (_semantic.GetOperation(expression)?.Parent as IDelegateCreationOperation)?.Type;

        return (created as INamedTypeSymbol)?.DelegateInvokeMethod;
    }

    private static IrExpression WrapReifiedMethodGroupForDelegate(
        IrExpression target,
        IMethodSymbol method,
        IMethodSymbol invoke,
        IReadOnlyList<IrTypeRef> reifiedArgs
    )
    {
        var parameters = invoke
            .Parameters.Select(
                (p, i) =>
                    new IrParameter(
                        string.IsNullOrEmpty(p.Name) ? $"arg{i}" : p.Name,
                        new IrUnknownTypeRef(),
                        HasExplicitType: false
                    )
            )
            .ToList();

        var callArgs = parameters.Select(p => new IrArgument(new IrIdentifier(p.Name))).ToList();

        var typeArgs =
            method.TypeArguments.Length > 0
                ? reifiedArgs.Skip(reifiedArgs.Count - method.TypeArguments.Length).ToList()
                : null;

        if (
            ShouldBindInstanceReceiver(method, target, out var instanceAccess)
            && !IrEvaluationTraits.IsReusableReceiver(instanceAccess.Target)
        )
        {
            const string TempName = "__r";
            var tempRef = new IrIdentifier(TempName);
            var rebound = instanceAccess with { Target = tempRef };
            var innerCall = new IrCallExpression(rebound, callArgs)
            {
                ReifiedTypeArguments = reifiedArgs,
                ReifiedArgumentPosition = callArgs.Count,
            };
            IrStatement innerStmt = invoke.ReturnsVoid
                ? new IrExpressionStatement(innerCall)
                : new IrReturnStatement(innerCall);
            var innerLambda = new IrLambdaExpression(
                parameters,
                invoke.ReturnsVoid ? new IrPrimitiveTypeRef(IrPrimitive.Void) : null,
                [innerStmt]
            );
            var outerLambda = new IrLambdaExpression(
                [new IrParameter(TempName, new IrUnknownTypeRef(), HasExplicitType: false)],
                ReturnType: null,
                [new IrReturnStatement(innerLambda)]
            );
            return new IrCallExpression(outerLambda, [new IrArgument(instanceAccess.Target)]);
        }

        var directCall = new IrCallExpression(target, callArgs)
        {
            ReifiedTypeArguments = reifiedArgs,
            ReifiedArgumentPosition = callArgs.Count,
        };
        IrStatement stmt = invoke.ReturnsVoid
            ? new IrExpressionStatement(directCall)
            : new IrReturnStatement(directCall);

        return new IrLambdaExpression(
            parameters,
            invoke.ReturnsVoid ? new IrPrimitiveTypeRef(IrPrimitive.Void) : null,
            [stmt]
        );
    }

    private bool IsDartTarget => _target == Metano.Annotations.TargetLanguage.Dart;

    /// <summary>
    /// Returns the expression that should be passed to
    /// <c>.bind(...)</c> as the receiver. <c>base.Method</c> lowers
    /// to <c>super.method</c> in TypeScript, but <c>super</c> is not
    /// a value expression in JS/TS and cannot be a <c>.bind</c>
    /// argument. Substitute <c>this</c> in that position — the base
    /// method's body still runs against the current instance, which
    /// matches the C# semantics of <c>base</c>-qualified method
    /// groups (the dispatch is non-virtual but the receiver is
    /// still <c>this</c>). The substitution recurses through
    /// <see cref="IrMemberAccess"/> towers so a chain rooted in
    /// <c>base</c> (<c>base.Property.Method</c>) becomes
    /// <c>this.property.method.bind(this.property)</c> instead of
    /// the invalid <c>super.property</c>.
    /// </summary>
    private static IrExpression BindArgumentFor(IrExpression receiver) =>
        receiver switch
        {
            IrBaseExpression => new IrThisExpression(),
            IrMemberAccess access => access with { Target = BindArgumentFor(access.Target) },
            _ => receiver,
        };

    /// <summary>
    /// The bound reference of an instance method group:
    /// <c>delegateBind(obj, obj.method)</c>, a new function that equals another
    /// of the same receiver and method, so that delegate equality holds (FR-124). A receiver chain of
    /// pure IR shape (identifier, <c>this</c>, <c>base</c>, or a chain of
    /// <see cref="IrMemberAccess"/> nodes rooted at one of those, what
    /// <see cref="IrEvaluationTraits.IsReusableReceiver"/> accepts) is repeated.
    /// Any other receiver is captured by an IIFE arrow so it is evaluated once:
    /// <c>((__r) => delegateBind(__r, __r.method))(originalReceiver)</c>.
    /// </summary>
    private static IrExpression BuildBoundReference(IrMemberAccess instanceAccess)
    {
        var receiver = instanceAccess.Target;

        if (IrEvaluationTraits.IsReusableReceiver(receiver))
            return new IrRuntimeHelperCall(
                IrDelegateOperationNames.Bind,
                [BindArgumentFor(receiver), instanceAccess]
            );

        const string TempName = "__r";
        var tempRef = new IrIdentifier(TempName);
        var rebound = instanceAccess with { Target = tempRef };
        var lambda = new IrLambdaExpression(
            Parameters: [new IrParameter(TempName, new IrUnknownTypeRef(), HasExplicitType: false)],
            ReturnType: null,
            Body:
            [
                new IrReturnStatement(
                    new IrRuntimeHelperCall(IrDelegateOperationNames.Bind, [tempRef, rebound])
                ),
            ]
        );

        return new IrCallExpression(lambda, [new IrArgument(receiver)]);
    }

    /// <summary>
    /// The member access of a method-group reference that belongs to a
    /// dispatched group (spec 013 FR-018), carrying the resolved overload so
    /// a target renames the access to the claimed fast path and keeps the
    /// receiver binding. The reference itself for any other symbol —
    /// including every call that stays on the dispatcher (DECIDED-11,
    /// DECIDED-24).
    /// </summary>
    private IrExpression WithDispatchedFastPath(
        IMethodSymbol method,
        IrExpression reference,
        SyntaxNode node
    )
    {
        if (DispatchedMethodCalls.HasUnavailableDispatcher(method, _context))
            return ReportUnavailableOverloadDispatcher(node, method);

        if (reference is not IrMemberAccess access)
            return reference;

        var overloadRef = DispatchedMethodCalls.RefOf(method, _context);

        return overloadRef is null
            ? reference
            : access with
            {
                Overload = new IrSelectedOverload(overloadRef),
            };
    }

    private IrUnsupportedExpression ReportUnavailableOverloadDispatcher(
        SyntaxNode node,
        IMethodSymbol method
    ) =>
        ReportUnsupported(
            node,
            "UnavailableOverloadDispatcher",
            $"'{method.ToDisplayString()}' has no dispatcher and its fast-path name is unavailable; pin the overload name with [Name].",
            MetanoDiagnosticSeverity.Error
        );

    /// <summary>
    /// True when an instance method-group reference must be bound to its
    /// receiver. Static methods and type-qualified references skip the bind
    /// because there is no instance to capture; non-member-access shapes (bare
    /// identifiers from local functions, locals, parameters) also skip — there
    /// is nothing to bind onto.
    /// </summary>
    private static bool ShouldBindInstanceReceiver(
        IMethodSymbol method,
        IrExpression reference,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out IrMemberAccess? memberAccess
    )
    {
        memberAccess = null;

        if (method.IsStatic)
            return false;

        if (reference is not IrMemberAccess { Target: { } receiver } access)
            return false;

        if (receiver is IrTypeReference)
            return false;

        memberAccess = access;
        return true;
    }

    private static IrExpression? TryMatchPlainObjectMember(
        IReadOnlyList<string> parameterNames,
        IReadOnlyList<IrArgument> args,
        string memberName
    )
    {
        for (var i = 0; i < parameterNames.Count && i < args.Count; i++)
        {
            if (string.Equals(parameterNames[i], memberName, StringComparison.Ordinal))
                return args[i].Value;
        }
        return null;
    }

    /// <summary>
    /// Reads the raw <c>[Emit("…")]</c> template from a property read site.
    /// The attribute is matched on the property symbol first, then on its
    /// getter accessor, so a binding may place it on either. Returns
    /// <see langword="null"/> when no template is present.
    /// </summary>
    private static string? GetPropertyEmitTemplate(IPropertySymbol property)
    {
        return ReadEmitTemplate(property) ?? ReadEmitTemplate(property.GetMethod);

        static string? ReadEmitTemplate(ISymbol? symbol) =>
            symbol
                ?.GetAttributes()
                .FirstOrDefault(a => a.AttributeClass?.Name is "EmitAttribute" or "Emit")
                ?.ConstructorArguments.FirstOrDefault()
                .Value as string;
    }

    private IrExpression? TryExpandInlineAccess(ISymbol? symbol)
    {
        if (symbol is null || !SymbolHelper.IsInlineMember(symbol))
            return null;

        var cycleKey = InlineCycleKey(symbol);

        if (!_inlineExpanding.Add(cycleKey))
            return null;

        try
        {
            // A method symbol reaching this path is being used as a value
            // (delegate conversion, method-group reference, etc.) — never as
            // a direct invocation. Materialize the body as a lambda so the
            // call site has something to pass around.
            if (symbol is IMethodSymbol method)
                return TryMaterializeInlineMethodAsLambda(method);

            var initializer = TryFindInlineInitializer(symbol);
            if (initializer is null)
                return null;

            var semanticModel = SymbolHelper.TryGetSemanticModel(
                _semantic.Compilation,
                initializer.SyntaxTree
            );
            if (semanticModel is null)
                return null;

            // Reuse the declaring syntax tree's SemanticModel so
            // constant folding + symbol resolution inside the
            // initializer reflect the declaration site, not the call
            // site. For source ProjectReferences the syntax tree
            // belongs to the referenced CompilationReference, so look
            // there before giving up. The cycle-tracking set is shared
            // with the nested extractor so a transitive reference back
            // to the original member bails out instead of recursing.
            var extractor = new IrExpressionExtractor(
                semanticModel,
                _context,
                localNames: null,
                _inlineExpanding
            );

            return extractor.Extract(initializer);
        }
        finally
        {
            _inlineExpanding.Remove(cycleKey);
        }
    }

    private static ExpressionSyntax? TryFindInlineInitializer(ISymbol symbol)
    {
        foreach (var reference in symbol.DeclaringSyntaxReferences)
        {
            switch (reference.GetSyntax())
            {
                case VariableDeclaratorSyntax declarator
                    when declarator.Initializer?.Value is { } fieldInit:
                    return fieldInit;
                case PropertyDeclarationSyntax prop
                    when prop.ExpressionBody?.Expression is { } arrow:
                    return arrow;
                case PropertyDeclarationSyntax prop
                    when prop.AccessorList?.Accessors is { } accessors:
                    foreach (var accessor in accessors)
                    {
                        if (
                            accessor.IsKind(SyntaxKind.GetAccessorDeclaration)
                            && accessor.ExpressionBody?.Expression is { } body
                        )
                            return body;
                    }
                    break;
            }
        }
        return null;
    }

    private IrExpression ExtractInvocationUnannotatedCore(InvocationExpressionSyntax inv)
    {
        if (TryExtractConstantInvocation(inv) is { } constant)
            return constant;

        if (TryExtractDynamicInvocation(inv) is { } dynamicCall)
            return dynamicCall;

        var symbol = _semantic.GetSymbolInfo(inv).Symbol as IMethodSymbol;
        ReportTupleValueLookup(inv, symbol);
        ReportUnmodeledBclCall(inv, symbol);

        if (TryExtractSequenceConfiguration(inv, symbol) is { } sequence)
            return sequence;

        if (TryExtractGetType(inv, symbol) is { } getType)
            return getType;

        if (TryExtractDefaultEquals(inv, symbol) is { } defaultEquals)
            return defaultEquals;

        // `Nullable<T>.GetValueOrDefault` lives with the other `Nullable<T>`
        // members rather than in `IntrinsicBclLoweringTable`: a side-effecting
        // default must be bound once (`BindOnce`), which the table's
        // `InvocationLoweringHelpers` facade does not expose.
        if (TryExtractNullableGetValueOrDefault(inv, symbol) is { } valueOrDefault)
            return valueOrDefault;

        if (TryExtractSynthesizedMemberCall(inv, symbol) is { } synthesizedMemberCall)
            return synthesizedMemberCall;

        if (TryExtractBaseOverloadCall(inv, symbol) is { } baseOverloadCall)
            return baseOverloadCall;

        if (TryExtractBaseObjectMemberCall(inv, symbol) is { } baseObjectMemberCall)
            return baseObjectMemberCall;

        if (TryExtractDefaultTextInvocation(inv, symbol) is { } defaultText)
            return defaultText;

        if (TryExtractDelegateCombineOrRemoveCall(inv, symbol) is { } delegateCall)
            return delegateCall;

        if (TryExtractDelegateEqualsCall(inv, symbol) is { } delegateEquals)
            return delegateEquals;

        if (TryExtractDirectOverloadCall(inv, symbol) is { } directOverloadCall)
            return directOverloadCall;

        if (symbol is not null && DispatchedMethodCalls.HasUnavailableDispatcher(symbol, _context))
            return ReportUnavailableOverloadDispatcher(inv, symbol);

        // LINQ chain detection (#20 pipe lowering). When this invocation
        // is the OUTERMOST stage of a System.Linq.Enumerable / Queryable
        // call chain whose every step has a pipe-runtime counterpart,
        // fold the entire chain into a single IrLinqChain — the bridge
        // emits one `linq(source, op1(...), op2(...), opN(...))` call.
        // Inner stages are walked here via syntax (not via Extract
        // recursion) so the legacy fluent emission path stays clean.
        if (TryExtractLinqChain(inv, symbol) is { } linqChain)
            return linqChain;

        // Non-LINQ invocation with an explicit [Queryable] / Expression<Func<…>>
        // signal on a lambda argument (#218). The walker runs purely for
        // MS0024 reporting — the resulting meta is discarded because the
        // surrounding IR shape has no slot for it yet. LINQ chains never
        // reach here (the check above returned early), and inner LINQ
        // stages are consumed structurally by BuildLinqChain, so this
        // path cannot double-report a lambda the chain walker already
        // covered.
        ReportQueryableDiagnosticsForExplicitOptIn(inv, symbol);

        // Chain dispatch (#221 — invocation rewriter extraction).
        // Order is fixed by the array initialiser in the ctor; each
        // rewriter returns non-null only when its symbol-shape gate
        // matches.
        var invocationContext = new Invocation.InvocationRewriteContext(
            inv,
            symbol,
            _semantic,
            Extract,
            ExtractArgument,
            normalized => ReportedSourceOrderOf(_semantic.GetOperation(inv), normalized),
            (written, callee) =>
                WithCallerArgumentExpressions(_semantic.GetOperation(inv), written, callee)
        );

        foreach (var rewriter in _invocationRewriters)
        {
            if (rewriter.Rewrite(invocationContext) is { } rewritten)
                return rewritten;
        }

        var target = ExtractExplicitInvokeDelegate(inv, symbol) ?? Extract(inv.Expression);
        var args = inv.ArgumentList.Arguments.Select(ExtractArgument).ToList();
        ApplyParamsSpread(args, symbol, inv.ArgumentList.Arguments);
        IReadOnlyList<IrTypeRef>? typeArguments = null;
        if (symbol is { TypeArguments.Length: > 0 })
            typeArguments = symbol
                .TypeArguments.Select(t => IrTypeRefMapper.Map(t, _originResolver, _target))
                .ToList();

        // Direct invocation of a `[This]`-bearing delegate from C#:
        // `listener(button, "click")` lowers to
        // `listener.call(button, "click")` so the JS dispatch sets
        // `this` to the first argument before the runtime trampoline
        // (bindReceiver) forwards it back. Without `.call`, the
        // delegate fires with `this === undefined` and the body's
        // receiver parameter receives whatever the caller passed in
        // a normal positional slot, which the runtime helper
        // expects to be `this`.
        //
        // An explicit `handler.Invoke(receiver, …)` binds to the same
        // synthetic `Invoke`, which has no runtime counterpart, so the
        // `.call` goes on the delegate itself (`handler.call(receiver, …)`),
        // never on a `.invoke` member (#362).
        if (
            symbol is { MethodKind: MethodKind.DelegateInvoke }
            && Invocation.InvocationLoweringHelpers.HasThisParameter(symbol)
            && args.Count > 0
            && IsSafeForCallRewrite(inv)
        )
            return ThisDelegateCall(inv, symbol, target, args);

        if (symbol is not null && SymbolHelper.HasObjectArgs(symbol))
        {
            args = TryWrapObjectArgsViaOperation(inv, symbol)
                ?? WrapInObjectArgsFromArgs(args, symbol);
        }
        else
        {
            args = WithCallerArgumentExpressions(
                _semantic.GetOperation(inv),
                InParameterOrder(args, symbol),
                symbol
            );
        }

        var evaluationOrder = ReportedSourceOrderOf(_semantic.GetOperation(inv), args);

        if (AppendsOmittedParamsValue(symbol))
            (args, evaluationOrder) = WithOmittedParamsCollection(inv, args, evaluationOrder);

        var reifiedCallArgs = symbol is not null
            ? _context.ReifiedTypeAnalysis.ReifiedTypeArgumentsForCall(symbol, t =>
                MapTypeWithReifiedScope(t, inv)
            )
            : null;
        var reifiedPosition =
            reifiedCallArgs is { Count: > 0 } && symbol is not null
                ? _context.ReifiedTypeAnalysis.ReifiedParametersOf(symbol)[0].Position
                : 0;

        return new IrCallExpression(target, args, typeArguments, BuildOrigin(symbol))
        {
            EvaluationOrder = evaluationOrder,
            InvokesDelegate = symbol is { MethodKind: MethodKind.DelegateInvoke },
            HasExplicitTypeArguments = WritesTypeArguments(inv),
            ReifiedTypeArguments = reifiedCallArgs,
            ReifiedArgumentPosition = reifiedPosition,
            ExpandedParamsIndex = ExpandedParamsIndexOf(symbol, args),
        };
    }

    /// <summary>
    /// Whether the invoked name carries a type argument list in the source
    /// (<c>M&lt;T&gt;(…)</c>, <c>x.M&lt;T&gt;(…)</c>, <c>x?.M&lt;T&gt;(…)</c>).
    /// </summary>
    private static bool WritesTypeArguments(InvocationExpressionSyntax inv) =>
        inv.Expression switch
        {
            GenericNameSyntax => true,
            MemberAccessExpressionSyntax { Name: GenericNameSyntax } => true,
            MemberBindingExpressionSyntax { Name: GenericNameSyntax } => true,
            _ => false,
        };

    /// <summary>
    /// <paramref name="args"/> with the <c>[CallerArgumentExpression]</c> texts
    /// C# supplies for the parameters the call omits
    /// (<c>ArgumentNullException.ThrowIfNull(name)</c> passes <c>"name"</c> as
    /// <c>paramName</c>), read from Roslyn's bound <paramref name="operation"/>.
    /// A positional call gains its omitted trailing parameters up to the last
    /// capturing one, each other omitted parameter with the default the call
    /// site sees (<see cref="OmittedDefault"/>); a named or reordered call,
    /// already one argument per parameter (<see cref="InParameterOrder"/>), has
    /// the capturing defaults replaced. An argument the call writes wins.
    /// Extension calls bind by parameter name, so the receiver's slot does not
    /// shift them.
    /// </summary>
    private List<IrArgument> WithCallerArgumentExpressions(
        IOperation? operation,
        IEnumerable<IrArgument> args,
        IMethodSymbol? method
    )
    {
        var bound = args.ToList();
        var parameters = method?.Parameters ?? [];
        var lastCapturing = parameters.ToList().FindLastIndex(CapturesCallerArgumentExpression);

        if (lastCapturing < 0 || FillReachesParams(parameters, bound.Count, lastCapturing))
            return bound;

        if (BoundArgumentsOf(operation) is not { } boundArguments)
            return bound;

        var supplied = boundArguments
            .Where(argument =>
                argument is { ArgumentKind: ArgumentKind.DefaultValue, Parameter: not null }
            )
            .ToDictionary(argument => argument.Parameter!.Name, argument => argument.Value);

        var filled = parameters
            .Take(lastCapturing + 1)
            .Select(
                (parameter, index) =>
                    CallerTextOf(parameter, supplied)
                    ?? bound.ElementAtOrDefault(index)
                    ?? OmittedDefault(method!, parameter)
            );

        return [.. filled, .. bound.Skip(lastCapturing + 1)];
    }

    /// <summary>
    /// The arguments of a <c>: this(...)</c> delegation: the
    /// <see cref="ExtractInitializerArguments">initializer arguments</see>
    /// plus, for each <c>[CallerArgumentExpression]</c> parameter of the
    /// chained constructor the call omits, its caller text as an argument
    /// named after the parameter (the chain binds the target's parameters
    /// itself, named ones by name, FR-052). A <c>params</c> span or collection of
    /// the chained constructor is built here (<see cref="BuildParamsValue"/>); a
    /// <c>params</c> array keeps its elements one by one for the chain
    /// (<see cref="ExpandedParamsArgumentsOf"/>).
    /// </summary>
    internal List<IrArgument> ExtractChainArguments(ConstructorInitializerSyntax thisCall)
    {
        var args = WithChainedParamsArray(
            ExtractInitializerArguments(thisCall.ArgumentList, ChainTargetBuildingParams(thisCall)),
            thisCall
        );

        var boundArguments = BoundArgumentsOf(_semantic.GetOperation(thisCall)) ?? [];

        var callerTexts = boundArguments
            .Where(argument =>
                argument is { ArgumentKind: ArgumentKind.DefaultValue, Parameter: { } parameter }
                && CapturesCallerArgumentExpression(parameter)
                && argument.Value.ConstantValue is { HasValue: true, Value: string }
            )
            .Select(argument => new IrArgument(
                new IrLiteral(argument.Value.ConstantValue.Value, IrLiteralKind.String),
                argument.Parameter!.Name
            ));

        return [.. args, .. callerTexts];
    }

    /// <summary>
    /// The constructor a <c>: this(...)</c> chain calls when the call site builds
    /// its <c>params</c> value (<see cref="BuildsParamsAtCallSite"/>); <c>null</c>
    /// otherwise.
    /// </summary>
    private IMethodSymbol? ChainTargetBuildingParams(ConstructorInitializerSyntax thisCall) =>
        _semantic.GetSymbolInfo(thisCall).Symbol is IMethodSymbol target
        && BuildsParamsAtCallSite(target)
            ? target
            : null;

    /// <summary>
    /// Whether filling the omitted parameters up to the last capturing one
    /// (<paramref name="lastCapturing"/>) would fill a <c>params</c> one, whose
    /// expanded arguments have no single slot.
    /// </summary>
    private static bool FillReachesParams(
        IReadOnlyList<IParameterSymbol> parameters,
        int boundCount,
        int lastCapturing
    ) => parameters.Take(lastCapturing + 1).Skip(boundCount).Any(p => p.IsParams);

    /// <summary>
    /// An omitted <paramref name="parameter"/> before a filled caller
    /// expression. A transpiled callee that applies its own declaration's
    /// default receives it marked <see cref="IrArgument.IsOmittedDefault"/>, so
    /// a target can pass "no value" (TypeScript's <c>undefined</c>); any other
    /// callee (an <c>[Import]</c>, <c>[External]</c> or <c>[Emit]</c> one, a
    /// delegate, a virtual, abstract or interface
    /// member whose runtime implementation may declare another default) gets
    /// the default the call site sees, the one <paramref name="method"/>
    /// declares, as C# passes it.
    /// </summary>
    private IrArgument OmittedDefault(IMethodSymbol method, IParameterSymbol parameter) =>
        new(
            BuildDefaultArgument(parameter),
            IsOmittedDefault: parameter.HasExplicitDefaultValue && AppliesItsOwnDefaults(method)
        );

    private bool AppliesItsOwnDefaults(IMethodSymbol method) =>
        IsStaticallyDispatched(method) && HasTranspiledDeclaration(method);

    /// <summary>
    /// Whether the call runs <paramref name="method"/>'s own body: an ordinary
    /// method, extension or constructor that no override or interface
    /// implementation can replace with a body declaring other defaults.
    /// </summary>
    private static bool IsStaticallyDispatched(IMethodSymbol method) =>
        method
            is {
                MethodKind: MethodKind.Ordinary
                    or MethodKind.ReducedExtension
                    or MethodKind.Constructor,
                IsVirtual: false,
                IsAbstract: false,
                IsOverride: false,
                ContainingType.TypeKind: not TypeKind.Interface,
            };

    /// <summary>
    /// Whether the target emits <paramref name="method"/>'s declaration, with
    /// its C# defaults: a transpiled type's member that no <c>[Emit]</c>
    /// template replaces and no <c>[Import]</c> or <c>[External]</c> binding
    /// (on the member or its type) provides from elsewhere.
    /// </summary>
    private bool HasTranspiledDeclaration(IMethodSymbol method) =>
        IrTypeRefMapper.IsTranspilableType(method.ContainingType, _target)
        && !SymbolHelper.HasEmit(method)
        && !SymbolHelper.HasImport(method)
        && !SymbolHelper.HasExternal(method)
        && !SymbolHelper.HasImport(method.ContainingType)
        && !method.ContainingType.IsAmbient();

    private static IReadOnlyList<IArgumentOperation>? BoundArgumentsOf(IOperation? operation) =>
        operation switch
        {
            IInvocationOperation invocation => invocation.Arguments,
            IObjectCreationOperation creation => creation.Arguments,
            _ => null,
        };

    /// <summary>
    /// The caller text C# supplied for <paramref name="parameter"/>, when it
    /// captures one and the call omitted it.
    /// </summary>
    private static IrArgument? CallerTextOf(
        IParameterSymbol parameter,
        IReadOnlyDictionary<string, IOperation> supplied
    ) =>
        CapturesCallerArgumentExpression(parameter)
        && supplied.GetValueOrDefault(parameter.Name)?.ConstantValue
            is { HasValue: true, Value: string text }
            ? new IrArgument(new IrLiteral(text, IrLiteralKind.String))
            : null;

    private static bool CapturesCallerArgumentExpression(IParameterSymbol parameter) =>
        parameter
            .GetAttributes()
            .Any(attribute =>
                attribute.AttributeClass?.ToDisplayString() == CallerArgumentExpressionAttribute
            );

    /// <summary>
    /// A <c>base.M(...)</c> call Roslyn resolved into a dispatched method
    /// group (spec 013 FR-018): bound to its overload, so a target calls the
    /// overload's fast path (<c>super.addX(x)</c>). The base dispatcher
    /// branches through <c>this.addX</c>, which an override of the calling
    /// type would reach again. <c>null</c> for any other call.
    /// </summary>
    private IrCallExpression? TryExtractBaseOverloadCall(
        InvocationExpressionSyntax inv,
        IMethodSymbol? symbol
    )
    {
        if (symbol is null)
            return null;

        if (!IsBaseMemberCall(inv) || !IsDispatchedOnEmittedBase(symbol))
            return null;

        var bound = ExtractBoundCall(
            _semantic.GetOperation(inv),
            MethodOverloadGroups.RefOf(symbol, _context.GroupingPolicy)
        );

        if (bound is null)
            return null;

        var reifiedCallArgs = _context.ReifiedTypeAnalysis.ReifiedTypeArgumentsForCall(symbol, t =>
            MapTypeWithReifiedScope(t, inv)
        );
        var reifiedPosition = reifiedCallArgs is { Count: > 0 }
            ? _context.ReifiedTypeAnalysis.ReifiedParametersOf(symbol)[0].Position
            : 0;

        return new IrCallExpression(
            Extract(inv.Expression),
            bound.Arguments,
            MethodTypeArgumentsOf(symbol),
            BuildOrigin(symbol)
        )
        {
            Overload = MarkSynthesized(bound.Overload, symbol),
            HasExplicitTypeArguments = WritesTypeArguments(inv),
            ReifiedTypeArguments = reifiedCallArgs,
            ReifiedArgumentPosition = reifiedPosition,
            ExpandedParamsIndex = bound.ExpandedParamsIndex,
        };
    }

    private static bool IsBaseMemberCall(InvocationExpressionSyntax inv) =>
        inv.Expression is MemberAccessExpressionSyntax { Expression: BaseExpressionSyntax };

    /// <summary>
    /// A <c>base.M(...)</c> whose member no emitted base class declares (#506):
    /// bound to <c>object</c>'s <c>Equals</c> / <c>GetHashCode</c> /
    /// <c>ToString</c>, or to the same member of a base the toolchain does not
    /// emit. The IR carries <c>object</c>'s default semantics and the target's
    /// <c>super</c> never names them. <c>null</c> for any other call: an
    /// emitted base declaring the member keeps the ordinary <c>base</c> call
    /// (the target's <c>super.<member></c>), and a struct stays untouched —
    /// its base members bind to <c>System.ValueType</c>, whose field-based
    /// value semantics the object defaults do not model.
    /// </summary>
    private IrExpression? TryExtractBaseObjectMemberCall(
        InvocationExpressionSyntax inv,
        IMethodSymbol? symbol
    )
    {
        if (!IsBaseMemberCall(inv) || symbol is null || !IsObjectDefaultMember(symbol))
            return null;

        // The <c>base.ToString()</c> default prints the enclosing type, read
        // from the member the call sits in.
        if (
            _semantic.GetEnclosingSymbol(inv.SpanStart)?.ContainingType
            is not { TypeKind: TypeKind.Class } enclosing
        )
            return null;

        return new IrBaseObjectMemberCall(
            ObjectMemberOf(symbol.Name),
            ClrTypeName.Of(enclosing),
            inv.ArgumentList.Arguments.Select(ExtractArgument).ToList()
        );
    }

    /// <summary>
    /// The bound member is one of <c>object</c>'s three defaults, either on
    /// <c>System.Object</c> itself or redeclared with its shape by a base the
    /// toolchain does not emit (<c>Equals(object?)</c>'s single
    /// <c>object</c>-typed parameter, parameterless <c>GetHashCode()</c> and
    /// <c>ToString()</c>).
    /// </summary>
    private bool IsObjectDefaultMember(IMethodSymbol symbol) =>
        symbol is { IsStatic: false }
        && (
            symbol.ContainingType.SpecialType == SpecialType.System_Object
            || !EmittedTypes.IsEmittedBase(symbol.ContainingType, _target)
        )
        && symbol.Name switch
        {
            nameof(object.Equals) => symbol.Parameters is [{ Type: { } parameterType }]
                && parameterType.OriginalDefinition.SpecialType == SpecialType.System_Object,
            nameof(object.GetHashCode) => symbol.Parameters.Length == 0,
            nameof(object.ToString) => symbol.Parameters.Length == 0
                && symbol.ReturnType.OriginalDefinition.SpecialType == SpecialType.System_String,
            _ => false,
        };

    private static IrObjectMember ObjectMemberOf(string memberName) =>
        memberName switch
        {
            nameof(object.Equals) => IrObjectMember.Equals,
            nameof(object.GetHashCode) => IrObjectMember.GetHashCode,
            _ => IrObjectMember.ToString,
        };

    /// <summary>
    /// A call Roslyn resolved into a dispatched method group of a type whose
    /// claims the target can read (spec 013 FR-018): bound to its overload,
    /// so a target calls the claimed fast path with Roslyn's bound arguments
    /// — an omitted optional parameter passes the static overload's default
    /// explicitly (DECIDED-32), an expanded <c>params</c> call its elements
    /// and a normal-form one the spread array (DECIDED-21), and a generic
    /// call keeps its type arguments. <c>null</c> for any call that keeps
    /// the dispatcher (DECIDED-11, DECIDED-24).
    /// </summary>
    private IrCallExpression? TryExtractDirectOverloadCall(
        InvocationExpressionSyntax inv,
        IMethodSymbol? symbol
    )
    {
        if (symbol is null or { MethodKind: MethodKind.ReducedExtension })
            return null;

        var overloadRef = DispatchedMethodCalls.RefOf(symbol, _context);

        if (overloadRef is null)
            return null;

        var bound = ExtractBoundCall(_semantic.GetOperation(inv), overloadRef);

        if (bound is null)
            return null;

        var (reifiedCallArgs, reifiedPosition) = ReifiedCallArgumentsOf(symbol, inv);

        return new IrCallExpression(
            Extract(inv.Expression),
            bound.Arguments,
            MethodTypeArgumentsOf(symbol),
            BuildOrigin(symbol)
        )
        {
            Overload = MarkSynthesized(bound.Overload, symbol),
            HasExplicitTypeArguments = WritesTypeArguments(inv),
            ReifiedTypeArguments = reifiedCallArgs,
            ReifiedArgumentPosition = reifiedPosition,
            ExpandedParamsIndex = bound.ExpandedParamsIndex,
        };
    }

    /// <summary>
    /// The type arguments <paramref name="inv"/> binds to the hidden reified
    /// parameters of <paramref name="callee"/>, and the position those
    /// parameters take in its declared parameter list; none, at position 0,
    /// for a callee that reifies nothing.
    /// </summary>
    private (IReadOnlyList<IrTypeRef>? Arguments, int Position) ReifiedCallArgumentsOf(
        IMethodSymbol callee,
        InvocationExpressionSyntax inv
    )
    {
        var arguments = _context.ReifiedTypeAnalysis.ReifiedTypeArgumentsForCall(callee, t =>
            MapTypeWithReifiedScope(t, inv)
        );

        var position = arguments is { Count: > 0 }
            ? _context.ReifiedTypeAnalysis.ReifiedParametersOf(callee)[0].Position
            : 0;

        return (arguments, position);
    }

    private bool IsDispatchedOnEmittedBase(IMethodSymbol symbol) =>
        EmittedTypes.IsEmittedBase(symbol.ContainingType, _target)
        && MethodOverloadGroups.GroupOf(symbol.OriginalDefinition, _context.GroupingPolicy)
            is { IsDispatched: true };

    private IReadOnlyList<IrTypeRef>? MethodTypeArgumentsOf(IMethodSymbol symbol) =>
        symbol.TypeArguments.Length > 0
            ? symbol
                .TypeArguments.Select(t => IrTypeRefMapper.Map(t, _originResolver, _target))
                .ToList()
            : null;

    /// <summary>
    /// Builds the <c>[ObjectArgs]</c> object-literal payload from the
    /// Roslyn-bound <see cref="IInvocationOperation"/>. The operation
    /// already pairs every source argument (positional, named, mixed,
    /// <c>params</c>-expanded) with its declaring parameter, so the
    /// expansion sees:
    /// <list type="bullet">
    ///   <item><c>params T[]</c> trailing args folded into a synthesized
    ///   <c>IArrayCreationOperation</c> — we pluck its elements and emit
    ///   one <see cref="IrArrayLiteral"/>.</item>
    ///   <item>Default-filled slots (<c>ArgumentKind.DefaultValue</c>)
    ///   skipped so the emitted object literal stays minimal.</item>
    ///   <item>Explicit values whose literal matches the parameter's
    ///   default — same elision rule as the legacy path.</item>
    /// </list>
    /// Returns <c>null</c> when the operation isn't available; the
    /// caller falls back to the args-only path.
    /// </summary>
    private List<IrArgument>? TryWrapObjectArgsViaOperation(
        InvocationExpressionSyntax inv,
        IMethodSymbol symbol
    )
    {
        if (_semantic.GetOperation(inv) is not IInvocationOperation op)
            return null;

        return new List<IrArgument>
        {
            new(new IrObjectLiteral(ObjectArgsPropertiesFromOperation(op.Arguments))),
        };
    }

    /// <summary>
    /// The <c>[ObjectArgs]</c> properties of a call or construction, one per
    /// argument Roslyn bound, in the order the source evaluates them (a named
    /// argument keeps its written position). A <c>params</c> expansion folds into
    /// one array literal, default-filled slots and explicit values equal to the
    /// parameter's default are skipped.
    /// </summary>
    private List<(string Name, IrExpression Value)> ObjectArgsPropertiesFromOperation(
        ImmutableArray<IArgumentOperation> arguments
    )
    {
        var properties = new List<(string Name, IrExpression Value)>();

        foreach (var arg in arguments)
        {
            if (arg.Parameter is null)
                continue;

            if (arg.ArgumentKind == ArgumentKind.DefaultValue)
                continue;

            if (ObjectArgsArgumentValueOf(arg) is not { } value)
                continue;

            if (
                arg.Parameter.HasExplicitDefaultValue
                && value is IrLiteral lit
                && IsLiteralEqualToDefault(lit, arg.Parameter.ExplicitDefaultValue)
            )
                continue;

            properties.Add((arg.Parameter.Name, value));
        }

        return properties;
    }

    /// <summary>
    /// The <c>[ObjectArgs]</c> property value of one bound argument, or <c>null</c>
    /// to omit the property: a <c>params</c> array expansion folds into one array
    /// literal (none for an empty expansion); a <c>params</c> span or collection
    /// (<see cref="ArgumentKind.ParamCollection"/>) is the value the call site builds,
    /// a required property the empty value included (spec 011 FR-059); and an
    /// argument the source writes follows <see cref="ObjectArgsValueOf"/>.
    /// </summary>
    private IrExpression? ObjectArgsArgumentValueOf(IArgumentOperation argument) =>
        argument switch
        {
            { ArgumentKind: ArgumentKind.ParamArray, Value: IArrayCreationOperation array } =>
                ObjectArgsExpansionOf(array),
            { ArgumentKind: ArgumentKind.ParamCollection }
                when ParamsCollectionElementsOf(argument) is not null => ExpandedParamsCollectionOf(
                argument
            ).Value,
            { Value.Syntax: ExpressionSyntax syntax } => ObjectArgsValueOf(argument, syntax),
            _ => null,
        };

    private IrArrayLiteral? ObjectArgsExpansionOf(IArrayCreationOperation array)
    {
        var elements = array.Initializer?.ElementValues ?? default;

        if (elements.IsDefaultOrEmpty)
            return null;

        return new IrArrayLiteral([
            .. elements.Select(element =>
                element.Syntax is ExpressionSyntax syntax
                    ? Extract(syntax)
                    : new IrUnsupportedExpression(element.Kind.ToString())
            ),
        ]);
    }

    private List<IrArgument> WrapInObjectArgsFromArgs(
        IReadOnlyList<IrArgument> args,
        IMethodSymbol symbol
    )
    {
        var normalized = args.Any(a => a.Name is not null) ? NormalizeForArgs(args, symbol) : args;
        return WrapInObjectArgs(normalized, symbol);
    }

    private IReadOnlyList<IrArgument> NormalizeForArgs(
        IReadOnlyList<IrArgument> args,
        IMethodSymbol symbol
    )
    {
        var byName = args.Where(a => a.Name is not null).ToDictionary(a => a.Name!, a => a);
        var positional = args.TakeWhile(a => a.Name is null).ToList();
        var result = new List<IrArgument>(symbol.Parameters.Length);
        for (var i = 0; i < symbol.Parameters.Length; i++)
        {
            if (i < positional.Count)
            {
                result.Add(positional[i]);
                continue;
            }
            var p = symbol.Parameters[i];
            if (byName.TryGetValue(p.Name, out var named))
            {
                result.Add(named);
                continue;
            }
            result.Add(new IrArgument(BuildDefaultArgument(p)));
        }
        return result;
    }

    /// <summary>
    /// Collapses an ordered argument list into a single
    /// <see cref="IrObjectLiteral"/> whose property names come from
    /// the resolved method's parameter names. Argument slots whose
    /// value matches the parameter's explicit default literal are
    /// dropped so the emitted object literal stays minimal.
    /// </summary>
    private static List<IrArgument> WrapInObjectArgs(
        IReadOnlyList<IrArgument> orderedArgs,
        IMethodSymbol symbol
    ) =>
        new()
        {
            new IrArgument(new IrObjectLiteral(BuildObjectArgsProperties(symbol, orderedArgs))),
        };

    private static bool IsLiteralEqualToDefault(IrLiteral literal, object? defaultValue)
    {
        if (literal.Value is null)
            return defaultValue is null;
        if (defaultValue is null)
            return false;
        return literal.Value.Equals(defaultValue);
    }

    /// <summary>
    /// Guards the direct-invocation <c>.call(...)</c> rewrite against
    /// receiver expressions whose precedence does not survive the
    /// property-access wrap. <c>(a ?? b)(args)</c> /
    /// <c>(cond ? a : b)(args)</c> would print as
    /// <c>a ?? b.call(args)</c> / <c>cond ? a : b.call(args)</c>
    /// without an extra paren, changing the parse. Until the IR
    /// gains a parenthesizing wrapper, the rewrite skips these
    /// shapes and falls back to the plain call (the runtime
    /// `bindReceiver` trampoline still receives `this === undefined`,
    /// matching the legacy behavior — a smaller, documented gap).
    /// </summary>
    private static bool IsSafeForCallRewrite(InvocationExpressionSyntax inv)
    {
        var target = inv.Expression;
        while (target is ParenthesizedExpressionSyntax paren)
            target = paren.Expression;
        return target
            is not (
                ConditionalExpressionSyntax
                or BinaryExpressionSyntax
                or AssignmentExpressionSyntax
                or AwaitExpressionSyntax
            );
    }

    /// <summary>
    /// The delegate expression of an explicit <c>handler.Invoke(…)</c> /
    /// <c>handler?.Invoke(…)</c> call on a <c>[This]</c> delegate, or
    /// <c>null</c> for any other call (implicit <c>handler(…)</c>,
    /// <c>holder.Get(…)</c> on a delegate-typed member), whose own target
    /// already is the delegate.
    /// </summary>
    private IrExpression? ExtractExplicitInvokeDelegate(
        InvocationExpressionSyntax inv,
        IMethodSymbol? invoke
    ) =>
        invoke is not null
        && Invocation.InvocationLoweringHelpers.HasThisParameter(invoke)
        && QualifiedMemberSyntax.From(inv.Expression) is { } member
        && Invocation.InvocationLoweringHelpers.IsExplicitDelegateInvoke(
            invoke,
            member.Node,
            _semantic
        )
            ? Extract(member.Receiver)
            : null;

    private static bool IsPrimitiveBackedBrandedValueRead(ISymbol symbol) =>
        SymbolHelper.IsBrandedValueMember(symbol)
        && SymbolHelper.IsPrimitiveBackedBranded(symbol.ContainingType);

    private IrMemberOrigin? BuildOrigin(ISymbol? symbol)
    {
        if (symbol?.ContainingType is null)
            return null;
        var declaringTypeName = symbol.ContainingType.GetStableFullName();
        // Flag enum members so backends can preserve the source-casing —
        // TypeScript enums (numeric or string-backed) expose members with
        // their original PascalCase, while ordinary static members get the
        // target's normal member-casing policy.
        var isEnumMember =
            symbol.ContainingType.TypeKind == TypeKind.Enum && symbol is IFieldSymbol;
        var isStringEnumMember = isEnumMember && SymbolHelper.HasStringEnum(symbol.ContainingType);
        var isBrandedMethod =
            symbol is IMethodSymbol && SymbolHelper.HasBranded(symbol.ContainingType);
        // Reading the wrapped value of a primitive-backed `[Branded]` receiver
        // (`id.Value`) is the identity at runtime — the brand IS the primitive
        // (ADR-0005). A wrapper over anything else falls back to a class, so
        // its `.value` read must stay.
        var isBrandedValueMember = IsPrimitiveBackedBrandedValueRead(symbol);
        var isPlainObjectInstanceMethod =
            symbol is IMethodSymbol { IsStatic: false, MethodKind: MethodKind.Ordinary }
            && SymbolHelper.HasPlainObject(symbol.ContainingType);
        // `[Name("x")]` (target-aware) is resolved once here so backends
        // consult the emitted name instead of re-scanning attributes.
        var emittedName = symbol is IMethodSymbol method
            ? OverloadEmittedName.NameOverrideOf(method, _context.GroupingPolicy)
            : SymbolHelper.GetNameOverride(symbol, _target);
        // Ambient declaring types ([External] or nested in [External]) are
        // provided by the host and never emitted by Metano, so call sites
        // suppress explicit generic type arguments whose signatures the
        // toolchain does not control (WrittenTypeArguments).
        var isDeclaringTypeExternal = symbol.ContainingType.IsAmbient();
        // `[ExportedAsModule]` flattens like `[NoContainer]` at call sites (#286).
        var isDeclaringTypeNoContainer = symbol.ContainingType.IsContainerless();

        var isDeclaringTypeExtensionContainer = IsStaticMemberOfExtensionContainer(symbol);

        // `[JsCallable]` interface `Invoke(…)` call → the receiver IS the JS
        // function, so the call lowers to `recv(args)`. A `[JsTuple]`
        // positional member or C# tuple element read carries its position,
        // which each backend reads its own way. Both reuse the member
        // origin dispatch channel so the backends can branch without
        // re-reading the Roslyn symbol.
        var isJsCallableInvoke =
            symbol is IMethodSymbol invokeMethod && SymbolHelper.IsJsCallableInvoke(invokeMethod);
        var tupleElement = SymbolHelper.GetPositionalTupleElement(symbol);

        return new IrMemberOrigin(
            declaringTypeName,
            symbol.Name,
            symbol.IsStatic,
            isEnumMember,
            isBrandedMethod,
            EmittedName: emittedName,
            IsPlainObjectInstanceMethod: isPlainObjectInstanceMethod,
            IsStringEnumMember: isStringEnumMember,
            IsDeclaringTypeExternal: isDeclaringTypeExternal,
            IsDeclaringTypeNoContainer: isDeclaringTypeNoContainer,
            IsJsCallableInvoke: isJsCallableInvoke,
            TupleElement: tupleElement.Kind,
            TupleIndex: tupleElement.Index,
            IsBrandedValueMember: isBrandedValueMember,
            IsTranspiledDataMember: IsTranspiledDataMember(symbol),
            ParameterTypes: OverloadParameterTypes(symbol),
            IsInitOnly: symbol is IPropertySymbol { SetMethod.IsInitOnly: true },
            CompanionOwner: isPlainObjectInstanceMethod
                ? TypeReferenceTo(symbol.ContainingType)
                : null,
            IsForeignMember: SymbolHelper.IsForeignMember(symbol, _semantic.Compilation),
            IsCompileTimeConstant: symbol is IFieldSymbol { IsConst: true },
            IsDeclaringTypeExtensionContainer: isDeclaringTypeExtensionContainer,
            IsModuleFunction: isDeclaringTypeNoContainer
                && symbol is IMethodSymbol moduleFunction
                && moduleFunction.IsExportedModuleFunction(_target),
            IsNotEmittedByItsProject: IsNotEmittedByItsProject(symbol)
        )
        {
            Span = _memberUseSite is { } site
                ? IrSourceSpanLocations.From(site.GetLocation())
                : null,
            ResultType = symbol switch
            {
                IMethodSymbol { MethodKind: not MethodKind.Constructor } result => MapElementType(
                    result.ReturnType
                ),
                IPropertySymbol result => MapElementType(result.Type),
                IFieldSymbol result => MapElementType(result.Type),
                _ => null,
            },
            IsProtected =
                symbol.DeclaredAccessibility
                    is Accessibility.Protected
                        or Accessibility.ProtectedOrInternal
                        or Accessibility.ProtectedAndInternal,
        };
    }

    /// <summary>
    /// See <see cref="IrMemberOrigin.IsNotEmittedByItsProject"/>.
    /// </summary>
    private bool IsNotEmittedByItsProject(ISymbol symbol) =>
        symbol.HasExternal()
        || SymbolHelper.HasImport(symbol)
        || SymbolHelper.HasIgnore(symbol, _target)
        || !SymbolHelper.IsTranspiledByItsProject(symbol.ContainingType);

    /// <summary>
    /// A field or property, other than an enum member or an indexer, whose
    /// declaring type the toolchain declares (see
    /// <see cref="IrMemberOrigin.IsTranspiledDataMember"/> and
    /// <see cref="SymbolHelper.IsToolchainDeclared"/>). A serializer context's
    /// members (its <c>Default</c> instance, its <c>JsonTypeInfo</c> properties)
    /// are the generated JSON surface, not data members the class emitter
    /// declares: they keep their unescaped names (#741).
    /// </summary>
    private bool IsTranspiledDataMember(ISymbol? symbol) =>
        symbol is not null
        && IsDataMember(symbol)
        && SymbolHelper.IsToolchainDeclared(symbol.ContainingType, _semantic.Compilation.Assembly)
        && !SymbolHelper.IsJsonSerializerContext(symbol.ContainingType);

    private static bool IsDataMember(ISymbol symbol) =>
        symbol
            is IPropertySymbol { IsIndexer: false }
                or IFieldSymbol { ContainingType.TypeKind: not TypeKind.Enum };

    /// <summary>
    /// The stable full names of the parameter types of the overload
    /// <paramref name="symbol"/> binds to, read from its original definition
    /// so a generic parameter keeps its open shape (<c>IEnumerable&lt;T&gt;</c>);
    /// <c>null</c> when the symbol is not a method.
    /// </summary>
    private static IReadOnlyList<string>? OverloadParameterTypes(ISymbol symbol) =>
        symbol is IMethodSymbol method
            ? method
                .OriginalDefinition.Parameters.Select(parameter =>
                    parameter.Type.GetStableFullName()
                )
                .ToList()
            : null;

    private IrExpression ExtractElementAccess(ElementAccessExpressionSyntax elem)
    {
        // Extension indexer read — `bag[i]` against a C# 14 extension
        // indexer lowers to a flat `item$get(receiver, i)` helper call so
        // the call site has no surviving bracket access on the receiver
        // type. Falls through to the legacy bracket form for arrays /
        // dictionaries / non-extension indexers.
        if (
            _semantic.GetSymbolInfo(elem).Symbol is IPropertySymbol indexerProp
            && indexerProp.IsIndexer
            && TryResolveExtensionIndexerLowering(indexerProp, elem) is { } readLowering
        )
        {
            return BuildExtensionIndexerGetCall(elem, indexerProp, readLowering);
        }

        return ExtractElementRead(elem, elem.Expression, elem.ArgumentList);
    }

    /// <summary>
    /// Bracket read <c>receiver[index]</c>, shared by an element access and
    /// the leading <c>?[index]</c> of a null-conditional access
    /// (<paramref name="node"/> is either), index-from-end and ranges
    /// included.
    /// </summary>
    private IrExpression ExtractElementRead(
        ExpressionSyntax node,
        ExpressionSyntax receiverSyntax,
        BracketedArgumentListSyntax arguments
    )
    {
        if (TryExtractDynamicIndexer(node, receiverSyntax, arguments) is { } dynamicIndexer)
            return dynamicIndexer;

        if (TryExtractIndexOrRangeAccess(node, receiverSyntax, arguments) is { } indexOrRangeAccess)
            return indexOrRangeAccess;

        if (RewriteLookupIndexer(receiverSyntax, arguments) is { } lookupIndexer)
            return lookupIndexer;

        var target = Extract(receiverSyntax);

        // Treat the first argument as the index; multi-arg indexers are uncommon.
        var index =
            arguments.Arguments.Count > 0
                ? Extract(arguments.Arguments[0].Expression)
                : new IrLiteral(0, IrLiteralKind.Int32);

        return new IrElementAccess(
            target,
            index,
            _context.KeepsNativeCollections
                ? MapExpressionType(receiverSyntax)
                : ElementReceiverTypeOf(receiverSyntax),
            ArrayIndexKind(receiverSyntax, arguments)
        );
    }

    /// <summary>
    /// The kind of a 64-bit index into a receiver whose TypeScript
    /// representation is an indexable array — a real array (<c>arr[l]</c>),
    /// a collection-like shape that maps to one (<c>list[l]</c>, spec 012
    /// FR-036) or a <c>string</c> (<c>s[l]</c>); <c>null</c> for any other
    /// index or receiver (a dictionary's key conversion happens at its
    /// indexer).
    /// </summary>
    private IrNumericKind? ArrayIndexKind(
        ExpressionSyntax receiverSyntax,
        BracketedArgumentListSyntax arguments
    ) =>
        IndexableReceiver(_semantic.GetTypeInfo(receiverSyntax).Type)
        && arguments.Arguments is [var index]
            ? SixtyFourBitKindOf(index.Expression)
            : null;

    /// <summary>
    /// Whether this receiver emits as an indexable array: a real array, a
    /// collection-like named type (the shapes <see cref="IrTypeRefMapper"/>
    /// maps to <c>IrArrayTypeRef</c> with an element argument), or
    /// <c>string</c>.
    /// </summary>
    private static bool IndexableReceiver(ITypeSymbol? type) =>
        type is IArrayTypeSymbol
        || type?.SpecialType == SpecialType.System_String
        || (
            type is INamedTypeSymbol named
            && named.IsCollectionLike()
            && named.TypeArguments.Length > 0
        );

    /// <summary>
    /// The IR type of a receiver expression. A <c>?[index]</c> receiver is
    /// typed nullable (<c>Dictionary&lt;K, V&gt;?</c>), but the read only runs
    /// on the non-null value, so the annotation is dropped.
    /// </summary>
    private IrTypeRef? MapExpressionType(ExpressionSyntax expression) =>
        _semantic.GetTypeInfo(expression).Type is { } type
            ? IrTypeRefMapper.Map(
                type.WithNullableAnnotation(NullableAnnotation.NotAnnotated),
                _originResolver,
                _target
            )
            : null;

    // ── Lambdas ──────────────────────────────────────────────────────────

    /// <summary>
    /// <c>void</c> for a lambda bound to a <c>void</c> delegate, whose
    /// expression body's value is discarded; <c>null</c> (not resolved)
    /// otherwise.
    /// </summary>
    private IrTypeRef? VoidReturnTypeOf(LambdaExpressionSyntax lambda) =>
        _semantic.GetSymbolInfo(lambda).Symbol
            is IMethodSymbol { ReturnsVoid: true, IsAsync: false }
            ? new IrPrimitiveTypeRef(IrPrimitive.Void)
            : null;

    private IrParameter BuildLambdaParameter(ParameterSyntax parameter) =>
        new(
            _semantic.GetDeclaredSymbol(parameter) is { } symbol
                ? LocalIrNameOf(
                    symbol,
                    IrParameterNaming.IrNameOf(
                        symbol,
                        _semantic.Compilation,
                        _context.GroupingPolicy
                    )
                )
                : parameter.Identifier.ValueText,
            ResolveParameterType(parameter),
            HasExplicitType: parameter.Type is not null
        );

    private IrExpression ExtractSimpleLambda(SimpleLambdaExpressionSyntax lambda)
    {
        var receiverType = ResolveLambdaReceiverType(lambda);
        var parameter = BuildLambdaParameter(lambda.Parameter);
        var body = ExtractLambdaBody(lambda);
        var lambdaSymbol = _semantic.GetSymbolInfo(lambda).Symbol as IMethodSymbol;
        return new IrLambdaExpression(
            WithTargetParams(lambda, [parameter]),
            ReturnType: VoidReturnTypeOf(lambda),
            Body: body,
            IsAsync: lambda.AsyncKeyword.ValueText == "async",
            UsesThis: receiverType is not null,
            ThisType: receiverType
        )
        {
            ReifiedTypeParameters = lambdaSymbol is not null
                ? _context.ReifiedTypeAnalysis.ReifiedParametersOf(lambdaSymbol)
                : [],
        };
    }

    private IrExpression ExtractParenthesizedLambda(ParenthesizedLambdaExpressionSyntax lambda)
    {
        var receiverType = ResolveLambdaReceiverType(lambda);
        var parameters = lambda.ParameterList.Parameters.Select(BuildLambdaParameter).ToList();
        var body = ExtractLambdaBody(lambda);
        var lambdaSymbol = _semantic.GetSymbolInfo(lambda).Symbol as IMethodSymbol;
        return new IrLambdaExpression(
            WithTargetParams(lambda, parameters),
            ReturnType: VoidReturnTypeOf(lambda),
            Body: body,
            IsAsync: lambda.AsyncKeyword.ValueText == "async",
            UsesThis: receiverType is not null,
            ThisType: receiverType
        )
        {
            ReifiedTypeParameters = lambdaSymbol is not null
                ? _context.ReifiedTypeAnalysis.ReifiedParametersOf(lambdaSymbol)
                : [],
        };
    }

    /// <summary>
    /// Returns the receiver type for a lambda whose target delegate
    /// declares <c>[This]</c> on its first parameter, so the TS
    /// bridge can wrap the emitted arrow in a <c>bindReceiver</c>
    /// runtime helper call. Returns <c>null</c> otherwise — the
    /// lambda emits as a plain arrow.
    /// <para>
    /// The arrow's first parameter stays in the positional list so
    /// the runtime wrapper can forward the dispatcher's JS
    /// <c>this</c> into it; the lambda body never mentions the
    /// keyword <c>this</c> itself, so an outer <c>this</c> captured
    /// from the enclosing C# class continues to resolve through
    /// lexical closure (<c>const self = this</c> is emitted by the
    /// runtime helper, not by the generated lambda).
    /// </para>
    /// </summary>
    private IrTypeRef? ResolveLambdaReceiverType(ExpressionSyntax lambdaSyntax)
    {
        if (
            _semantic.GetTypeInfo(lambdaSyntax).ConvertedType
            is not INamedTypeSymbol
            {
                TypeKind: TypeKind.Delegate,
                DelegateInvokeMethod: IMethodSymbol invoke,
            }
        )
            return null;
        if (invoke.Parameters.Length == 0)
            return null;
        var receiverParam = invoke.Parameters[0];
        if (!SymbolHelper.HasThis(receiverParam))
            return null;
        return IrTypeRefMapper.Map(receiverParam.Type, _originResolver, _target);
    }

    private IrTypeRef ResolveParameterType(ParameterSyntax parameter)
    {
        // Lambda params often have no explicit type; Roslyn infers them from context.
        if (parameter.Type is not null)
        {
            var explicitType = _semantic.GetTypeInfo(parameter.Type).Type;
            if (explicitType is not null)
                return IrTypeRefMapper.Map(explicitType, _originResolver, _target);
        }
        if (
            _semantic.GetDeclaredSymbol(parameter) is IParameterSymbol paramSymbol
            && paramSymbol.Type is not null
        )
            return IrTypeRefMapper.Map(paramSymbol.Type, _originResolver, _target);
        return new IrUnknownTypeRef();
    }

    /// <summary>
    /// Lambda bodies come as either an expression (<c>x => x + 1</c>) or a block
    /// (<c>x => { ... return x + 1; }</c>). We normalize to a list of
    /// <see cref="IrStatement"/> so the IR carries a single uniform shape.
    /// </summary>
    private IReadOnlyList<IrStatement> ExtractLambdaBody(LambdaExpressionSyntax lambda) =>
        lambda.Body switch
        {
            // The lambda's block inherits the member's local-binding renames
            // (#398): the member-level walk already covers the lambda's own
            // bindings, and reads of outer renamed bindings inside the block
            // must resolve through the same map.
            BlockSyntax block => new IrStatementExtractor(
                _semantic,
                _context,
                inheritedLocalNames: LocalNames
            )
                .ExtractBody(block, arrow: null, isVoid: false)
                .Statements,
            // A `void` lambda discards its body's value, so a deconstruction
            // body lowers like the statement it stands for.
            ExpressionSyntax expr
                when VoidReturnTypeOf(lambda) is not null
                    && TryLowerDeconstruction(expr) is { } deconstruction =>
                IrStatementExtractor.PromoteEffectiveConsts(deconstruction),
            ExpressionSyntax expr => LowerExpressionVariables(
                IrStatementSpans.WithSpanOf(
                    expr,
                    InlineCodeStatementOf(expr) ?? LambdaExpressionBodyStatement(expr)
                )
            ),
            var body => [DroppedCodeDiagnostics.UnsupportedStatement(body)],
        };

    /// <summary>
    /// The statement an expression-bodied lambda runs: it returns the value,
    /// except a discard assignment in a lambda that returns nothing
    /// (<c>() =&gt; _ = writer.Value</c>), which only evaluates it (#773).
    /// </summary>
    private IrStatement LambdaExpressionBodyStatement(ExpressionSyntax body) =>
        body is AssignmentExpressionSyntax assign
        && IsDiscardAssignment(assign)
        && _semantic.GetSymbolInfo(body.Parent!).Symbol is IMethodSymbol { ReturnsVoid: true }
            ? new IrExpressionStatement(Extract(assign.Right))
            : new IrReturnStatement(Extract(body));

    /// <summary>
    /// <c>_ = expr</c> where <c>_</c> is a discard, not a local named
    /// <c>_</c>: C# evaluates <c>expr</c> and drops the value, so it lowers to
    /// <c>expr</c> alone (#773). Its value, where used, is <c>expr</c>'s.
    /// </summary>
    private bool IsDiscardAssignment(AssignmentExpressionSyntax assign) =>
        assign.IsKind(SyntaxKind.SimpleAssignmentExpression)
        && _semantic.GetSymbolInfo(assign.Left).Symbol is IDiscardSymbol;

    // ── String interpolation ─────────────────────────────────────────────

    private IrExpression ExtractInterpolatedString(InterpolatedStringExpressionSyntax interp)
    {
        var parts = new List<IrInterpolationPart>();
        foreach (var content in interp.Contents)
        {
            switch (content)
            {
                case InterpolatedStringTextSyntax text:
                    parts.Add(new IrInterpolationText(CookedInterpolationText(text)));
                    break;
                case InterpolationSyntax hole:
                    parts.Add(ExtractInterpolationExpression(hole));
                    break;
            }
        }
        return new IrStringInterpolation(parts);
    }

    /// <summary>The kind of a non-nullable <c>long</c> or <c>ulong</c> value, or <c>null</c>.</summary>
    private IrNumericKind? SixtyFourBitKindOf(ExpressionSyntax expression)
    {
        var type = _semantic.GetTypeInfo(expression).Type;
        var endpoint = type.IsNullableValueType() ? null : NumericEndpoints.Of(type);

        return endpoint is { IsEnum: false } && endpoint.IsSixtyFourBitValue()
            ? endpoint.Kind
            : null;
    }

    /// <summary>
    /// The runtime value of an interpolated string's literal segment. The
    /// token's <c>ValueText</c> decodes character escapes but keeps the
    /// doubled-brace escapes (<c>{{</c> / <c>}}</c>) of a non-raw
    /// interpolation, so the bound operation's constant is read instead: it
    /// is exactly the text the segment contributes in the regular, verbatim
    /// and raw forms. A string converted to an interpolated-string handler
    /// binds the segment as the <c>AppendLiteral</c> argument (a literal
    /// operation) instead of an interpolated-text operation; both carry the
    /// cooked constant.
    /// </summary>
    private string CookedInterpolationText(InterpolatedStringTextSyntax text) =>
        _semantic.GetOperation(text) switch
        {
            IInterpolatedStringTextOperation
            {
                Text.ConstantValue: { HasValue: true, Value: string cooked },
            } => cooked,
            ILiteralOperation { ConstantValue: { HasValue: true, Value: string cooked } } => cooked,
            _ => text.TextToken.ValueText,
        };

    // ── Object creation ──────────────────────────────────────────────────

    /// <summary>
    /// Turns one Roslyn argument node into an <see cref="IrArgument"/>,
    /// capturing its source-side name when the caller used the
    /// <c>Name: value</c> shorthand so backends that care (Dart's named
    /// arguments, the TS dispatcher's reordering pass) can reconstruct the
    /// original intent.
    /// </summary>
    private IrArgument ExtractArgument(ArgumentSyntax argument) =>
        argument.RefOrOutKeyword.IsKind(SyntaxKind.None)
            ? new(
                Extract(argument.Expression),
                argument.NameColon?.Name.Identifier.ValueText,
                Type: ArgumentTypeOf(argument)
            )
            : ExtractByReferenceArgument(argument);

    private IrTypeRef? ArgumentTypeOf(ArgumentSyntax argument)
    {
        if (_semantic.GetOperation(argument) is IArgumentOperation { Parameter: { } parameter })
            return MapTypeWithReifiedScope(parameter.Type, argument);

        var type = _semantic.GetTypeInfo(argument.Expression).ConvertedType
            ?? _semantic.GetTypeInfo(argument.Expression).Type;

        return type is not null ? MapTypeWithReifiedScope(type, argument) : null;
    }

    /// <summary>
    /// Lowers an extension-method call site (classic <c>(this T)</c>
    /// reduced form or C# 14 <c>extension(T r) { … }</c> block) into
    /// the module-level helper call <c>method(receiver, args)</c>.
    /// Returns <see langword="null"/> when the invocation isn't an
    /// extension call so the rewriter chain falls through to the
    /// regular call lowering. Without the rewrite the receiver
    /// carries a phantom property access (<c>receiver.method()</c>)
    /// at runtime — no such member exists on the receiver type
    /// because the helper lives on the extension's static container.
    /// Static extension members dispatch through
    /// <c>Type.Member(args)</c> — the receiver is the type itself,
    /// not a value, so the helper takes only the syntactic
    /// arguments.
    /// </summary>
    internal IrExpression? TryRewriteExtensionCall(
        InvocationExpressionSyntax inv,
        IMethodSymbol extensionCallee
    )
    {
        if (QualifiedMemberSyntax.From(inv.Expression) is not { } extensionAccess)
            return null;

        if (
            TryResolveExtensionLowering(extensionCallee, extensionAccess.Receiver)
            is not { } extLowering
        )
            return null;

        IReadOnlyList<IrTypeRef>? extensionTypeArgs = null;
        if (extensionCallee is { TypeArguments.Length: > 0 })
            extensionTypeArgs = extensionCallee
                .TypeArguments.Select(t => IrTypeRefMapper.Map(t, _originResolver, _target))
                .ToList();

        if (
            TryBuildDispatchedExtensionCall(inv, extensionCallee, extLowering, extensionTypeArgs) is
            { } dispatchedCall
        )
            return dispatchedCall;

        var extensionArgs = ExtensionSourceArgumentsOf(inv, extensionCallee);

        if (extLowering.IsStatic)
        {
            var staticCall = BuildExtensionHelperCall(
                extLowering.HelperContainer,
                extLowering.HelperName,
                extLowering.EmittedName,
                extensionArgs,
                extensionTypeArgs
            ) with
            {
                EvaluationOrder = ReportedSourceOrderOf(_semantic.GetOperation(inv), extensionArgs),
            };

            return StatingBlockTypeArguments(staticCall, extensionCallee);
        }

        var receiverType = _semantic.GetTypeInfo(extensionAccess.Receiver).Type;

        IReadOnlyList<IrArgument> helperArgs =
        [
            new IrArgument(
                Extract(extensionAccess.Receiver),
                Type: receiverType is not null
                    ? MapTypeWithReifiedScope(receiverType, extensionAccess.Receiver)
                    : null
            ),
            .. extensionArgs,
        ];

        return BuildExtensionHelperCall(
            extLowering.HelperContainer,
            extLowering.HelperName,
            extLowering.EmittedName,
            helperArgs,
            extensionTypeArgs
        ) with
        {
            EvaluationOrder = ReportedSourceOrderOf(_semantic.GetOperation(inv), helperArgs),
        };
    }

    /// <summary>
    /// A resolved overload of a dispatched extension group, called through its
    /// claimed fast path with Roslyn's bound arguments — the receiver is the
    /// group's first parameter, bound first like any other (spec 013 FR-018).
    /// Roslyn hands back the unreduced method as its open definition, whose type
    /// arguments are its own type parameters, so the call's are applied to it
    /// again: error or anonymous ones keep the dispatcher, reified ones bind
    /// their descriptors at the position the declaration gives them.
    /// <c>null</c> for any other extension call, which keeps the helper rewrite.
    /// </summary>
    private IrCallExpression? TryBuildDispatchedExtensionCall(
        InvocationExpressionSyntax inv,
        IMethodSymbol extensionCallee,
        ExtensionCallLowering extLowering,
        IReadOnlyList<IrTypeRef>? extensionTypeArgs
    )
    {
        var unreducedCallee = UnreducedWithTypeArguments(extensionCallee);

        if (
            DispatchedMethodCalls.RefOf(unreducedCallee, _context) is not { } overloadRef
            || ExtractBoundCall(_semantic.GetOperation(inv), overloadRef) is not { } bound
        )
            return null;

        var (reifiedCallArgs, reifiedPosition) = ReifiedCallArgumentsOf(unreducedCallee, inv);

        return BuildExtensionHelperCall(
            extLowering.HelperContainer,
            extLowering.HelperName,
            extLowering.EmittedName,
            bound.Arguments,
            extensionTypeArgs
        ) with
        {
            Overload = bound.Overload,
            ExpandedParamsIndex = bound.ExpandedParamsIndex,
            HasExplicitTypeArguments = WritesTypeArguments(inv),
            ReifiedTypeArguments = reifiedCallArgs,
            ReifiedArgumentPosition = reifiedPosition,
        };
    }

    private static IMethodSymbol UnreducedWithTypeArguments(IMethodSymbol extensionCallee)
    {
        if (extensionCallee.ReducedFrom is not { } unreduced)
            return extensionCallee;

        // The reduced form keeps every type parameter of the declaration, the
        // ones the receiver infers included, so the arities always match.
        var typeArguments = extensionCallee.TypeArguments;

        return typeArguments.IsEmpty
            ? unreduced
            : unreduced.OriginalDefinition.Construct([.. typeArguments]);
    }

    /// <summary>
    /// The source arguments of an extension call the helper rewrite lowers, in the
    /// parameter order of the reduced <paramref name="extensionCallee"/>: the
    /// receiver-less view of the method, whose parameter count matches the written
    /// arguments, so params spreading and named-argument normalization key off the
    /// right parameter list. A dispatched group's call binds Roslyn's arguments
    /// instead and never extracts these, so its diagnostics are reported once.
    /// </summary>
    private IReadOnlyList<IrArgument> ExtensionSourceArgumentsOf(
        InvocationExpressionSyntax inv,
        IMethodSymbol extensionCallee
    )
    {
        var extensionArgs = inv.ArgumentList.Arguments.Select(ExtractArgument).ToList();

        ApplyParamsSpread(extensionArgs, extensionCallee, inv.ArgumentList.Arguments);

        return WithOmittedParamsValue(
            inv,
            extensionCallee,
            WithCallerArgumentExpressions(
                _semantic.GetOperation(inv),
                InParameterOrder(extensionArgs, extensionCallee),
                extensionCallee
            )
        );
    }

    /// <summary>
    /// <paramref name="call"/> stating the type arguments of a static member of a
    /// generic extension block: the call passes no receiver for TypeScript to
    /// infer the block's type parameters from, so it names them all, the block's
    /// first as the lifted function declares them. Any other call is returned as
    /// it is.
    /// </summary>
    private IrCallExpression StatingBlockTypeArguments(IrCallExpression call, ISymbol staticMember)
    {
        if (staticMember.ContainingType.TypeArguments is not { Length: > 0 } blockArguments)
            return call;

        var memberArguments = staticMember is IMethodSymbol method
            ? method.TypeArguments
            : ImmutableArray<ITypeSymbol>.Empty;

        return call with
        {
            TypeArguments = blockArguments
                .Concat(memberArguments)
                .Select(t => IrTypeRefMapper.Map(t, _originResolver, _target))
                .ToList(),
            HasExplicitTypeArguments = true,
        };
    }

    /// <summary>
    /// Builds the canonical IR shape for an extension-helper call:
    /// <c>helper(receiver, args)</c> emitted as a static call on the
    /// helper's enclosing container. Carries the
    /// <see cref="IrMemberOrigin.IsDeclaringTypeNoContainer"/> invariant so
    /// the bridge drops the type qualifier and the import collector
    /// imports the helper directly. Shared by the method-call and
    /// property-read rewrites so the contract has a single source of
    /// truth. The container reference carries its emitted name and
    /// cross-assembly origin, and the origin flags an emitted extension container
    /// (<see cref="IrMemberOrigin.IsDeclaringTypeExtensionContainer"/>), so a
    /// helper declared in a referenced package is imported from it (#766).
    /// </summary>
    private IrCallExpression BuildExtensionHelperCall(
        INamedTypeSymbol helperContainer,
        string helperName,
        string? emittedName,
        IReadOnlyList<IrArgument> arguments,
        IReadOnlyList<IrTypeRef>? typeArguments
    )
    {
        var origin = new IrMemberOrigin(
            DeclaringTypeFullName: helperContainer.GetStableFullName(),
            MemberName: helperName,
            IsStatic: true,
            EmittedName: emittedName,
            IsDeclaringTypeExternal: helperContainer.IsAmbient(),
            IsDeclaringTypeNoContainer: true,
            IsDeclaringTypeExtensionContainer: helperContainer.IsEmittedExtensionContainer(_target),
            IsModuleFunction: true
        );

        return new IrCallExpression(
            new IrMemberAccess(TypeReferenceTo(helperContainer), helperName, origin),
            arguments,
            typeArguments,
            origin
        );
    }

    /// <summary>
    /// Lowers <c>receiver.Prop++</c> / <c>receiver.Prop--</c> against an
    /// extension property to a let-bound setter-call shape so the
    /// receiver evaluates exactly once. The new value is computed as
    /// <c>prop$get(r) ± 1</c>, matching C# increment semantics for the
    /// numeric extension properties the MVP covers; a
    /// <c>Nullable&lt;T&gt;</c> property stores its value behind the lifted
    /// null guard (see <see cref="ExtensionIncrementValue"/>, #497). When
    /// the value is used, the setter call is followed by the stored value
    /// (prefix) or the previous one (postfix), since the setter returns
    /// nothing (#695, see <see cref="StoreIncrementThroughSetter"/>).
    /// </summary>
    private IrExpression BuildExtensionPropertyIncrement(
        ExpressionSyntax node,
        MemberAccessExpressionSyntax targetSyntax,
        IPropertySymbol property,
        ExtensionPropertyLowering propLowering,
        IrUnaryOp op
    )
    {
        if (property.SetMethod is null)
            return new IrUnsupportedExpression("ExtensionPropertyIncrementWithoutSetter");

        var setterName = IrExtensionConventions.SetterName(property, _target);
        var emittedSetterName = ResolvePropertySetterEmittedName(property);
        var getterName = propLowering.HelperName;
        var emittedGetterName = propLowering.EmittedName;
        var binaryOp = StepOperatorOf(op);
        var one = OneOf(targetSyntax);

        IrExpression Step(IrExpression current) =>
            ExtensionIncrementValue(node, property, current, binaryOp, one);

        IrExpression Accessor(string name, string? emittedName, IReadOnlyList<IrArgument> args)
        {
            var call = BuildExtensionHelperCall(
                propLowering.HelperContainer,
                name,
                emittedName,
                args,
                typeArguments: null
            );

            return propLowering.IsStatic ? StatingBlockTypeArguments(call, property) : call;
        }

        // Static increment: no receiver to capture — emit
        // `prop$set(prop$get() ± 1)` directly.
        if (propLowering.IsStatic)
        {
            return StoreIncrementThroughSetter(
                node,
                Accessor(getterName, emittedGetterName, []),
                Step,
                value => Accessor(setterName, emittedSetterName, [new IrArgument(value)])
            );
        }

        var receiver = Extract(targetSyntax.Expression);

        return BindReceiverOnce(receiver, recv =>
            StoreIncrementThroughSetter(
                node,
                Accessor(getterName, emittedGetterName, [new IrArgument(recv)]),
                Step,
                value =>
                    Accessor(
                        setterName,
                        emittedSetterName,
                        [new IrArgument(recv), new IrArgument(value)]
                    )
            )
        );
    }

    /// <summary>
    /// <c>store(step(current))</c> when the increment's value is unused;
    /// otherwise a sequence that yields the stored value of a prefix form,
    /// <c>(next = step(current), store(next), next)</c>, or the previous value
    /// of a postfix one, <c>(previous = current, store(step(previous)), previous)</c>.
    /// </summary>
    private IrExpression StoreIncrementThroughSetter(
        ExpressionSyntax node,
        IrExpression current,
        Func<IrExpression, IrExpression> step,
        Func<IrExpression, IrExpression> store
    )
    {
        if (IsValueUnused(node))
            return store(step(current));

        if (node is PrefixUnaryExpressionSyntax)
            return BindOnce(step(current), isReusable: false, next => new IrSequenceExpression(
                [store(next)],
                next
            ));

        return BindOnce(current, isReusable: false, previous => new IrSequenceExpression(
            [store(step(previous))],
            previous
        ));
    }

    /// <summary>
    /// Lowers an indexer read (<c>receiver[i]</c>) against a C# 14
    /// extension indexer into <c>item$get(receiver, i, …)</c>. Extra
    /// arguments beyond the first index slot are forwarded verbatim so
    /// multi-key indexers stay correctly typed at the helper.
    /// </summary>
    private IrExpression BuildExtensionIndexerGetCall(
        ElementAccessExpressionSyntax targetSyntax,
        IPropertySymbol indexer,
        ExtensionPropertyLowering lowering
    )
    {
        var arguments = new List<IrArgument>(targetSyntax.ArgumentList.Arguments.Count + 1)
        {
            new IrArgument(Extract(targetSyntax.Expression)),
        };
        foreach (var arg in targetSyntax.ArgumentList.Arguments)
            arguments.Add(new IrArgument(Extract(arg.Expression)));
        return BuildExtensionHelperCall(
            lowering.HelperContainer,
            lowering.HelperName,
            lowering.EmittedName,
            arguments,
            typeArguments: null
        );
    }

    /// <summary>
    /// Resolves the helper-emission metadata for an extension indexer
    /// referenced at a call site. Mirrors
    /// <see cref="TryResolveExtensionPropertyLowering"/> but accepts an
    /// <see cref="ElementAccessExpressionSyntax"/> receiver and skips the
    /// non-indexer guard. Reuses <see cref="ExtensionPropertyLowering"/>
    /// because the call-site contract is identical: a static helper on the
    /// extension container, keyed by the indexer's <c>Name</c>
    /// (Roslyn substitutes <c>[IndexerName]</c> overrides into the symbol
    /// name, so no extra attribute read is required).
    /// </summary>
    private ExtensionPropertyLowering? TryResolveExtensionIndexerLowering(
        IPropertySymbol indexer,
        ElementAccessExpressionSyntax access
    ) =>
        _semantic.GetSymbolInfo(access.Expression).Symbol is INamedTypeSymbol
            ? null
            : TryResolveExtensionIndexerLoweringForSymbol(indexer);

    /// <summary>
    /// The helper-emission metadata of a C# 14 extension-block indexer, or
    /// <c>null</c> for any other indexer. The block's <c>ContainingType</c> is
    /// the synthetic anonymous type Roslyn manufactures inside
    /// <c>extension(R r) { … }</c>.
    /// </summary>
    private ExtensionPropertyLowering? TryResolveExtensionIndexerLoweringForSymbol(
        IPropertySymbol indexer
    ) =>
        indexer is { IsIndexer: true, ContainingType: { Name: "" } block }
        && block.ContainingType is { IsStatic: true } parentStatic
        && IsTranspilableExtensionContainer(parentStatic)
            ? new ExtensionPropertyLowering(
                IrExtensionConventions.GetterName(indexer, _target),
                ResolvePropertyEmittedName(indexer),
                parentStatic
            )
            : null;

    /// <summary>
    /// <see cref="TryMapCompoundAssignmentToBinary"/> narrowed by
    /// <see cref="NarrowBuiltinOperator"/>: an integer <c>/=</c> maps to
    /// <see cref="IrBinaryOp.IntegerDivide"/> and a boolean <c>&amp;=</c> to
    /// <see cref="IrBinaryOp.BooleanAnd"/>.
    /// </summary>
    private IrBinaryOp? MapCompoundAssignmentOperator(AssignmentExpressionSyntax assign) =>
        TryMapCompoundAssignmentToBinary(assign.Kind()) is { } op
            ? NarrowBuiltinOperator(op, assign)
            : null;

    /// <summary>
    /// Maps the compound assignment kinds (<c>+=</c>, <c>-=</c>, …) to
    /// the equivalent binary operator so a setter rewrite can synthesize
    /// the read-modify-write expression. Returns <c>null</c> for plain
    /// <c>=</c> (no read needed) and for <c>??=</c>, which has no binary
    /// equivalent (an extension accessor store lowers it to a coalesce, see
    /// <see cref="BuildExtensionAccessorStore"/>).
    /// </summary>
    private static IrBinaryOp? TryMapCompoundAssignmentToBinary(SyntaxKind kind) =>
        kind switch
        {
            SyntaxKind.AddAssignmentExpression => IrBinaryOp.Add,
            SyntaxKind.SubtractAssignmentExpression => IrBinaryOp.Subtract,
            SyntaxKind.MultiplyAssignmentExpression => IrBinaryOp.Multiply,
            SyntaxKind.DivideAssignmentExpression => IrBinaryOp.Divide,
            SyntaxKind.ModuloAssignmentExpression => IrBinaryOp.Modulo,
            SyntaxKind.AndAssignmentExpression => IrBinaryOp.BitwiseAnd,
            SyntaxKind.OrAssignmentExpression => IrBinaryOp.BitwiseOr,
            SyntaxKind.ExclusiveOrAssignmentExpression => IrBinaryOp.BitwiseXor,
            SyntaxKind.LeftShiftAssignmentExpression => IrBinaryOp.LeftShift,
            SyntaxKind.RightShiftAssignmentExpression => IrBinaryOp.RightShift,
            SyntaxKind.UnsignedRightShiftAssignmentExpression => IrBinaryOp.UnsignedRightShift,
            _ => null,
        };

    /// <summary>
    /// Per-target <c>[Name]</c> override for the setter companion of an
    /// extension property — mirrors <see cref="ResolvePropertyEmittedName"/>
    /// but appends the setter suffix so the call site matches the helper
    /// emitted by <see cref="IrModuleFunctionExtractor"/>.
    /// </summary>
    private string? ResolvePropertySetterEmittedName(IPropertySymbol property)
    {
        var overrideName = IrExtensionConventions.WholeHelperNameOverride(property, _target);
        return overrideName is null
            ? null
            : overrideName + IrExtensionConventions.PropertySetterSuffix;
    }

    private readonly record struct ExtensionCallLowering(
        IMethodSymbol OriginSymbol,
        string HelperName,
        string? EmittedName,
        INamedTypeSymbol HelperContainer,
        bool IsStatic = false
    );

    private readonly record struct ExtensionPropertyLowering(
        string HelperName,
        string? EmittedName,
        INamedTypeSymbol HelperContainer,
        bool IsStatic = false
    );

    private ExtensionPropertyLowering? TryResolveExtensionPropertyLowering(
        IPropertySymbol prop,
        ExpressionSyntax receiver
    )
    {
        if (prop.IsIndexer)
            return null;
        var containing = prop.ContainingType;
        if (containing is null)
            return null;

        // C# 14 extension block property: ContainingType is a synthetic
        // anonymous type whose own ContainingType is a static class.
        if (
            string.IsNullOrEmpty(containing.Name)
            && containing.ContainingType is { IsStatic: true } parentStatic
            && IsTranspilableExtensionContainer(parentStatic)
        )
        {
            var receiverSymbol = _semantic.GetSymbolInfo(receiver).Symbol;
            // Static extension property: LHS is the type, the helper takes
            // no receiver, the call site emits `prop$get()` / `prop$set(v)`.
            if (prop.IsStatic && receiverSymbol is INamedTypeSymbol)
            {
                return new ExtensionPropertyLowering(
                    IrExtensionConventions.GetterName(prop, _target),
                    ResolvePropertyEmittedName(prop),
                    parentStatic,
                    IsStatic: true
                );
            }

            if (receiverSymbol is INamedTypeSymbol)
                return null;

            return new ExtensionPropertyLowering(
                IrExtensionConventions.GetterName(prop, _target),
                ResolvePropertyEmittedName(prop),
                parentStatic
            );
        }

        // Classic extension property — Roslyn surfaces the property with
        // the receiver in `prop.Parameters[0]` and the property declared
        // on a static class.
        if (
            containing.IsStatic
            && prop.Parameters.Length > 0
            && IsTranspilableExtensionContainer(containing)
        )
        {
            var receiverSymbol = _semantic.GetSymbolInfo(receiver).Symbol;
            if (receiverSymbol is INamedTypeSymbol)
                return null;

            return new ExtensionPropertyLowering(
                IrExtensionConventions.GetterName(prop, _target),
                ResolvePropertyEmittedName(prop),
                containing
            );
        }

        return null;
    }

    /// <summary>
    /// Mirrors <see cref="ResolveEmittedName(IMethodSymbol)"/> for an
    /// extension property: the override (when present) is appended with
    /// the getter suffix so the call site agrees with the helper emitted
    /// by <see cref="IrModuleFunctionExtractor"/>.
    /// </summary>
    private string? ResolvePropertyEmittedName(IPropertySymbol property)
    {
        var overrideName = IrExtensionConventions.WholeHelperNameOverride(property, _target);
        return overrideName is null
            ? null
            : overrideName + IrExtensionConventions.PropertyGetterSuffix;
    }

    /// <summary>
    /// Detects an extension-style call (classic <c>(this T)</c> reduced
    /// form or C# 14 <c>extension(T r) { … }</c> block) and returns the
    /// lowering target — the symbol to import from and the helper name
    /// at the call site. Returns <c>null</c> when the call is a plain
    /// instance / static method invocation.
    /// </summary>
    private ExtensionCallLowering? TryResolveExtensionLowering(
        IMethodSymbol callee,
        ExpressionSyntax receiver
    )
    {
        if (
            callee.ReducedFrom is { } reduced
            && IsTranspilableExtensionContainer(reduced.ContainingType)
        )
            return new ExtensionCallLowering(
                reduced,
                reduced.Name,
                ResolveEmittedName(reduced),
                reduced.ContainingType
            );

        var containing = callee.ContainingType;
        if (containing is null)
            return null;

        // C# 14 extension block: ContainingType is a synthetic anonymous
        // type whose own ContainingType is the user's static class.
        if (
            string.IsNullOrEmpty(containing.Name)
            && containing.ContainingType is { IsStatic: true } parentStatic
            && IsTranspilableExtensionContainer(parentStatic)
        )
        {
            var receiverSymbol = _semantic.GetSymbolInfo(receiver).Symbol;
            // Static extension members dispatch through `Type.Member(args)` —
            // the LHS is the receiver-type symbol, the receiver isn't a value,
            // and the helper takes no implicit first argument. Treat the
            // instance form (LHS is a value, callee is non-static) as the
            // default and split the static case into a dedicated branch so
            // the call-site rewrite knows to drop the receiver.
            if (callee.IsStatic && receiverSymbol is INamedTypeSymbol)
            {
                return new ExtensionCallLowering(
                    callee,
                    callee.Name,
                    ResolveEmittedName(callee),
                    parentStatic,
                    IsStatic: true
                );
            }

            if (receiverSymbol is INamedTypeSymbol)
                return null;
            return new ExtensionCallLowering(
                callee,
                callee.Name,
                ResolveEmittedName(callee),
                parentStatic
            );
        }

        return null;
    }

    /// <summary>
    /// Returns the per-target <c>[Name]</c> override for an extension
    /// helper symbol, or <c>null</c> when the source uses no override.
    /// The result lands on <see cref="IrMemberOrigin.EmittedName"/> so
    /// the bridge picks it up at the call site, keeping the rewrite in
    /// lockstep with module-function emission (which honors the same
    /// override through <c>IrToTsNamingPolicy.ToFunctionName</c>).
    /// </summary>
    private string? ResolveEmittedName(IMethodSymbol method) =>
        OverloadEmittedName.NameOverrideOf(method, _context.GroupingPolicy);

    /// <summary>
    /// Skips BCL / external static classes (LINQ, framework helpers) so
    /// their extension calls keep flowing through the BCL mapper instead
    /// of getting rewritten to local helper calls. The lowering applies
    /// only when the extension lives in user-transpilable code.
    /// </summary>
    private bool IsTranspilableExtensionContainer(INamedTypeSymbol? container) =>
        container is not null
        && !SymbolHelper.HasIgnore(container)
        && SymbolHelper.IsToolchainDeclared(container, _semantic.Compilation.Assembly);

    private static bool HasAssemblyTranspileAttribute(IAssemblySymbol assembly) =>
        assembly
            .GetAttributes()
            .Any(a =>
                a.AttributeClass?.Name is "TranspileAssemblyAttribute" or "TranspileAssembly"
            );

    /// <summary>
    /// Extracts the arguments of a constructor initializer (<c>: base(...)</c>,
    /// <c>: this(...)</c>, a primary-constructor base call); <c>ref</c>/<c>out</c>
    /// arguments are not lowered here. When
    /// <paramref name="callee"/> is given, a <c>params</c> slot follows the <c>params</c> rule of an
    /// ordinary call (<see cref="ApplyParamsSpread"/>): a forwarded array is spread
    /// through <see cref="NormalizeNullParamsArray"/> (<c>...arr ?? []</c> when it may be
    /// <c>null</c>, a constant <c>null</c> dropped and reported as MS0001 for a rest
    /// parameter), and expanded elements are left as they are. A <c>null</c>
    /// <paramref name="callee"/> keeps the arguments plain, for a <c>: this(...)</c>
    /// chain that binds them to the chained parameters instead of calling it
    /// (<see cref="WithChainedParamsArray"/> normalizes its array).
    /// </summary>
    public List<IrArgument> ExtractInitializerArguments(
        ArgumentListSyntax argumentList,
        IMethodSymbol? callee
    )
    {
        var args = argumentList
            .Arguments.Select(argument => new IrArgument(
                ExtractStandalone(argument.Expression),
                argument.NameColon?.Name.Identifier.ValueText
            ))
            .ToList();

        ApplyParamsSpread(args, callee, argumentList.Arguments);

        return args;
    }

    /// <summary>
    /// The arguments of a base-constructor call bound to no overload: its
    /// <see cref="ExtractInitializerArguments">initializer arguments</see>,
    /// named ones placed in the parameter order of
    /// <paramref name="baseConstructor"/>, with the
    /// <c>[CallerArgumentExpression]</c> texts the call omits.
    /// </summary>
    public IReadOnlyList<IrArgument> ExtractBaseArguments(
        ArgumentListSyntax argumentList,
        IMethodSymbol? baseConstructor
    ) =>
        WithCallerArgumentExpressions(
            _semantic.GetOperation(argumentList.Parent!),
            InParameterOrder(
                ExtractInitializerArguments(argumentList, baseConstructor),
                baseConstructor
            ),
            baseConstructor
        );

    /// <summary>
    /// Marks the argument that passes the array itself to a <c>params</c> slot
    /// (the normal form, <see cref="NormalFormParamsArgumentIndex"/>) as a spread,
    /// wherever the call writes it. Discrete element calls
    /// (<c>Foo("x", "a", 42)</c>) leave the arguments untouched — they already line
    /// up with the rest parameter at the TypeScript surface.
    /// </summary>
    private void ApplyParamsSpread(
        List<IrArgument> args,
        IMethodSymbol? symbol,
        SeparatedSyntaxList<ArgumentSyntax> syntaxArgs
    )
    {
        if (symbol is not { Parameters: [.., { IsParams: true }] })
            return;

        if (BuildsParamsAtCallSite(symbol))
        {
            BuildParamsValue(args, symbol, syntaxArgs);

            return;
        }

        if (NormalFormParamsArgumentIndex(syntaxArgs) is not { } index)
            return;

        args[index] = AsSpreadParamsArray(args[index], syntaxArgs[index].Expression, symbol);
    }

    /// <summary>
    /// The position, among the written arguments, of the one that passes the
    /// array itself to a <c>params</c> parameter (<see cref="IsNormalFormParams"/>),
    /// wherever the call writes it: last, named, or named among reordered named
    /// arguments. <c>null</c> when the call passes the elements, nothing, or its
    /// arguments are not bound to an invocation or a creation.
    /// </summary>
    private int? NormalFormParamsArgumentIndex(SeparatedSyntaxList<ArgumentSyntax> syntaxArgs)
    {
        if (
            syntaxArgs.Count == 0
            || syntaxArgs[0].Parent?.Parent is not { } call
            || WrittenArgumentsOf(_semantic.GetOperation(call)) is not { } bound
        )
            return null;

        // Roslyn binds `null!` to the literal inside the written argument.
        var written = bound
            .FirstOrDefault(IsNormalFormParams)
            ?.Syntax.AncestorsAndSelf()
            .OfType<ArgumentSyntax>()
            .FirstOrDefault();

        return written is not null && syntaxArgs.IndexOf(written) is >= 0 and var index
            ? index
            : null;
    }

    /// <summary>
    /// The arguments of a <c>[PlainObject]</c> construction with its <c>params</c>
    /// parameter as one array-valued argument, since the object literal holds one
    /// property per parameter and no rest parameter: the array passed in normal form
    /// as it is (a collection expression included), the elements of an expanded call
    /// gathered into an array literal, an omitted <c>params</c> an empty one. A
    /// <c>params</c> span or collection arrives already as that one value, built
    /// by the call site (<see cref="BuildsParamsAtCallSite"/>), and stays as it is.
    /// </summary>
    private IReadOnlyList<IrArgument> WithParamsAsArray(
        IMethodSymbol constructor,
        IReadOnlyList<IrArgument> args
    )
    {
        if (constructor.Parameters is not [.., { IsParams: true }])
            return args;

        if (BuildsParamsAtCallSite(constructor))
            return args;

        var index = constructor.Parameters.Length - 1;

        if (args.Count == constructor.Parameters.Length && args[index].IsSpread)
            return [.. args.Take(index), args[index] with { IsSpread = false }];

        var skippedDefaults = constructor
            .Parameters.Skip(args.Count)
            .Take(Math.Max(0, index - args.Count))
            .Select(parameter => new IrArgument(BuildDefaultArgument(parameter)));

        return
        [
            .. args.Take(index),
            .. skippedDefaults,
            new IrArgument(new IrArrayLiteral([.. args.Skip(index).Select(a => a.Value)])),
        ];
    }

    /// <summary>
    /// Lowers an explicit or implicit <c>new</c>. A construction a target may
    /// route through the resolved overload's factory
    /// (<see cref="DispatchedConstructorCalls.ConstructionTarget"/>) takes
    /// Roslyn's bound arguments; every other one takes its source arguments.
    /// </summary>
    private IrExpression ExtractCreation(BaseObjectCreationExpressionSyntax creation) =>
        TryExtractDynamicCreation(creation)
        ?? TryExtractDelegateCreation(creation)
        ?? ExtractTypedCreation(creation);

    /// <summary>
    /// A construction through the constructor Roslyn resolved, or through the
    /// dispatcher when it resolved none (a late-bound one included).
    /// </summary>
    private IrExpression ExtractTypedCreation(BaseObjectCreationExpressionSyntax creation)
    {
        var ctorSymbol = _semantic.GetSymbolInfo(creation).Symbol as IMethodSymbol;
        var bound = TryBindToResolvedOverload(creation, ctorSymbol);
        var args = bound?.Arguments ?? ExtractSourceArguments(creation.ArgumentList, ctorSymbol);

        ReportTupleValueLookup(creation, ctorSymbol);

        var typeSymbol = _semantic.GetTypeInfo(creation).Type;

        if (typeSymbol is ITypeParameterSymbol tp && _context.ReifiedTypeAnalysis.IsEnabled)
            return new IrNewExpression(MapTypeParameterWithScope(tp, creation), []);

        if (ZeroValueConstructionOf(creation, ctorSymbol) is { } zeroValue)
            return zeroValue;

        if (CancellationTokenConstructionOf(creation, ctorSymbol) is { } token)
            return token;

        ReportUnmodeledBclMember(creation, ctorSymbol);

        var type = typeSymbol is not null
            ? IrTypeRefMapper.Map(typeSymbol, _originResolver, _target)
            : new IrUnknownTypeRef();

        return BuildNewExpression(type, args, typeSymbol, creation, bound?.Overload);
    }

    private static int? ExpandedParamsIndexOf(
        IMethodSymbol? symbol,
        IReadOnlyList<IrArgument> args
    ) =>
        symbol is { Parameters: [.., { IsParams: true, Type: IArrayTypeSymbol }] }
        && !(
            args.Count == symbol.Parameters.Length
            && (args[^1].IsSpread || args[^1].Value is IrLiteral { Kind: IrLiteralKind.Null })
        )
            ? symbol.Parameters.Length - 1
            : null;

    private static bool HasNamedArgument(IReadOnlyList<IrArgument> args) =>
        args.Any(argument => argument.Name is not null);

    /// <summary>
    /// <paramref name="args"/> as <paramref name="method"/> receives them:
    /// <see cref="NormalizeArguments">normalized</see> when one is named,
    /// unchanged when none is or the method did not resolve.
    /// </summary>
    private IReadOnlyList<IrArgument> InParameterOrder(
        IReadOnlyList<IrArgument> args,
        IMethodSymbol? method
    ) => method is not null && HasNamedArgument(args) ? NormalizeArguments(args, method) : args;

    /// <summary>
    /// The construction bound to the factory of the overload Roslyn resolved
    /// (<see cref="DispatchedConstructorCalls.ConstructionTarget"/>), or
    /// <c>null</c> when it keeps its source arguments and the dispatcher.
    /// </summary>
    private BoundOverloadCall? TryBindToResolvedOverload(
        BaseObjectCreationExpressionSyntax creation,
        IMethodSymbol? ctorSymbol
    ) =>
        DispatchedConstructorCalls.ConstructionTarget(ctorSymbol, _context) is { } target
            ? ExtractBoundCall(_semantic.GetOperation(creation), target)
            : null;

    private List<IrArgument> ExtractSourceArguments(
        ArgumentListSyntax? argumentList,
        IMethodSymbol? ctorSymbol
    )
    {
        var args = argumentList?.Arguments.Select(ExtractArgument).ToList() ?? [];
        ApplyParamsSpread(args, ctorSymbol, argumentList?.Arguments ?? default);

        return args;
    }

    /// <summary>
    /// Shared tail for explicit and implicit object creations. When the target
    /// type is tagged <c>[PlainObject]</c> we pre-compute the constructor's
    /// parameter names so the TS bridge can emit an object literal keyed by
    /// name (the shape <c>[PlainObject]</c> expects), mirroring the legacy
    /// <c>ObjectCreationHandler.CreatePlainObjectLiteral</c> behavior.
    /// </summary>
    private IrExpression BuildNewExpression(
        IrTypeRef type,
        IReadOnlyList<IrArgument> args,
        ITypeSymbol? typeSymbol,
        ExpressionSyntax creationSyntax,
        IrSelectedOverload? overload = null
    )
    {
        var isPlainObject =
            typeSymbol is INamedTypeSymbol named && SymbolHelper.HasPlainObject(named);
        var isJsTuple =
            typeSymbol is INamedTypeSymbol jsTupleNamed && SymbolHelper.HasJsTuple(jsTupleNamed);
        IReadOnlyList<string>? parameterNames = null;
        var ctor = _semantic.GetSymbolInfo(creationSyntax).Symbol as IMethodSymbol;

        if (isPlainObject && ctor is not null && ctor.Parameters.Length > 0)
            parameterNames = ctor.Parameters.Select(p => p.Name).ToList();

        // When the caller mixed named arguments into the list, reorder them
        // into the constructor's parameter order and fill any skipped spots
        // with the parameter's default value. This gives backends that can't
        // express named arguments (TypeScript) a positional list that still
        // behaves like the source, while backends that can (Dart) keep the
        // name on each IrArgument and render `name: value`. A construction
        // bound to its resolved overload is already positional, without names.
        if (overload is null)
        {
            args = WithCallerArgumentExpressions(
                _semantic.GetOperation(creationSyntax),
                InParameterOrder(args, ctor),
                ctor
            );
        }

        var sourceArgs = args;

        var chain =
            isPlainObject && ctor is not null ? TryResolvePlainObjectChain(ctor, args) : null;

        if (chain is not null)
        {
            args = chain.Arguments;
            parameterNames = chain.Target.Parameters.Select(p => p.Name).ToList();
        }

        if (isPlainObject && (chain?.Target ?? ctor) is { } plainObjectConstructor)
            args = WithParamsAsArray(plainObjectConstructor, args);

        var initializer = InitializerOf(creationSyntax);

        if (
            HonorsObjectArgsConstructors
            && ctor is not null
            && IrConstructorExtractor.HasObjectArgsSurface(ctor)
        )
        {
            var properties = _semantic.GetOperation(creationSyntax) is IObjectCreationOperation op
                ? ObjectArgsPropertiesFromOperation(op.Arguments)
                : BuildObjectArgsProperties(ctor, args);

            var objectArgsCreation = new IrNewExpression(
                type,
                [new IrArgument(new IrObjectLiteral(properties))],
                IsObjectArgsCtor: true
            )
            {
                HasUnreferencedConstructorTypeParameter =
                    Analysis.ReifiedSymbols.HasUnreferencedConstructorTypeParameter(ctor),
            };

            // The TypeScript `create` factory of an [ObjectArgs] constructor is called
            // on the closed class, which it then constructs.
            return ApplyInitializer(
                WithReifiedTypeArguments(objectArgsCreation, typeSymbol, creationSyntax),
                typeSymbol,
                initializer
            );
        }

        var keepsInitializer = RendersInitializerAsJsx(type, initializer);

        var initializers = keepsInitializer ? ExtractObjectInitializer(creationSyntax) : null;

        var exception = ExtractExceptionConstruction(ctor, args, creationSyntax);

        var creation = WithReifiedTypeArguments(
            new IrNewExpression(
                type,
                args,
                isPlainObject,
                parameterNames,
                IsJsTuple: isJsTuple,
                Initializers: initializers,
                ExternalImports: BuildImportedRenderableImports(typeSymbol),
                ExceptionConstruction: exception,
                Origin: BuildOrigin(ctor),
                TypeArguments: ConstructedTypeArguments(typeSymbol),
                Overload: overload
            )
            {
                EvaluationOrder = overload is null
                    ? ChainedOrNot(
                        chain,
                        ReportedConstructionOrderOf(creationSyntax, sourceArgs, exception)
                    )
                    : null,
                ExpandedParamsIndex = overload is null ? ExpandedParamsIndexOf(ctor, args) : null,
                HasUnreferencedConstructorTypeParameter =
                    Analysis.ReifiedSymbols.HasUnreferencedConstructorTypeParameter(ctor),
            },
            typeSymbol,
            creationSyntax
        );

        var constructed = chain?.Bind(BindExceptionArguments(creation))
            ?? BindExceptionArguments(creation);

        return keepsInitializer
            ? constructed
            : ApplyInitializer(constructed, typeSymbol, initializer);
    }

    /// <summary>
    /// Attaches to <paramref name="creation"/> the type arguments of a generic
    /// class with reified type parameters, which the construction closes the class
    /// over. Runs before an object initializer wraps the construction.
    /// </summary>
    private IrNewExpression WithReifiedTypeArguments(
        IrNewExpression creation,
        ITypeSymbol? typeSymbol,
        ExpressionSyntax creationSyntax
    )
    {
        if (
            typeSymbol is INamedTypeSymbol namedTarget
            && _context.ReifiedTypeAnalysis.ReifiedTypeArgumentsForNew(namedTarget, t =>
                MapTypeWithReifiedScope(t, creationSyntax)
            )
                is { } reifiedNewArgs
        )
        {
            return creation with { ReifiedTypeArguments = reifiedNewArgs };
        }

        return creation;
    }

    /// <summary>
    /// The source order to keep for a construction's arguments
    /// (<see cref="SourceOrderOf"/>), reporting <c>MS0001</c> when the
    /// target loses it. An exception construction that binds its arguments
    /// to temporaries evaluates them in that order on every target
    /// (<see cref="BindExceptionArguments"/>) and reports nothing.
    /// </summary>
    private IReadOnlyList<int>? ReportedConstructionOrderOf(
        ExpressionSyntax creationSyntax,
        IReadOnlyList<IrArgument> args,
        IrExceptionConstruction? exception
    )
    {
        var creation = _semantic.GetOperation(creationSyntax);

        return exception is { RequiresArgumentTemporaries: true }
            ? SourceOrderOf(creation, args)
            : ReportedSourceOrderOf(creation, args);
    }

    /// <summary>
    /// The role-ordered BCL exception lowering may reorder or drop arguments,
    /// so the side-effecting ones are bound first.
    /// </summary>
    private IrExpression BindExceptionArguments(IrNewExpression creation)
    {
        if (creation.ExceptionConstruction is not { RequiresArgumentTemporaries: true } exception)
            return creation;

        return BindArgumentsOnce(creation, bound =>
            bound with
            {
                ExceptionConstruction = exception with { RequiresArgumentTemporaries = false },
            }
        );
    }

    /// <summary>
    /// The type arguments of a constructed generic type
    /// (<c>Dictionary&lt;string, int&gt;</c> → <c>[string, int]</c>), which a
    /// declarative constructor mapping splices into its template; <c>null</c>
    /// for a non-generic type.
    /// </summary>
    private IReadOnlyList<IrTypeRef>? ConstructedTypeArguments(ITypeSymbol? typeSymbol) =>
        typeSymbol is INamedTypeSymbol { TypeArguments.Length: > 0 } generic
            ? generic
                .TypeArguments.Select(typeArgument =>
                    IrTypeRefMapper.Map(typeArgument, _originResolver, _target)
                )
                .ToList()
            : null;

    /// <summary>
    /// Evaluates the arguments of <paramref name="creation"/> once, in source
    /// order (its <see cref="IrNewExpression.EvaluationOrder"/> when named
    /// arguments set it apart from parameter order): each side-effecting
    /// argument is let-bound to a temporary (see <see cref="BindValueOnce"/>)
    /// and <paramref name="build"/> receives the construction with those
    /// arguments replaced, free to reorder or drop them.
    /// </summary>
    private IrExpression BindArgumentsOnce(
        IrNewExpression creation,
        Func<IrNewExpression, IrExpression> build
    )
    {
        var sourceOrder = creation.EvaluationOrder
            ?? Enumerable.Range(0, creation.Arguments.Count).ToList();

        // The temporaries carry the order from here on.
        var unordered = creation with { EvaluationOrder = null };

        return BindArgumentsFrom(unordered, sourceOrder, step: 0, build);
    }

    private IrExpression BindArgumentsFrom(
        IrNewExpression creation,
        IReadOnlyList<int> order,
        int step,
        Func<IrNewExpression, IrExpression> build
    )
    {
        if (step == order.Count)
            return build(creation);

        var index = order[step];

        return BindValueOnce(creation.Arguments[index].Value, bound =>
            BindArgumentsFrom(WithArgumentValue(creation, index, bound), order, step + 1, build)
        );
    }

    private static IrNewExpression WithArgumentValue(
        IrNewExpression creation,
        int index,
        IrExpression value
    ) =>
        creation with
        {
            Arguments = creation
                .Arguments.Select(
                    (argument, position) =>
                        position == index ? argument with { Value = value } : argument
                )
                .ToList(),
        };

    /// <summary>
    /// Classifies the arguments of a <c>new</c> of a BCL exception by
    /// constructor-parameter role (see <see cref="IrExceptionConstructionExtractor"/>),
    /// reporting a construction of one the target has no runtime class for
    /// (<see cref="ExceptionRuntimeClassReporter"/>). Returns <c>null</c> for
    /// every other construction.
    /// </summary>
    private IrExceptionConstruction? ExtractExceptionConstruction(
        IMethodSymbol? ctor,
        IReadOnlyList<IrArgument> args,
        ExpressionSyntax creationSyntax
    )
    {
        if (ctor is null)
            return null;

        var construction = IrExceptionConstructionExtractor.Extract(
            ctor,
            args,
            ctor.ContainingType,
            _target,
            (creationSyntax as BaseObjectCreationExpressionSyntax)?.ArgumentList,
            _semantic
        );

        if (construction is not null)
            _exceptionClassReporter.ReportConstruction(ctor.ContainingType, creationSyntax);

        return construction;
    }

    /// <summary>
    /// When the constructed type is an <em>imported</em> JSX renderable — it is
    /// JSX-renderable (FR-022) but neither a Metano component (does not derive
    /// from a <c>[JsxComponentBuilder]</c> base) nor a native intrinsic element
    /// (<c>[JsxNativeElement]</c>) — its <c>[Import]</c> module is threaded onto
    /// the IR so the backend's JSX lowering can resolve the capitalized tag to
    /// its npm module (<c>import { Route } from "solid-router"</c>) instead of a
    /// wrong intra-project component import. Returns <c>null</c> for every other
    /// construction (components resolve their import from the declaring type;
    /// native elements emit a lowercase intrinsic tag that needs no import).
    /// </summary>
    private static IReadOnlyList<IrExternalImport>? BuildImportedRenderableImports(
        ITypeSymbol? typeSymbol
    )
    {
        if (typeSymbol is not INamedTypeSymbol named)
            return null;
        var isComponent = named.DerivesFromJsxComponentBuilder();
        var isNative = SymbolHelper.GetJsxNativeElementTag(named) is not null;
        if (isComponent || isNative || !SymbolHelper.IsJsxRenderable(named))
            return null;
        if (SymbolHelper.GetImport(named) is not { } import)
            return null;
        return [new IrExternalImport(import.Name, import.From, import.AsDefault, import.Version)];
    }

    /// <summary>
    /// Reads the object-initializer clause of an object creation
    /// (<c>new T { Member = value, ... }</c>) into an ordered list of
    /// <see cref="IrMemberInit"/>. Returns <c>null</c> when the creation has no
    /// initializer (preserving the prior behavior for every existing call
    /// site) or when the clause is a collection initializer rather than an
    /// object initializer. Each <see cref="AssignmentExpressionSyntax"/>'s
    /// left identifier resolves to the assigned member symbol so the
    /// <c>[Name]</c> override is captured as <see cref="IrMemberInit.EmittedName"/>;
    /// the right side is lowered through the normal expression path.
    /// </summary>
    private IReadOnlyList<IrMemberInit>? ExtractObjectInitializer(ExpressionSyntax creationSyntax)
    {
        var initializer = creationSyntax switch
        {
            ObjectCreationExpressionSyntax oc => oc.Initializer,
            ImplicitObjectCreationExpressionSyntax ioc => ioc.Initializer,
            _ => null,
        };
        if (initializer is null || !initializer.IsKind(SyntaxKind.ObjectInitializerExpression))
            return null;

        var inits = new List<IrMemberInit>();
        foreach (var expression in initializer.Expressions)
        {
            if (expression is not AssignmentExpressionSyntax assign)
                continue;
            var memberName = assign.Left switch
            {
                IdentifierNameSyntax id => id.Identifier.ValueText,
                _ => assign.Left.ToString(),
            };
            var memberSymbol = _semantic.GetSymbolInfo(assign.Left).Symbol;
            var emittedName = memberSymbol is not null
                ? SymbolHelper.GetNameOverride(
                    memberSymbol,
                    Metano.Annotations.TargetLanguage.TypeScript
                )
                : null;
            var isChildrenSlot = memberSymbol is not null && memberSymbol.IsJsxChildrenSlot();
            inits.Add(
                new IrMemberInit(memberName, emittedName, Extract(assign.Right), isChildrenSlot)
            );
        }
        return inits;
    }

    private static List<(string Name, IrExpression Value)> BuildObjectArgsProperties(
        IMethodSymbol target,
        IReadOnlyList<IrArgument> orderedArgs
    )
    {
        var properties = new List<(string Name, IrExpression Value)>();
        for (var i = 0; i < target.Parameters.Length && i < orderedArgs.Count; i++)
        {
            var argument = orderedArgs[i];
            if (
                target.Parameters[i].HasExplicitDefaultValue
                && argument.Value is IrLiteral literal
                && IsLiteralEqualToDefault(literal, target.Parameters[i].ExplicitDefaultValue)
            )
                continue;
            properties.Add((target.Parameters[i].Name, argument.Value));
        }
        return properties;
    }

    /// <summary>
    /// Expands a mixed positional + named argument list into strict positional
    /// order against the target method's parameters. Unnamed arguments past
    /// the last parameter are the further elements of an expanded
    /// <c>params</c> call.
    /// </summary>
    private IReadOnlyList<IrArgument> NormalizeArguments(
        IReadOnlyList<IrArgument> args,
        IMethodSymbol target
    )
    {
        var byName = args.Where(a => a.Name is not null).ToDictionary(a => a.Name!, a => a);

        var bound = target.Parameters.SelectMany(
            (parameter, position) => ArgumentsBoundTo(parameter, position, args, byName)
        );

        return [.. bound, .. args.Skip(target.Parameters.Length).Where(a => a.Name is null)];
    }

    /// <summary>
    /// What a call passes to <paramref name="parameter"/>: the unnamed
    /// argument at its position (C# only lets a named argument precede it
    /// when that one is in position), else the argument named after it, else
    /// its default (<see cref="BuildDefaultArgument"/>) — nothing for an
    /// omitted <c>params</c> parameter.
    /// </summary>
    private IEnumerable<IrArgument> ArgumentsBoundTo(
        IParameterSymbol parameter,
        int position,
        IReadOnlyList<IrArgument> args,
        Dictionary<string, IrArgument> byName
    )
    {
        if (position < args.Count && args[position].Name is null)
            return [args[position]];

        if (byName.TryGetValue(parameter.Name, out var named))
            return [named];

        return parameter.IsParams
            ? []
            :
            [
                new IrArgument(
                    BuildDefaultArgument(parameter),
                    Type: IrTypeRefMapper.Map(parameter.Type, _originResolver, _target)
                ),
            ];
    }

    private IrExpression BuildDefaultArgument(IParameterSymbol parameter)
    {
        if (parameter.HasExplicitDefaultValue)
            return BuildLiteralForDefault(parameter.ExplicitDefaultValue, parameter.Type);

        // An [Optional] parameter with no explicit default receives
        // default(T), as C# passes it (#449); the declaration has no default
        // of its own to apply.
        return DefaultOrMarker(parameter.Type);
    }

    /// <summary>
    /// What a parameter whose declared default is <c>null</c> receives when a
    /// call skips it: <c>null</c> for a reference or nullable type; for a
    /// non-nullable struct (<c>Point p = default</c>) its default value, or
    /// the omitted marker when none is spelled, so the callee's own default
    /// applies.
    /// </summary>
    private IrExpression NullDefaultOf(ITypeSymbol type) =>
        IsNonNullableValueType(type)
            ? DefaultOf(type) ?? OmittedArgument()
            : new IrLiteral(null, IrLiteralKind.Null);

    private IrExpression BuildLiteralForDefault(object? value, ITypeSymbol type)
    {
        if (value is null)
            return NullDefaultOf(type);

        // Enums surface their underlying numeric constant in
        // ExplicitDefaultValue. Translate back to a member access on the enum
        // type so the backend lowering prints `Priority.Medium` rather than a
        // raw `1`.
        if (type is INamedTypeSymbol { TypeKind: TypeKind.Enum } enumType)
        {
            var member = DefaultValueLiterals.FindEnumMember(enumType, value);

            if (member is not null)
                return new IrMemberAccess(
                    TypeReferenceTo(enumType),
                    member.Name,
                    BuildOrigin(member)
                );
        }
        return value switch
        {
            bool b => new IrLiteral(b, IrLiteralKind.Boolean),
            string s => new IrLiteral(s, IrLiteralKind.String),
            char c => new IrLiteral(c, IrLiteralKind.Char),
            long l => new IrLiteral(l, IrLiteralKind.Int64),
            // A ulong default stays opaque (Default) until the 64-bit slice
            // that gives it a literal, so the shipped output is unchanged.
            int i => new IrLiteral(i, IrLiteralKind.Int32),
            double d => new IrLiteral(d, IrLiteralKind.Float64),
            float f => new IrLiteral(f, IrLiteralKind.Float64),
            _ => new IrLiteral(value, IrLiteralKind.Default),
        };
    }

    private IrTypeRef ExtractTargetType(CastExpressionSyntax cast)
    {
        var info = _semantic.GetTypeInfo(cast.Type).Type;

        return info is not null ? MapTypeWithReifiedScope(info, cast.Type) : new IrUnknownTypeRef();
    }

    /// <summary>
    /// C# has no runtime cast — TS is structurally typed and every numeric is
    /// just <c>number</c> or <c>bigint</c>. A numeric cast the targets must
    /// render becomes an <see cref="IrNumericConversion"/> (a floating-point
    /// value to a narrow integer, a narrowing between two integers of 32
    /// bits or fewer, and every cast into or out of a 64-bit
    /// integer or a <c>BigInteger</c>, spec 012 FR-003, FR-074, and a
    /// <c>decimal</c> read as a <c>double</c> or <c>float</c>); a constant one
    /// folds. A <c>decimal</c> to a 32-bit or narrower integer also becomes a
    /// numeric conversion, truncating and checking in every context, which
    /// each target renders (#604). All other casts collapse to the inner
    /// expression.
    /// </summary>
    private IrExpression ExtractCast(CastExpressionSyntax cast)
    {
        var sourceType = _semantic.GetTypeInfo(cast.Expression).Type;
        var targetType = _semantic.GetTypeInfo(cast).Type;

        if (
            targetType is not null
            && ExplicitTupleLiteralConversion(cast, targetType) is { } literal
        )
            return literal;

        var inner = Extract(cast.Expression);

        if (sourceType is null || targetType is null)
            return new IrCastExpression(inner, ExtractTargetType(cast));

        if (TryExtractDynamicCast(cast, inner, sourceType, targetType) is { } dynamicCast)
            return dynamicCast;

        if (TryExtractUserCast(cast, inner, sourceType, targetType) is { } user)
            return user;

        ReportImmutableAsMutableInterface(cast, sourceType, targetType);

        if (
            !IsImmutableCollection(sourceType)
            && IsSetOrDictionaryInterface(targetType)
            && ReportsImmutableTestedAsMutableInterface(cast, targetType, sourceType)
        )
            return new IrUnsupportedExpression(cast.Kind().ToString())
            {
                ResultType = MapElementType(targetType),
            };

        if (
            !_context.KeepsNativeCollections
            && TryExtractListInterfaceCast(cast, inner, sourceType, targetType) is { } listInterface
        )
            return listInterface;

        var unwrapsNullable = IsNullableUnwrapCast(cast, sourceType, targetType);

        if (unwrapsNullable)
        {
            inner = ValueOrThrowWhenMissing(cast.Expression, inner);
            sourceType = sourceType.UnwrapNullableValueType();
        }

        if (LowerNumericCast(cast, inner, sourceType, targetType, unwrapsNullable) is { } numeric)
            return numeric;

        if (ExplicitTupleConversion(cast, inner, sourceType, targetType) is { } tuple)
            return tuple;

        if (ExplicitBoxOf(cast, inner, sourceType, targetType) is { } box)
            inner = box;

        return new IrCastExpression(
            inner,
            ExtractTargetType(cast),
            ReferenceConversion: ReferenceConversionOf(cast, targetType)
        );
    }
}

/// <summary>
/// Placeholder for expressions that the extractor doesn't yet understand. Backends
/// can either produce a visible <c>TODO</c> in the output or fall back to the
/// legacy source-to-target pipeline for the surrounding body.
/// </summary>
public sealed record IrUnsupportedExpression(string Kind) : IrExpression
{
    /// <summary>Locals declared by rejected out arguments, kept for source scoping.</summary>
    public IReadOnlyList<IrOutLocalDeclaration> DeclaredOutLocals { get; init; } = [];

    /// <summary>The expected result type of rejected source code, so unreachable uses remain typed.</summary>
    public IrTypeRef? ResultType { get; init; }

    /// <summary>
    /// When set, the placeholder stands for a delegate of that many parameters: a function that
    /// throws when invoked, not where it is written. <see cref="ResultType"/> is the delegate type.
    /// </summary>
    public int? ThunkArity { get; init; }
}
