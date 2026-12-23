using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Metano.Annotations;
using Metano.Compiler.Analysis;
using Metano.Compiler.Diagnostics;
using Metano.Compiler.Extraction;
using Metano.Compiler.IR;
using Metano.Compiler.Mappings;
using Metano.Compiler.TypeScript.Analysis;
using Metano.Compiler.TypeScript.AST;
using Metano.Compiler.TypeScript.Parenthesization.Templates;
using Metano.Compiler.TypeScript.Transformation;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// Converts target-agnostic <see cref="IrExpression"/> nodes into TypeScript AST
/// expressions. Handles the subset of IR the current extractors produce; unsupported
/// kinds fall through to a <see cref="TsIdentifier"/> carrying a <c>/* TODO */</c>
/// comment so the generated file remains syntactically valid.
/// </summary>
public static partial class IrToTsExpressionBridge
{
    /// <summary>
    /// The expression-tree names of the 64-bit types, read by
    /// <c>metano-runtime</c>'s <c>expr-tree-visitor.ts</c>
    /// (<c>INT64_TYPE_NAME</c> / <c>UINT64_TYPE_NAME</c>).
    /// </summary>
    private const string ExprTreeInt64TypeName = "System.Int64";

    private const string ExprTreeUInt64TypeName = "System.UInt64";

    /// <summary>The <c>metano-runtime</c> helper backing a C# <c>int</c> remainder that can throw.</summary>
    private const string IntegerRemainderHelper = "intRem";

    /// <summary>The <c>metano-runtime</c> helper backing C# integer division.</summary>
    private static readonly string IntegerDivisionHelper =
        IrRuntimeRequirementToTsImport.ImportedNameOf("IntegerDivision");

    /// <summary>The <c>metano-runtime</c> helper backing C# record value equality.</summary>
    private static readonly string ValueEqualityHelper =
        IrRuntimeRequirementToTsImport.ImportedNameOf("ValueEquals");

    /// <summary>The <c>metano-runtime</c> helper backing C# tuple value equality.</summary>
    private static readonly string TupleEqualityHelper =
        IrRuntimeRequirementToTsImport.ImportedNameOf("TupleEquals");

    /// <summary>
    /// The parameters of the arrow that evaluates a construction's arguments
    /// in C#'s order (<c>$arg0</c>): local to the arrow, and no C# identifier
    /// contains a <c>$</c>, so they shadow no user name.
    /// </summary>
    private const string BoundArgumentPrefix = "$arg";

    /// <summary>
    /// The parameter an out-of-order argument list binds a side-effecting
    /// receiver to: not a valid C# identifier, so it cannot collide with a
    /// lowered binding.
    /// </summary>
    private const string ReceiverArgumentPrefix = "$recv";

    /// <summary>
    /// Maps an IR expression to TS. When <paramref name="bclRegistry"/> is provided,
    /// member accesses and calls consult <see cref="IrToTsBclMapper"/> first and
    /// fall back to the raw lowering when no entry matches. Without a registry the
    /// bridge emits raw <c>receiver.member</c> / <c>receiver.method(args)</c>.
    /// </summary>
    internal static TsExpression Map(IrExpression expression, IrToTsBridgeContext context) =>
        context.ShadowedImports.IsEmpty || expression is IrIdentifier
            ? MapUnshadowed(expression, context)
            : AliasedIfShadowed(MapUnshadowed(expression, context), context);

    /// <summary>
    /// A read of an imported binding a constructor parameter or local shadows,
    /// spelled under its alias (<see cref="IrToTsBridgeContext.ShadowedImports"/>):
    /// a module export or a cross-package export. A bare identifier is a local
    /// as often as an import, so only a flattened module member is aliased as
    /// one (<see cref="AliasedModuleMemberIfShadowed"/>).
    /// </summary>
    private static TsExpression AliasedIfShadowed(
        TsExpression lowered,
        IrToTsBridgeContext context
    ) =>
        ImportedNameOf(lowered) is { } name
        && context.ShadowedImports.TryGetValue(name, out var alias)
            ? new TsAliasedReference(lowered, name, alias)
            : lowered;

    private static string? ImportedNameOf(TsExpression lowered) =>
        lowered switch
        {
            TsModuleExportReference export => export.Name,
            TsTypeReference packageExport => packageExport.Name,
            _ => null,
        };

    /// <summary>
    /// The flattened module member <paramref name="reference"/> (a bare
    /// containerless function or variable, or a module export) under its alias
    /// when a constructor parameter or local shadows its name.
    /// </summary>
    private static TsExpression AliasedModuleMemberIfShadowed(
        TsExpression reference,
        IrToTsBridgeContext context
    ) =>
        reference is TsIdentifier { Name: var name }
        && context.ShadowedImports.TryGetValue(name, out var alias)
            ? new TsAliasedReference(reference, name, alias)
            : AliasedIfShadowed(reference, context);

    private static TsExpression MapUnshadowed(IrExpression expression, IrToTsBridgeContext context)
    {
        if (
            NeedsStaticCallGuard(expression.BoundStaticCall)
            && expression.BoundStaticCall!.MaterializedCall is { } materialized
        )
            return Map(
                materialized with
                {
                    BoundStaticCall = expression.BoundStaticCall with
                    {
                        MaterializedCall = null,
                        EvaluationOrder = materialized.BoundStaticCall?.EvaluationOrder,
                    },
                },
                context
            );

        // JSX-producing expressions (a JSX-renderable `new`, a `Solid.For(...)`
        // helper, or a `Text(...)` builder) lower through the single JSX-producer
        // entry point regardless of position. This catches a bare
        // `Render() => Solid.For(items, …)` return that never passes through
        // LowerChild — without it the call would emit as a raw function call.
        if (IrToTsJsxBridge.TryLowerJsxProducer(expression, context) is { } jsx)
            return jsx;

        return IrToTsIntegerOverflowBridge.WithOperandsItReduces(expression) switch
        {
            IrLiteral lit => EnumValueAssertion.Wrap(
                MapLiteral(
                    lit.EnumConversionType is { } enumType
                        ? TsEnumRepresentation.Constant(lit, enumType)
                        : lit,
                    context
                ),
                lit.EnumConversionType
            ),
            IrIdentifier id when context.BoundElements.TryGetValue(id.Name, out var element) =>
                element,
            IrIdentifier id => new TsIdentifier(IrToTsNamingPolicy.ToLocalName(id.Name)),
            IrTypeReference tr => ClosedSelfLowering.RuntimeClassValue(
                MapTypeReference(tr),
                context.ClosedSelf
            ),
            IrIndexerUpdateExpression update => MapIndexerUpdate(
                update,
                context,
                isStatement: false
            ),
            IrFromEndElementAccess fromEnd => MapFromEndRead(fromEnd, context),
            IrArrayToCollectionConversion conversion => MapAdoptedArray(conversion, context),
            IrListInterfaceCast cast => MapListInterfaceCast(cast, context),
            IrCollectionInitialization initialization => MapCollectionInitialization(
                initialization,
                context
            ),
            IrThisExpression => ClosedSelfLowering.ThisValue(context),
            IrBaseExpression => new TsIdentifier("super"),
            IrMemberAccess ma => MapMemberAccess(ma, context),
            IrElementAccess ea => MapElementAccess(ea, context),
            IrDynamicMemberAccess access => IrToTsDynamicBridge.MapMemberAccess(access, context),
            IrDynamicInvocation invocation => IrToTsDynamicBridge.MapInvocation(
                invocation,
                context
            ),
            IrDynamicIndexerAccess indexer => IrToTsDynamicBridge.MapIndexerAccess(
                indexer,
                context
            ),
            IrDynamicNumericConversion conversion => IrToTsDynamicBridge.MapNumericConversion(
                conversion,
                context
            ),
            IrSliceExpression slice => MapSlice(slice, context),
            // An optional call (`handler?.(x)`) yields `undefined` for a null
            // delegate; read as a value it becomes the C# `null`.
            IrCallExpression { IsOptional: true } call => NormalizedToNull(
                InlinedSpreadLiterals(MapCall(call, context))
            ),
            IrCallExpression call => InlinedSpreadLiterals(MapCall(call, context)),
            IrRuntimeHelperCall helper => MapRuntimeHelperCall(helper, context),
            IrEventSubscription subscription => MapEventSubscription(subscription, context),
            IrBaseObjectMemberCall baseCall => MapBaseObjectMemberCall(baseCall, context),
            IrNewExpression ne => InlinedSpreadLiterals(MapNewExpression(ne, context)),
            IrBinaryExpression bin => EnumValueAssertion.Wrap(
                MapBinary(bin, context),
                bin.EnumResultType
            ),
            IrUnaryExpression un when un.IsPrefix => EnumValueAssertion.Wrap(
                new TsUnaryExpression(
                    PrefixOperatorToken(un.Operator),
                    MapMutatedOperand(un, context)
                ),
                un.EnumResultType
            ),
            IrUnaryExpression un => EnumValueAssertion.Wrap(
                new TsPostfixUnaryExpression(
                    MapMutatedOperand(un, context),
                    PostfixOperatorToken(un.Operator)
                ),
                un.EnumResultType
            ),
            IrConditionalExpression { AsTarget: not null } asCast => MapAsCast(asCast, context),
            IrGetTypeExpression getType => MapGetType(getType, context),
            IrTypeOfExpression typeOf => MapTypeOf(typeOf, context),
            IrReifiedDefaultExpression reifiedDefault => MapReifiedDefault(reifiedDefault, context),
            IrConditionalExpression cond => new TsConditionalExpression(
                Map(cond.Condition, context),
                Map(cond.WhenTrue, context),
                Map(cond.WhenFalse, context)
            ),
            IrAwaitExpression aw => new TsAwaitExpression(Map(aw.Expression, context)),
            IrCastExpression { TargetType: OutResultTypeRef } cast => MapOutResultAssertion(
                cast,
                context
            ),
            IrCastExpression cast => MapCast(cast, context),
            IrNumericConversion conversion => EnumValueAssertion.Wrap(
                IrToTsNumericConversionBridge.Map(conversion, Map(conversion.Operand, context)),
                conversion.To.IsEnum ? conversion.CastType : null
            ),
            IrIntegerOverflow overflow => EnumValueAssertion.OfReduced(overflow, reduced =>
                IrToTsIntegerOverflowBridge.Map(reduced, value => Map(value, context))
            ),
            IrUserOperatorApplication application => IrToTsUserOperatorBridge.MapApplication(
                application,
                context
            ),
            IrUserOperatorStore store => Map(store.ReadModifyWrite, context),
            IrUserConversion userConversion => IrToTsUserOperatorBridge.MapConversion(
                userConversion,
                context
            ),
            IrLambdaExpression lambda => MapLambda(lambda, context),
            IrStringInterpolation interp => MapStringInterpolation(interp, context),
            IrIsPatternExpression isPattern => MapIsPattern(isPattern, context),
            IrSwitchExpression sw => MapSwitchExpression(sw, context),
            IrWithExpression w => MapWithExpression(w, context),
            IrArrayCreation creation => MapArrayCreation(creation, context),
            IrArrayLiteral arr => MapArrayLiteral(arr, context),
            IrTupleLiteral tuple => MapTupleLiteral(tuple, context),
            IrTupleEqualityExpression equality => MapTupleEquality(equality, context),
            IrSpreadExpression spread => MapSpread(spread, context),
            IrTemplateExpression tpl => MapTemplate(tpl, context),
            IrYieldExpression ye => new TsIdentifier(
                ye.Value is not null ? $"yield {FormatInner(ye.Value)}" : "yield"
            ),
            IrObjectLiteral obj => new TsObjectLiteral(
                obj.Properties.Select(p => new TsObjectProperty(p.Name, Map(p.Value, context)))
                    .ToList()
            ),
            IrThrowExpression th => ThrowFromExpression(Map(th.Expression, context)),
            IrLinqChain chain => MapLinqChain(chain, context),
            IrLetExpression let => TryMapBoundAsCast(let, context)
                ?? MapLetExpression(let, context),
            IrSequenceExpression sequence => MapSequence(sequence, context),
            IrOutArgumentCall outCall => MapOutArgumentCall(outCall, context),
            IrNullConditionalAccess access => MapNullConditionalAccess(access, context),
            IrConditionalReceiver => CurrentConditionalReceiver().Reference,
            IrUnsupportedExpression u => MapUnsupported(u),
            IrInlineCodeExpression inlineCode => IrToTsInlineCodeBridge.MapExpression(
                inlineCode,
                context
            ),
            IrUnsafeCastExpression unsafeCast => IrToTsInlineCodeBridge.MapUnsafeCast(
                unsafeCast,
                context
            ),
            IrAsDynamicExpression asDynamic => IrToTsInlineCodeBridge.MapAsDynamic(
                asDynamic,
                context
            ),
            IrBoxExpression box => IrToTsBoxingBridge.MapBox(box, context),
            IrUnboxExpression unbox => IrToTsBoxingBridge.MapUnbox(unbox, context),
            IrTextValue text => IrToTsBoxingBridge.MapTextValue(text, context),
            _ => DroppedExpression(expression),
        };
    }

    /// <summary>
    /// A node the bridge has no lowering for: its placeholder drops the
    /// expression, so it reports an error (W9-13).
    /// </summary>
    private static TsExpression DroppedExpression(IrExpression expression)
    {
        var kind = expression.GetType().Name;

        DroppedCodeDiagnostics.Report(
            $"The C# {DroppedCodeDiagnostics.ConstructName(expression)} is not supported by "
                + "the TypeScript target."
        );

        return new TsIdentifier($"/* TODO: {kind} */");
    }

    /// <summary>
    /// Binary expressions route through the generic lowering, with one
    /// special case: <c>dict[key] = value</c> on a
    /// <see cref="IrMapTypeRef"/> receiver must become
    /// <c>dict.set(key, value)</c> — JS <c>Map</c> has no indexer.
    /// Reads (<c>dict[key]</c>) are rewritten elsewhere to
    /// <c>dict.get(key)</c>.
    /// </summary>
    private static TsExpression MapBinary(IrBinaryExpression binary, IrToTsBridgeContext context)
    {
        if (NeedsStaticCallGuard(binary.BoundStaticCall))
            return MapStaticEquality(binary, context);

        var bin = IrToTsNumericConversionBridge.WithCharOperandsAsText(binary);

        if (IsIndexerStore(bin))
            return MapIndexerStore(bin, context, isStatement: false);

        if (
            IrToTsInt64OperatorBridge.TryMap(bin, operand => Map(operand, context)) is
            { } int64Operator
        )
            return int64Operator;

        if (bin.Operator is IrBinaryOp.IntegerDivide)
            return MapIntegerDivision(bin, context);

        if (IsThrowingIntegerRemainder(bin))
            return MapIntegerRemainder(bin, context);

        if (bin.Operator.IsBooleanLogic())
            return MapBooleanLogic(bin, context);

        if (
            bin is { Left: IrMemberAccess backedMember }
            && bin.Operator.IsAssignment()
            && context.ClassFields.TryBackingFieldWrite(backedMember) is { } backingField
        )
        {
            return new TsBinaryExpression(
                PerClassBackingFields.StorageAccess(backingField),
                OperatorTokenOf(bin),
                Map(bin.Right, context)
            );
        }

        if (
            bin is { Operator: IrBinaryOp.Assign, Left: IrMemberAccess initOnlyMember }
            && IsInitOnlyInitializerWrite(initOnlyMember)
        )
            return MapInitOnlyInitializerWrite(initOnlyMember, bin.Right, context);

        if (bin.Operator is IrBinaryOp.ValueEqual or IrBinaryOp.ValueNotEqual)
            return MapValueEquality(bin, context);

        if (bin.Operator is IrBinaryOp.DefaultEqual)
            return new TsCallExpression(
                new TsRuntimeHelperReference("defaultEquals"),
                [Map(bin.Left, context), Map(bin.Right, context)]
            );

        if (bin.Operator is IrBinaryOp.NullCoalescing)
            return MapNullCoalescing(bin, rightToleratesUndefined: false, context);

        var comparesWithLiteral = ComparesWithLiteral(bin);

        return new TsBinaryExpression(
            bin.Operator.IsAssignment()
                ? MapPlace(bin.Left, context, ReadsTarget(bin.Operator))
                : MapOperand(bin.Left, comparesWithLiteral, context),
            OperatorTokenOf(bin),
            MapOperand(bin.Right, comparesWithLiteral, context)
        );
    }

    /// <summary><c>receiver.name$add(handler)</c> / <c>receiver.name$remove(handler)</c>.</summary>
    private static TsExpression MapEventSubscription(
        IrEventSubscription subscription,
        IrToTsBridgeContext context
    ) =>
        Map(
            new IrCallExpression(
                new IrMemberAccess(
                    subscription.Receiver,
                    EventAccessorNames.Of(subscription.EventName, subscription.Kind)
                ),
                [new IrArgument(subscription.Handler)]
            ),
            context
        );

    /// <summary>A semantic runtime helper as a call of its <c>metano-runtime</c> export.</summary>
    private static TsCallExpression MapRuntimeHelperCall(
        IrRuntimeHelperCall helper,
        IrToTsBridgeContext context
    ) =>
        new(
            new TsRuntimeHelperReference(
                RuntimeHelperExports.ExportOf(helper.HelperName)
                    ?? throw new ArgumentOutOfRangeException(
                        nameof(helper),
                        helper.HelperName,
                        "Unmapped runtime helper."
                    )
            ),
            [.. helper.Arguments.Select(argument => Map(argument, context))]
        );

    /// <summary>
    /// The JS operator of <paramref name="bin"/>. C# shifts a <c>uint</c>
    /// logically with <c>&gt;&gt;</c>, where JS <c>&gt;&gt;</c> reads its
    /// operand as 32 signed bits, so a <c>uint</c> right shift is
    /// <c>&gt;&gt;&gt;</c> and its compound form <c>&gt;&gt;&gt;=</c>
    /// (spec 012 FR-076).
    /// </summary>
    private static string OperatorTokenOf(IrBinaryExpression bin) =>
        bin switch
        {
            { Operator: IrBinaryOp.RightShift, NumericKind: IrNumericKind.UInt32 } =>
                BinaryOperatorToken(IrBinaryOp.UnsignedRightShift),
            { Operator: IrBinaryOp.RightShiftAssign, NumericKind: IrNumericKind.UInt32 } =>
                BinaryOperatorToken(IrBinaryOp.UnsignedRightShiftAssign),
            _ => BinaryOperatorToken(bin.Operator, bin.Left, bin.Right),
        };

    /// <summary>
    /// The operand of <c>++</c> / <c>--</c>; a get-only per-class property assigned inside
    /// its class's constructor (<c>P++</c>) increments the backing field, which has the
    /// setter C# lets the constructor skip.
    /// </summary>
    private static TsExpression MapMutatedOperand(
        IrUnaryExpression unary,
        IrToTsBridgeContext context
    )
    {
        if (unary.Operator is not (IrUnaryOp.Increment or IrUnaryOp.Decrement))
            return Map(unary.Operand, context);

        return
            unary.Operand is IrMemberAccess member
            && context.ClassFields.TryBackingFieldWrite(member) is { } backingField
            ? PerClassBackingFields.StorageAccess(backingField)
            : MapPlace(unary.Operand, context, readsElement: true);
    }

    /// <summary>
    /// A write to an <c>init</c>-only property through a receiver other than
    /// <c>this</c> / <c>base</c>, which C# allows only in an object
    /// initializer (see <see cref="IrMemberOrigin.IsInitOnly"/>).
    /// </summary>
    private static bool IsInitOnlyInitializerWrite(IrMemberAccess member) =>
        member is { Origin.IsInitOnly: true, Target: not (IrThisExpression or IrBaseExpression) };

    /// <summary>
    /// A store to an <c>init</c>-only property, which is declared <c>readonly</c>
    /// and so rejects a plain assignment outside the constructor: the receiver is
    /// asserted to a writable view of that one member,
    /// <c>(receiver as { member: typeof receiver.member }).member = value</c>, a
    /// direct store with no allocation (W13-1). A receiver a type query cannot
    /// name (an element read) keeps <c>Object.assign(receiver, { member: value })</c>.
    /// Both evaluate the receiver before the value and run a setter.
    /// </summary>
    private static TsExpression MapInitOnlyInitializerWrite(
        IrMemberAccess member,
        IrExpression value,
        IrToTsBridgeContext context
    )
    {
        var receiver = Map(member.Target, context);
        var name = AccessedMemberName(member);
        var stored = Map(value, context);

        if (EntityNameOf(receiver) is not { } entity)
            return new TsCallExpression(
                new TsPropertyAccess(new TsIdentifier("Object"), "assign"),
                [receiver, new TsObjectLiteral([new TsObjectProperty(name, stored)])]
            );

        var writable = new TsObjectType([
            new TsObjectTypeField(name, new TsTypeQuery($"{entity}.{name}")),
        ]);

        return new TsBinaryExpression(
            new TsPropertyAccess(new TsCastExpression(receiver, writable), name),
            "=",
            stored
        );
    }

    /// <summary>
    /// The dotted path <paramref name="expression"/> spells (<c>t</c>,
    /// <c>t.inner</c>), which a type query can name; <c>null</c> otherwise.
    /// </summary>
    private static string? EntityNameOf(TsExpression expression) =>
        expression switch
        {
            TsIdentifier identifier => identifier.Name,
            TsPropertyAccess access when EntityNameOf(access.Object) is { } owner =>
                $"{owner}.{access.Property}",
            _ => null,
        };

    /// <summary>
    /// An equality with a literal operand, where an <c>undefined</c> other
    /// operand compares exactly like <c>null</c>: loose <c>== null</c>
    /// matches both, and <c>=== 5</c> matches neither.
    /// </summary>
    private static bool ComparesWithLiteral(IrBinaryExpression bin) =>
        bin.Operator is IrBinaryOp.Equal or IrBinaryOp.NotEqual
        && (bin.Left is IrLiteral || bin.Right is IrLiteral);

    /// <summary>
    /// JS has no integer division: <c>7 / 2</c> is <c>3.5</c>. The runtime
    /// <c>intDiv</c> helper truncates toward zero like C# and throws on a zero
    /// divisor, where a bare <c>Math.trunc(a / b)</c> would yield
    /// <c>Infinity</c> or <c>NaN</c>.
    /// </summary>
    private static TsExpression MapIntegerDivision(
        IrBinaryExpression bin,
        IrToTsBridgeContext context
    ) =>
        new TsTemplate(
            $"{IntegerDivisionHelper}($0, $1)",
            Receiver: null,
            [Map(bin.Left, context), Map(bin.Right, context)]
        )
        {
            RuntimeImports = [IntegerDivisionHelper],
        };

    /// <summary>
    /// Whether <paramref name="bin"/> is an <c>int</c> or <c>uint</c>
    /// remainder whose divisor is not a constant other than <c>-1</c>: .NET
    /// throws for a zero divisor and for <c>int.MinValue % -1</c>, where
    /// JavaScript's <c>%</c> yields <c>NaN</c> or <c>0</c> (#695). A constant
    /// divisor (<c>i % 10</c>) keeps the native operator.
    /// </summary>
    private static bool IsThrowingIntegerRemainder(IrBinaryExpression bin) =>
        bin
            is {
                Operator: IrBinaryOp.Modulo,
                NumericKind: IrNumericKind.Int32 or IrNumericKind.UInt32
            }
        && !IsNonThrowingDivisor(bin.Right);

    private static bool IsNonThrowingDivisor(IrExpression divisor) =>
        divisor is IrLiteral { Value: int or uint } literal
        && Convert.ToInt64(literal.Value, CultureInfo.InvariantCulture) is not (0 or -1);

    private static TsExpression MapIntegerRemainder(
        IrBinaryExpression bin,
        IrToTsBridgeContext context
    ) =>
        new TsTemplate(
            $"{IntegerRemainderHelper}($0, $1)",
            Receiver: null,
            [Map(bin.Left, context), Map(bin.Right, context)]
        )
        {
            RuntimeImports = [IntegerRemainderHelper],
        };

    /// <summary>
    /// C#'s <c>&amp;</c>, <c>|</c> and <c>^</c> over <c>bool</c> operands.
    /// JS applies them to numbers, and TS rejects them on booleans (TS2447),
    /// while <c>&amp;&amp;</c> / <c>||</c> would skip the right operand. Each
    /// form evaluates both operands exactly once, left to right: <c>^</c> is
    /// inequality, and <c>&amp;</c> / <c>|</c> run the numeric operator over
    /// the operands' 0 / 1 values and convert the result back.
    /// </summary>
    private static TsExpression MapBooleanLogic(IrBinaryExpression bin, IrToTsBridgeContext context)
    {
        var left = Map(bin.Left, context);
        var right = Map(bin.Right, context);

        if (bin.Operator is IrBinaryOp.BooleanXor)
            return new TsBinaryExpression(left, "!==", right);

        var numericOperator = bin.Operator is IrBinaryOp.BooleanAnd ? "&" : "|";

        return new TsUnaryExpression(
            "!!",
            new TsBinaryExpression(
                new TsUnaryExpression("+", left),
                numericOperator,
                new TsUnaryExpression("+", right)
            )
        );
    }

    /// <summary>
    /// JS <c>===</c> compares references, where C# compares records by value.
    /// The runtime <c>valueEquals</c> helper is null-safe and delegates to the
    /// record's synthesized <c>equals</c>; calling it evaluates each operand
    /// exactly once, left to right.
    /// </summary>
    private static TsExpression MapValueEquality(
        IrBinaryExpression bin,
        IrToTsBridgeContext context
    )
    {
        var equality = new TsTemplate(
            $"{ValueEqualityHelper}($0, $1)",
            Receiver: null,
            [Map(bin.Left, context), Map(bin.Right, context)]
        )
        {
            RuntimeImports = [ValueEqualityHelper],
        };

        return bin.Operator is IrBinaryOp.ValueNotEqual
            ? new TsUnaryExpression("!", equality)
            : equality;
    }

    /// <summary>
    /// <c>...source</c>, or <c>...Array.from(source, (element) =&gt;
    /// converted)</c> when C# converts each spread element (<c>List&lt;long&gt;
    /// l = [.. ints]</c>): <c>Array.from</c> reads any iterable once and maps
    /// each element as it copies. A string spreads its UTF-16 code units, as
    /// C# does (<c>...s.split("")</c>): a string's own iterator yields code
    /// points.
    /// </summary>
    private static TsExpression MapSpread(IrSpreadExpression spread, IrToTsBridgeContext context)
    {
        var operand = Map(spread.Expression, context);
        var source = spread.Source is IrSpreadSource.String ? CodeUnitsOf(operand) : operand;

        if (spread.ElementConversion is not { } conversion)
            return new TsSpreadExpression(source);

        var convert = new TsArrowFunction(
            [new TsParameter(conversion.ElementName, null)],
            [new TsReturnStatement(Map(conversion.Converted, context))]
        );

        var mapped = new TsCallExpression(
            new TsPropertyAccess(new TsIdentifier("Array"), "from"),
            [source, convert]
        );

        return new TsSpreadExpression(mapped);
    }

    /// <summary>The UTF-16 code units of <paramref name="text"/>, each a one-unit string: <c>text.split("")</c>.</summary>
    private static TsCallExpression CodeUnitsOf(TsExpression text) =>
        new(new TsPropertyAccess(text, "split"), [new TsStringLiteral("")]);

    /// <summary>
    /// A C# tuple is a positional JS array. An array literal infers an array
    /// of the element union, so the literal is asserted to its tuple type to
    /// keep per-position types. A <c>null</c> element at a position the
    /// tuple type declares non-nullable (a reference element of an oblivious
    /// or <c>default</c> tuple, <c>(0, null)</c> as <c>(int, string)</c>) is
    /// asserted <c>null!</c>, since <c>null</c> is not comparable to it.
    /// </summary>
    private static TsExpression MapTupleLiteral(IrTupleLiteral tuple, IrToTsBridgeContext context)
    {
        var array = new TsArrayLiteral(
            tuple
                .Elements.Select(
                    (element, index) => Map(AssertedTupleElement(tuple, element, index), context)
                )
                .ToList()
        );

        return tuple.Type is { } type
            ? new TsCastExpression(array, IrToTsTypeMapper.Map(type))
            : array;
    }

    private static IrExpression AssertedTupleElement(
        IrTupleLiteral tuple,
        IrExpression element,
        int index
    ) =>
        element is IrLiteral { Kind: IrLiteralKind.Null }
        && tuple.Type?.Elements.ElementAtOrDefault(index) is { } elementType
        && elementType is not IrNullableTypeRef
            ? new IrUnaryExpression(IrUnaryOp.NonNullAssertion, element, IsPrefix: false)
            : element;

    /// <summary>
    /// A C# tuple lowers to a positional array, where a nested tuple and a C#
    /// array are indistinguishable — so the runtime <c>tupleEquals</c> alone
    /// would compare a nested tuple element by reference. When the tuple type
    /// has a tuple element (any depth, a nullable tuple element unwrapped),
    /// the call carries the element shape as a trailing argument: one entry
    /// per element, <c>null</c> for a non-tuple element, the nested shape for
    /// a tuple element (<c>[]</c> for a nested tuple without tuple elements
    /// of its own). A flat tuple keeps the bare two-argument call. Each
    /// operand lowers once, left first.
    /// </summary>
    private static TsExpression MapTupleEquality(
        IrTupleEqualityExpression equality,
        IrToTsBridgeContext context
    )
    {
        var operands = new List<TsExpression>
        {
            Map(equality.Left, context),
            Map(equality.Right, context),
        };

        if (ShapeOf(equality.TupleType) is { } shape)
            operands.Add(shape);

        var placeholders = string.Join(", ", operands.Select((_, index) => $"${index}"));

        return new TsTemplate($"{TupleEqualityHelper}({placeholders})", Receiver: null, operands)
        {
            RuntimeImports = [TupleEqualityHelper],
        };
    }

    /// <summary>
    /// The shape literal for <paramref name="tuple"/>'s elements, or
    /// <c>null</c> when no element (at any depth) is a tuple.
    /// </summary>
    private static TsArrayLiteral? ShapeOf(IrTupleTypeRef tuple)
    {
        if (!tuple.Elements.Any(IsTupleElement))
            return null;

        var entries = tuple.Elements.Select(ElementShapeOf).Cast<TsExpression>().ToList();

        return new TsArrayLiteral(entries);
    }

    private static TsExpression ElementShapeOf(IrTypeRef element) =>
        UnwrapNullable(element) is IrTupleTypeRef nested
            ? ShapeOf(nested) ?? new TsArrayLiteral([])
            : new TsLiteral("null");

    private static bool IsTupleElement(IrTypeRef element) =>
        UnwrapNullable(element) is IrTupleTypeRef;

    private static IrTypeRef UnwrapNullable(IrTypeRef element) =>
        element is IrNullableTypeRef { Inner: var inner } ? inner : element;

    private static TsExpression MapElementAccess(IrElementAccess ea, IrToTsBridgeContext context)
    {
        var target = MapNullTolerant(ea.Target, context);
        var index = AsArrayIndex(Map(ea.Index, context), ea.IndexKind);

        if (StoresThroughIndexer(ea.TargetType))
            return new TsCallExpression(new TsPropertyAccess(target, "get"), [index]);

        return CheckedElementRead(new TsElementAccess(target, index), ea.TargetType);
    }

    /// <summary>
    /// A write target (<c>a[i] = v</c>, <c>a[i] += v</c>, <c>a[i]++</c>, an
    /// <c>out</c> destination): an element access stays assignable, so
    /// <see cref="CheckedElementRead"/> does not turn it into an expression.
    /// An operation that reads the element first (a compound assignment other
    /// than <c>??=</c>, <c>++</c>, <c>--</c>) asserts it, as TypeScript
    /// allows (<c>a[i]! += v</c>). Any other expression maps as usual.
    /// </summary>
    private static TsExpression MapPlace(
        IrExpression place,
        IrToTsBridgeContext context,
        bool readsElement = false
    )
    {
        if (place is not IrElementAccess ea)
            return Map(place, context);

        if (StoresThroughIndexer(ea.TargetType))
            return Map(place, context);

        var element = MapUncheckedElementAccess(ea, context);

        return readsElement && !IsNullableElement(ea.TargetType)
            ? CheckedElementRead(element, ea.TargetType)
            : element;
    }

    /// <summary>
    /// Whether an element of a receiver of <paramref name="targetType"/> is
    /// read and written through <c>get</c> / <c>set</c>: a runtime collection
    /// (spec 011 FR-010) or a 2.x native <c>Map</c> (an 011h dictionary).
    /// </summary>
    private static bool StoresThroughIndexer(IrTypeRef? targetType) =>
        targetType is IrCollectionTypeRef or IrMapTypeRef;

    private static bool ReadsTarget(IrBinaryOp op) =>
        op is not (IrBinaryOp.Assign or IrBinaryOp.NullCoalescingAssign);

    private static bool IsNullableElement(IrTypeRef? collectionType) =>
        collectionType is IrArrayTypeRef { ElementType: IrNullableTypeRef };

    /// <summary>
    /// <c>a[i]</c> as JavaScript reads it, <c>undefined</c> past the end
    /// included: for a write target, and for a nullable element whose
    /// <c>undefined</c> reads like its <c>null</c> (the left of <c>??</c>,
    /// a comparison with <c>null</c>).
    /// </summary>
    private static TsExpression MapUncheckedElementAccess(
        IrElementAccess ea,
        IrToTsBridgeContext context
    ) =>
        new TsElementAccess(
            MapNullTolerant(ea.Target, context),
            AsArrayIndex(Map(ea.Index, context), ea.IndexKind)
        );

    /// <summary>
    /// The read of an array, list or string element typed as C# types it.
    /// Under <c>noUncheckedIndexedAccess</c> <c>a[i]</c> is
    /// <c>T | undefined</c>, which does not type-check where C# has a
    /// <c>T</c> (a throw replaces the missing element there): <c>a[i]!</c>
    /// for a <c>T</c> element, and <c>a[i] as T | null</c> for a nullable one,
    /// whose own <c>null</c> a <c>!</c> would strip from the type (#670). The
    /// nullable read is bare at run time: an out-of-range <c>undefined</c> is
    /// not turned into a <c>null</c> where .NET throws (#787).
    /// </summary>
    private static TsExpression CheckedElementRead(TsExpression read, IrTypeRef? collectionType) =>
        collectionType switch
        {
            IrArrayTypeRef { ElementType: IrNullableTypeRef element } => new TsCastExpression(
                read,
                IrToTsTypeMapper.Map(element)
            ),
            IrArrayTypeRef or IrPrimitiveTypeRef { Primitive: IrPrimitive.String } =>
                new TsPostfixUnaryExpression(read, "!"),
            _ => read,
        };

    /// <summary>
    /// <c>new Array&lt;T&gt;(length).fill(default)</c> for <c>new T[length]</c>;
    /// shareable defaults use fill; a reified default uses a runtime helper
    /// that creates mutable value defaults independently. A generic reference
    /// element keeps its type argument and asserts the C# null default to T.
    /// Concrete null defaults retain the existing erased array type argument.
    /// </summary>
    private static TsExpression MapArrayCreation(
        IrArrayCreation creation,
        IrToTsBridgeContext context
    )
    {
        if (creation.ElementDefault is IrReifiedDefaultExpression reified)
        {
            if (
                TypeParameterTsResolver.Resolve(reified.Type, context.TypeParameters)
                is not { } descriptor
            )
            {
                ExtractionDiagnostics.Report(
                    new MetanoDiagnostic(
                        MetanoDiagnosticSeverity.Error,
                        DiagnosticCodes.UnsupportedFeature,
                        $"Sized array default for type parameter '{reified.Type.Name}' has no runtime descriptor."
                    )
                );

                return MapUnsupported(
                    new IrUnsupportedExpression("ArrayCreationDefaultDescriptor")
                );
            }

            return new TsCallExpression(
                new TsRuntimeHelperReference("arrayWithDefaults"),
                [
                    CheckedArrayLength(
                        AsArrayIndex(Map(creation.Length, context), creation.LengthKind),
                        creation
                    ),
                    descriptor,
                ],
                TypeArguments: [ArrayElementType(creation)]
            );
        }

        var array = new TsNewExpression(
            new TsIdentifier("Array"),
            [
                CheckedArrayLength(
                    AsArrayIndex(Map(creation.Length, context), creation.LengthKind),
                    creation
                ),
            ],
            ArrayElementTypeArguments(creation)
        );

        return new TsCallExpression(
            new TsPropertyAccess(array, "fill"),
            [ArrayElementDefault(creation, context)]
        );
    }

    /// <summary>
    /// The length of <c>new T[length]</c>, through the runtime's
    /// <c>arrayLength</c> unless it is a non-negative constant: a negative
    /// length throws .NET's <c>OverflowException</c>, where
    /// <c>new Array(-1)</c> throws a <c>RangeError</c> (#651).
    /// </summary>
    private static TsExpression CheckedArrayLength(TsExpression length, IrArrayCreation creation) =>
        creation.LengthIsNonNegativeConstant
            ? length
            : new TsCallExpression(new TsRuntimeHelperReference("arrayLength"), [length]);

    private static IReadOnlyList<TsType>? ArrayElementTypeArguments(IrArrayCreation creation) =>
        creation.ElementDefault is IrLiteral { Kind: IrLiteralKind.Null }
        && creation.ElementType
            is not (IrTypeParameterRef or IrNullableTypeRef { Inner: IrTypeParameterRef })
            ? null
            : [ArrayElementType(creation)];

    /// <summary>The element type, through the <c>[ExportFromBcl]</c> overrides (<c>decimal</c> is <c>Decimal</c>).</summary>
    private static TsType ArrayElementType(IrArrayCreation creation) =>
        IrToTsTypeMapper.Map(creation.ElementType, IrToTsTypeMapper.BclOverrides);

    /// <summary>
    /// The shared slot value. An enum that declares no zero member defaults
    /// to a bare <c>0</c>, which is asserted to the enum type so the fill
    /// type-checks (<c>0 as Level</c>).
    /// </summary>
    private static TsExpression ArrayElementDefault(
        IrArrayCreation creation,
        IrToTsBridgeContext context
    )
    {
        var value = Map(creation.ElementDefault, context);

        var isBareEnumZero =
            creation.ElementType is IrNamedTypeRef
            && creation.ElementDefault is IrLiteral { Kind: IrLiteralKind.Int32 };

        var isGenericNull =
            creation is
            {
                ElementType: IrTypeParameterRef,
                ElementDefault: IrLiteral { Kind: IrLiteralKind.Null },
            };

        return isGenericNull
                ? new TsCastExpression(
                    new TsCastExpression(value, new TsNamedType("unknown")),
                    ArrayElementType(creation)
                )
            : isBareEnumZero ? new TsCastExpression(value, ArrayElementType(creation))
            : value;
    }

    /// <summary>
    /// An array index or length as the <c>number</c> JS arrays take:
    /// <c>Number(l)</c> for a 64-bit one, which is a <c>bigint</c> (spec 012
    /// FR-036); any other value as is.
    /// </summary>
    private static TsExpression AsArrayIndex(TsExpression value, IrNumericKind? kind) =>
        kind is not null ? Int64TsExpressions.Number(value) : value;

    /// <summary>
    /// <c>target.slice(start, end)</c> — the same half-open copy for JS arrays
    /// and strings. An absent start with a present end becomes <c>0</c>; an
    /// absent end is omitted so the slice runs to the end.
    /// </summary>
    private static TsExpression MapSlice(IrSliceExpression slice, IrToTsBridgeContext context) =>
        slice.StartFromEnd || slice.EndFromEnd
            ? MapFromEndSlice(slice, context)
            : new TsCallExpression(
                new TsPropertyAccess(MapNullTolerant(slice.Target, context), "slice"),
                MapSliceBounds(slice, context)
            );

    private static IReadOnlyList<TsExpression> MapSliceBounds(
        IrSliceExpression slice,
        IrToTsBridgeContext context
    ) =>
        (slice.Start, slice.End) switch
        {
            (null, null) => [],
            ({ } start, null) => [Map(start, context)],
            (null, { } end) => [new TsLiteral("0"), Map(end, context)],
            ({ } start, { } end) => [Map(start, context), Map(end, context)],
        };

    /// <summary>
    /// Placeholder for a construct the extractor already reported as MS0001:
    /// <c>throwError(new Error("…"))</c> (<see cref="ThrowFromExpression"/>)
    /// parses in any expression position, type-checks as <c>never</c>, and
    /// fails loudly if reached, with no closure.
    /// </summary>
    private static TsExpression MapUnsupported(IrUnsupportedExpression unsupported)
    {
        var failure = ThrowFromExpression(
            new TsNewExpression(
                new TsIdentifier("Error"),
                [new TsStringLiteral($"Unsupported expression: {unsupported.Kind}")]
            )
        );

        // A function with no parameters is assignable to every delegate signature.
        TsExpression placeholder = unsupported.ThunkArity is null
            ? failure
            : new TsArrowFunction([], [new TsReturnStatement(failure)]);

        return unsupported.ResultType is { } type
            ? new TsCastExpression(placeholder, IrToTsTypeMapper.Map(type))
            : placeholder;
    }

    private static TsExpression MapMemberAccess(IrMemberAccess ma, IrToTsBridgeContext context)
    {
        if (ma.IsBackingFieldAccess)
            return MapBackingFieldAccess(ma, context);

        if (
            IrToTsExceptionConstructionBridge.TryMapKeptBaseMessageRead(ma, context) is
            { } keptBaseMessage
        )
            return keptBaseMessage;

        // A method-group reference into a dispatched group renames the access
        // to the claimed fast path, keeping the receiver binding
        // (`b.addX.bind(b)`, spec 013 FR-018); a static one renames through
        // the same variable the containerless flatten reads, so a module
        // function stays bare.
        var groupFastPath = ma.Overload is { } groupOverload
            ? TsOverloadCallSites.MethodFastPathOf(groupOverload)
            : null;

        var memberName = groupFastPath ?? AccessedMemberName(ma);

        var receiverContext = context.CallTargetReportedByInvocation is null
            ? context
            : context with
            {
                CallTargetReportedByInvocation = null,
            };

        // `[Branded]` value read: the companion lowers the wrapper to
        // `T = primitive & { __brand }`, so the receiver already IS the
        // wrapped value — `id.Value` → `id`, `id.Value.Length` → `id.length`
        // (ADR-0005). The receiver is the value read, so it is not
        // null-tolerant.
        if (ma.Origin is { IsBrandedValueMember: true })
            return Map(ma.Target, receiverContext);

        var loweredTarget = ClosedSelfLowering.ProtectedReceiver(
            MapNullTolerant(ma.Target, receiverContext),
            ma,
            context.ClosedSelf
        );

        // `[JsTuple]` positional member read: `value.First` / `value.Second`
        // lowers to array-index access `value[0]` / `value[1]`. The element
        // index is the member's positional declaration order, resolved by the
        // extractor against the record's primary constructor.
        if (ma.Origin is { IsTupleElement: true, TupleIndex: >= 0 } tupleOrigin)
            return new TsElementAccess(
                loweredTarget,
                // Numeric index literal — TsLiteral carries the raw token, and the
                // index is a non-negative int, so this prints as `value[0]`.
                new TsLiteral(tupleOrigin.TupleIndex.ToString())
            );

        if (context.Bcl is not null)
        {
            var mapped = IrToTsBclMapper.TryMapMemberAccess(ma, loweredTarget, context.Bcl);

            if (mapped is not null)
                return WithCollectionResultSlots(mapped, ma.Origin, context);

            if (IsForeignStaticData(ma.Origin) && !IsTemporalType(ma.Origin.DeclaringTypeFullName))
                ReportUnmappedForeignStaticRead(ma.Origin);

            if (!ReferenceEquals(ma, context.CallTargetReportedByInvocation))
            {
                ReportUnmappedCollectionMember(ma.Origin, "read");
                ReportUnmappedTemporalRead(ma.Origin);
            }
        }

        // `[External]` and `[NoContainer]` declaring types: the class
        // vanishes at the call site. `[External]` groups runtime
        // `[NoContainer]` marks a compile-time sugar container — its scope
        // vanishes at the call site, so `Constants.Pi` lowers to just
        // `Pi`. `[External]` no longer participates in this flatten
        // (per #106): an `[External]` static class stays
        // class-qualified at the call site so the emitted TS keeps the
        // namespace contract the runtime ambient declarations expose
        // (e.g. `Js.document` over the runtime's actual `document`
        // global). Instance access (ill-formed on a static class)
        // falls through to the normal property-access path. A static
        // method (#554) or module-state field or property (#859) of an
        // extension container flattens too: TypeScript emits that class as
        // a module of functions.
        if (
            ma.Origin is { } containerless
            && FlattensToModuleMember(containerless)
            && ma.Target is IrTypeReference container
        )
        {
            // A fast path of another package's function carries that package.
            var flattened =
                groupFastPath is not null
                && CrossPackageFastPathReference(ma, groupFastPath) is { } fastPathReference
                    ? fastPathReference
                    : ModuleMemberReference(containerless, memberName, container);

            return AliasedModuleMemberIfShadowed(flattened, context);
        }

        return new TsPropertyAccess(loweredTarget, memberName);
    }

    /// <summary>
    /// C# 14's <c>field</c> as the backing field the class declares:
    /// <c>this.p$Shape_k3x9</c>, or <c>Shape.p$Shape_k3x9</c> in a static accessor. A
    /// class that declares none (no class is emitted for its members) reports the
    /// access as dropped.
    /// </summary>
    private static TsExpression MapBackingFieldAccess(
        IrMemberAccess ma,
        IrToTsBridgeContext context
    ) =>
        context.ClassFields.FieldOf(ma.MemberName) is { } field
            ? new TsPropertyAccess(Map(ma.Target, context), field)
            : DroppedExpression(ma);

    /// <summary>
    /// The TS name a member access reads, matching the name the member was
    /// declared with:
    /// <list type="bullet">
    ///   <item>string enum members keep the C# name — <c>[Name]</c> renames
    ///     the runtime string value, not the key;</item>
    ///   <item>numeric enum members keep the C# name unless <c>[Name]</c>
    ///     renames the key;</item>
    ///   <item>data members of an emitted type follow
    ///     <see cref="IrToTsNamingPolicy.ToDataMemberName"/>, so a reserved
    ///     word reads the escaped property it was declared as
    ///     (<c>r.Default</c> → <c>r.default_</c>);</item>
    ///   <item>any other <c>[Name]</c> override comes through verbatim;</item>
    ///   <item><c>[Branded]</c> methods are namespace functions, whose
    ///     declarations require reserved-word escapes;</item>
    ///   <item>a <c>GetHashCode()</c> the declarative mapping left alone (a
    ///     <c>base.GetHashCode()</c> bound to an emitted override) reads the
    ///     name the override is declared with,
    ///     <see cref="IrToTsNamingPolicy.HashCodeMethodName"/>;</item>
    ///   <item>everything else (methods, events, foreign members) is camelCased
    ///     without escaping — JS accepts reserved words after a dot.</item>
    /// </list>
    /// </summary>
    private static string AccessedMemberName(IrMemberAccess ma) =>
        ma.Origin switch
        {
            { IsStringEnumMember: true } => ma.MemberName,
            { IsEnumMember: true } origin => origin.EmittedName ?? ma.MemberName,
            // A module-scope compile-time constant the toolchain declares keeps
            // its C# name (ToModuleConstantName); any other module variable
            // takes the member rule with reserved words escaped, naming what
            // the module declared (ToModuleVariableName). A const of a foreign
            // declaring type, or of one emitted with its container, is an
            // ordinary member read and falls through to the arms below.
            { IsModuleConstant: true } origin => IrToTsNamingPolicy.ToModuleConstantName(
                ma.MemberName,
                origin.EmittedName
            ),
            { IsModuleVariable: true } origin => IrToTsNamingPolicy.ToModuleDataVariableName(
                ma.MemberName,
                origin.EmittedName
            ),
            { IsTranspiledDataMember: true } origin => IrToTsNamingPolicy.ToDataMemberName(
                ma.MemberName,
                origin.EmittedName
            ),
            { EmittedName: { } overridden } => overridden,
            { IsBrandedMember: true } => TypeScriptNaming.ToCamelCase(ma.MemberName),
            { } origin when IrObjectContract.IsHashCodeOverrideAccess(origin) =>
                IrToTsNamingPolicy.HashCodeMethodName,
            _ => TypeScriptNaming.ToCamelCaseMember(ma.MemberName),
        };

    /// <summary>
    /// The name a read of a data member uses: the declared, reserved-word
    /// escaped name (<see cref="IrToTsNamingPolicy.ToDataMemberName"/>) for a
    /// member the toolchain declares, otherwise the <c>[Name]</c> override or
    /// the unescaped camelCase name the foreign declaration carries.
    /// </summary>
    internal static string ReadDataMemberName(
        string memberName,
        string? emittedName,
        bool isTranspiledDataMember
    ) =>
        isTranspiledDataMember
            ? IrToTsNamingPolicy.ToDataMemberName(memberName, emittedName)
            : emittedName ?? TypeScriptNaming.ToCamelCaseMember(memberName);

    /// <summary>
    /// Lowers a value-position type reference. A nested type arrives dotted
    /// (<c>Outer.Inner</c>) and lowers to a property-access chain rooted at the
    /// top-level container, so it reads through the companion namespace and the import
    /// collector sees the root identifier the file must import. Segments keep their
    /// source casing — they name types, not members.
    /// </summary>
    private static TsExpression MapTypeReference(IrTypeReference reference)
    {
        var segments = IrToTsTypeMapper
            .ResolveAliasedName(
                ModuleLocalNaming.Flatten(reference.Name, reference.PrivateNestedSegments),
                reference.Namespace
            )
            .Split('.');

        var root = TypeValueReference(segments[0], IrToTsTypeMapper.TryResolveOrigin(reference));

        return segments
            .Skip(1)
            .Aggregate(root, (target, segment) => new TsPropertyAccess(target, segment));
    }

    /// <summary>
    /// The value-position reference to a named type by its own emitted name: unlike
    /// <see cref="MapTypeReference"/>, never through a <c>using</c> alias of it.
    /// </summary>
    private static TsExpression CanonicalTypeValue(IrNamedTypeRef type)
    {
        var segments = ModuleLocalNaming.Flatten(type.Name, type.PrivateNestedSegments).Split('.');

        var root = TypeValueReference(segments[0], IrToTsTypeMapper.TryResolveOrigin(type));

        return segments
            .Skip(1)
            .Aggregate(root, (target, segment) => new TsPropertyAccess(target, segment));
    }

    /// <summary>
    /// The value-position reference to a type name. A cross-package type lowers to a
    /// <see cref="TsTypeReference"/> — printed exactly like the bare identifier — so
    /// the import collector sees the origin the file must import it from; every other
    /// type stays a plain <see cref="TsIdentifier"/>. Inside a constructor scope that
    /// binds the name, the reference reads under its import alias
    /// (<see cref="ConstructorScopeAliases.AliasedTypeValue"/>).
    /// </summary>
    internal static TsExpression TypeValueReference(string name, TsTypeOrigin? origin) =>
        ConstructorScopeAliases.AliasedTypeValue(
            origin is null ? new TsIdentifier(name) : new TsTypeReference(name, origin),
            name
        );

    /// <summary>
    /// A <c>base.M(...)</c> whose member no emitted base declares (#506):
    /// <c>object</c>'s defaults, each in the shape TS can honor. Equals is
    /// reference equality (<c>this === other</c> — <c>objectEquals</c> would
    /// dispatch back into the overriding <c>equals</c> and recurse);
    /// GetHashCode is the constant <c>0</c> — JS has no identity hash, and a
    /// shared constant keeps the hash consistent with whatever equality the
    /// derived class defines; ToString is .NET's <c>Type.ToString()</c> text
    /// the extraction recorded.
    /// </summary>
    private static TsExpression MapBaseObjectMemberCall(
        IrBaseObjectMemberCall baseCall,
        IrToTsBridgeContext context
    ) =>
        baseCall.Member switch
        {
            IrObjectMember.Equals => new TsBinaryExpression(
                new TsIdentifier("this"),
                "===",
                Map(baseCall.Arguments.Single().Value, context)
            ),
            IrObjectMember.GetHashCode => new TsLiteral("0"),
            _ => new TsStringLiteral(baseCall.TypeName),
        };

    /// <summary>
    /// A template over its lowered arguments. Its placeholders evaluate them
    /// where they stand, so arguments C# evaluates in another order (named
    /// ones out of parameter order, spec 013 FR-017) are bound first, in
    /// source order.
    /// </summary>
    private static TsExpression MapTemplate(IrTemplateExpression tpl, IrToTsBridgeContext context)
    {
        var ordered = TsEvaluationOrder.Bind(
            tpl.Arguments.Select(argument => Map(argument, context)).ToList(),
            NeedsStaticCallGuard(tpl.BoundStaticCall)
                ? tpl.EvaluationOrder ?? Enumerable.Range(0, tpl.Arguments.Count).ToList()
                : tpl.EvaluationOrder,
            BoundArgumentPrefix,
            context
        );

        var (text, externalImports) = TsImportFacadeBinding.Escape(
            tpl.Template,
            tpl.ExternalImports
        );

        if (!context.ShadowedImports.IsEmpty)
        {
            (text, externalImports) = TsImportFacadeBinding.Unshadowed(
                text,
                externalImports,
                context.ShadowedImports
            );
        }

        var template = new TsTemplate(
            text,
            tpl.Receiver is null ? null : Map(tpl.Receiver, context),
            ordered.Arguments
        )
        {
            TypeArgumentNames = tpl.TypeArguments is { Count: > 0 } tArgs
                ? tArgs.Select(t => TsTypeArgName(t) ?? "unknown").ToList()
                : [],
            RuntimeImports = tpl.RequiredImports ?? [],
            ExternalImports = externalImports,
            ReceiverType = tpl.ReceiverType is IrNamedTypeRef receiverType
                ? CanonicalTypeValue(receiverType)
                : null,
        };

        return NeedsStaticCallGuard(tpl.BoundStaticCall)
            ? GuardStaticCall(tpl.BoundStaticCall!, ordered, template, context)
            : BoundBefore(ordered.Bindings, template, context);
    }

    /// <summary>
    /// C# passes a value-typed receiver by reference, so a call whose
    /// arguments assign it sees the new value, while a JS member call reads
    /// its receiver before them (#598). Such a call binds its arguments ahead,
    /// in source order, and reads the receiver after.
    /// </summary>
    private static IrCallExpression WithArgumentsBoundFirst(IrCallExpression call)
    {
        if (!ReadsReceiverAfterRebinding(call))
            return call;

        // Any recorded order, the parameter order included, sends the call
        // through the binding fallback, which binds every argument before the
        // call reads its receiver.
        var parameterOrder = Enumerable.Range(0, call.Arguments.Count).ToList();

        var overload = call.Overload is { } selected
            ? selected with
            {
                EvaluationOrder = selected.EvaluationOrder ?? parameterOrder,
            }
            : null;

        return call with
        {
            EvaluationOrder = call.EvaluationOrder ?? parameterOrder,
            Overload = overload,
        };
    }

    private static bool ReadsReceiverAfterRebinding(IrCallExpression call) =>
        call.Target
            is IrMemberAccess
            {
                Target: IrIdentifier { ReceiverRead: IrReceiverRead.AfterRebinding },
            };

    private static TsExpression MapCall(IrCallExpression call, IrToTsBridgeContext context)
    {
        call = WithArgumentsBoundFirst(SelfTypedStatics.OnSelfClass(WithTemporalReceiver(call)));

        // TS doesn't support named arguments at the call site — the receiver's
        // parameter list defines positional order. At this layer we drop the
        // argument names and lower each value; reordering / default-filling
        // for call sites using `Name: value` is handled earlier (at the
        // dispatcher or object-literal pass).
        var loweredArgs = call.Arguments.Select(a => MapArgument(a, context)).ToList();

        if (call.Target is IrLambdaExpression && NeedsStaticCallGuard(call.BoundStaticCall))
        {
            var ordered = BindStaticCallArguments(
                loweredArgs,
                call.BoundStaticCall!.EvaluationOrder ?? call.EvaluationOrder,
                context
            );

            return GuardStaticCall(
                call.BoundStaticCall!,
                ordered,
                MapUndispatchedCall(call, ordered.Arguments, context),
                context
            );
        }

        if (BaseFastPathCallOf(call, loweredArgs, context) is { } baseFastPathCall)
            return baseFastPathCall;

        if (DispatchedFastPathCallOf(call, loweredArgs, context) is { } dispatchedFastPathCall)
            return dispatchedFastPathCall;

        return call.EvaluationOrder is { } order
            ? MapCallInSourceOrder(call, loweredArgs, order, context)
            : MapUndispatchedCall(call, loweredArgs, context);
    }

    /// <summary>
    /// A call bound to no overload whose named arguments C# evaluates out of
    /// parameter order (spec 013 FR-017): the receiver — or the callee, when
    /// the call invokes a delegate value — binds first unless it may be read
    /// after them (<see cref="MayBeReadAfterArguments"/>), then the
    /// arguments in source order, and the call lowers as any other over the
    /// bound names.
    /// </summary>
    private static TsExpression MapCallInSourceOrder(
        IrCallExpression call,
        IReadOnlyList<TsExpression> loweredArgs,
        IReadOnlyList<int> order,
        IrToTsBridgeContext context
    )
    {
        var ordered = TsEvaluationOrder.Bind(loweredArgs, order, BoundArgumentPrefix, context);
        var method = MethodAccessOf(call);
        var computed = method is null ? call.Target : method.Target;

        if (MayBeReadAfterArguments(computed))
            return InSourceOrder(ordered.Bindings, call, ordered.Arguments, context);

        var reference = new IrIdentifier(ReceiverArgumentPrefix);

        var bound = call with
        {
            Target = method is null ? reference : method with { Target = reference },
        };

        var receiverName = TsEvaluationOrder.NameOf(ReceiverArgumentPrefix, context);

        var receiver = new TsImmediateBinding(
            receiverName.Name,
            MapNullTolerant(computed, context)
        );

        var boundContext = context with
        {
            BoundElements = context.BoundElements.SetItem(ReceiverArgumentPrefix, receiverName),
        };

        return InSourceOrder(
            [receiver, .. ordered.Bindings],
            bound,
            ordered.Arguments,
            boundContext
        );
    }

    /// <summary>
    /// The member access a call invokes as a method, whose receiver is what
    /// C# evaluates first and what the call keeps as <c>this</c>;
    /// <c>null</c> when the callee is a value read whole — a local, a
    /// computed delegate, or a delegate-typed property or field
    /// (<see cref="IrCallExpression.InvokesDelegate"/>) of a type the
    /// toolchain declares. A delegate-typed member of an ambient type may be
    /// a JavaScript method that reads <c>this</c>, so it stays a member call.
    /// </summary>
    private static IrMemberAccess? MethodAccessOf(IrCallExpression call)
    {
        if (call.Target is not IrMemberAccess access)
            return null;

        var readsDelegateValue =
            call.InvokesDelegate && access.Origin is { IsTranspiledDataMember: true };

        return readsDelegateValue ? null : access;
    }

    private static TsExpression InSourceOrder(
        IReadOnlyList<TsImmediateBinding> bindings,
        IrCallExpression call,
        IReadOnlyList<TsExpression> arguments,
        IrToTsBridgeContext context
    ) => BoundBefore(bindings, MapUndispatchedCall(call, arguments, context), context);

    /// <summary>The lowering of a call that reaches no claimed fast path.</summary>
    /// <summary>
    /// A mapping's <c>JsMethod</c> spelled as a dotted global path (<c>Math.abs</c>)
    /// names a global, not a member of the declaring class's receiver.
    /// </summary>
    private static bool IsGlobalPath(string method) => method.Contains('.');

    private static TsExpression MapUndispatchedCall(
        IrCallExpression call,
        IReadOnlyList<TsExpression> loweredArgs,
        IrToTsBridgeContext context
    )
    {
        if (TryMapInvokedLambdaInline(call, loweredArgs, context) is { } inlined)
            return inlined;

        // `[JsCallable]` invoke: `recv.Invoke(args)` lowers to a direct call on
        // the receiver `recv(args)`. After destructuring, the receiver IS the
        // JS function — the `Invoke` member is erased. Overloaded `Invoke`
        // (value / updater / arbitrary arity) all map identically; only the
        // argument list differs. Map the receiver (the member-access target),
        // never the `.Invoke` access itself.
        if (
            call.Origin is { IsJsCallableInvoke: true }
            && call.Target is IrMemberAccess invokeAccess
        )
        {
            var receiver = Map(invokeAccess.Target, context);
            return new TsCallExpression(
                receiver,
                WithoutNullRestArray(call.Arguments, loweredArgs),
                call.IsOptional
            );
        }

        // `[PlainObject]` instance method call: rewrite `obj.Method(args)` to
        // `methodName(obj, args)` — the plain-object shape has no class
        // prototype, so the method is emitted as a standalone helper that
        // takes the receiver as its first parameter.
        if (
            call.Origin is { IsPlainObjectInstanceMethod: true } pooMeta
            && call.Target is IrMemberAccess pooAccess
        )
            return MapPlainObjectHelperCall(
                pooMeta,
                pooAccess.Target,
                WithoutNullRestArray(call.Arguments, loweredArgs),
                context
            );

        if (context.Bcl is not null && call.Origin is not null)
        {
            Int64Formatting.ReportUnsupportedFormatOrStyle(call);

            // Lower the receiver separately so the BCL mapper sees it as the raw
            // value (no .methodName suffix applied yet). For unqualified calls the
            // target is an IrIdentifier — pass no receiver.
            TsExpression? loweredReceiver = call.Target is IrMemberAccess memberTarget
                ? MapNullTolerant(memberTarget.Target, context)
                : null;
            var typeArgNames = call
                .TypeArguments?.Select(TsTypeArgName)
                .Where(n => n is not null)
                .Cast<string>()
                .ToList();

            var mapped =
                IrToTsArgumentGuards.Admits(call) && HasEnumDefaultTextDescriptor(call)
                    ? IrToTsBclMapper.TryMapCall(
                        call,
                        loweredReceiver,
                        loweredArgs,
                        typeArgNames ?? [],
                        context.Bcl,
                        call.TypeArguments?.Select(argument =>
                                IrToTsTypeMapper.Map(argument, context.TypeOverrides)
                            )
                            .ToList()
                    )
                    : null;

            if (mapped is not null)
            {
                if (NeedsStaticCallGuard(call.BoundStaticCall))
                {
                    var ordered = BindStaticCallArguments(loweredArgs, null, context);

                    var boundMapping = mapped switch
                    {
                        TsTemplate template => (TsExpression)(
                            template with
                            {
                                Arguments = ordered.Arguments,
                            }
                        ),
                        TsCallExpression invocation => invocation with
                        {
                            Arguments = ordered.Arguments,
                            Callee =
                                invocation.Callee is TsPropertyAccess { Property: var global }
                                && IsGlobalPath(global)
                                    ? new TsIdentifier(global)
                                    : invocation.Callee,
                        },
                        _ => throw new UnreachableException(
                            "A method mapping must be a template or call."
                        ),
                    };

                    return GuardStaticCall(
                        call.BoundStaticCall!,
                        ordered,
                        WithTypeArgumentDescriptors(boundMapping, call, context),
                        context
                    );
                }

                return WithCollectionResultSlots(
                    WithTypeArgumentDescriptors(mapped, call, context),
                    call.Origin,
                    context
                );
            }

            if (IsForeignStatic(call.Origin) && !IsTemporalType(call.Origin.DeclaringTypeFullName))
                ReportUnmappedForeignStaticCall(call.Origin);

            ReportUnmappedCollectionMember(call.Origin, "call");
            ReportUnmappedTemporalCall(call.Origin);
        }

        return new TsCallExpression(
            MapNullTolerant(
                call.Target,
                context with
                {
                    CallTargetReportedByInvocation = call.Target as IrMemberAccess,
                }
            ),
            WithReifiedCallArguments(
                WithoutNullRestArray(call.Arguments, loweredArgs),
                call,
                context
            ),
            call.IsOptional,
            WrittenTypeArguments(call, context)
        );
    }

    /// <summary>
    /// The type arguments the source writes on a call to a declaration the
    /// toolchain emits, so TypeScript binds the same type C# does instead of
    /// inferring one from the first operand (<c>ThrowIfEqual&lt;Shape&gt;(circle,
    /// square)</c>). <c>null</c> when none is written, or the callee is foreign
    /// or bound to a JavaScript declaration (a BCL, untranspiled, <c>[External]</c>
    /// or <c>[Import]</c> type, whose generic signature the toolchain does not
    /// control), and when a <c>null</c> literal argument meets a type argument
    /// TypeScript reads as non-nullable (<c>Gen&lt;string&gt;(null)</c> in
    /// nullable-oblivious code): inference types that call, the written
    /// arguments would reject it.
    /// </summary>
    private static IReadOnlyList<TsType>? WrittenTypeArguments(
        IrCallExpression call,
        IrToTsBridgeContext context
    ) =>
        call is { HasExplicitTypeArguments: true, TypeArguments: { Count: > 0 } typeArguments }
        && call.Origin is { IsForeignMember: false, IsDeclaringTypeExternal: false }
        && !PassesNullToANonNullableTypeArgument(call.Arguments, typeArguments)
        && (
            call.ReifiedTypeArguments is not { Count: > 0 } reified
            || reified.Count <= typeArguments.Count
        )
            ? typeArguments
                .Select(argument => IrToTsTypeMapper.Map(argument, context.TypeOverrides))
                .ToList()
            : null;

    /// <summary>Foreign enums keep native text when no descriptor exists for the mapped default text.</summary>
    private static bool HasEnumDefaultTextDescriptor(IrCallExpression call) =>
        call.Origin is not { DeclaringTypeFullName: "System.Enum", MemberName: "ToString" }
        || call.Arguments.Count != 0
        || call.TypeArguments is { Count: > 0 };

    private static bool PassesNullToANonNullableTypeArgument(
        IReadOnlyList<IrArgument> arguments,
        IReadOnlyList<IrTypeRef> typeArguments
    ) =>
        arguments.Any(argument => argument.Value is IrLiteral { Kind: IrLiteralKind.Null })
        && typeArguments.Any(typeArgument => typeArgument is not IrNullableTypeRef);

    /// <summary>
    /// A static member of a BCL or other untranspiled .NET type
    /// (<see cref="IrMemberOrigin.IsForeignMember"/>).
    /// </summary>
    private static bool IsForeignStatic([NotNullWhen(true)] IrMemberOrigin? origin) =>
        origin is { IsStatic: true, IsForeignMember: true };

    /// <summary>
    /// A static field or property of a BCL or other untranspiled .NET type.
    /// Methods carry <see cref="IrMemberOrigin.ParameterTypes"/> and are
    /// reported by the call that invokes them; enum members lower through
    /// the enum mappings.
    /// </summary>
    private static bool IsForeignStaticData([NotNullWhen(true)] IrMemberOrigin? origin) =>
        IsForeignStatic(origin) && origin is { IsEnumMember: false, ParameterTypes: null };

    /// <summary>
    /// Reports MS0001 for an instance member of a stage 011c collection that
    /// the runtime class does not implement (spec 011 FR-001: <c>Capacity</c>,
    /// <c>EnsureCapacity</c>, <c>TrimExcess</c>, the index / count overloads,
    /// …): no declarative mapping covers it, so the access is emitted by name
    /// and reads a member the runtime class does not have.
    /// </summary>
    private static void ReportUnmappedCollectionMember(IrMemberOrigin? member, string useNoun)
    {
        if (
            member is null or { IsStatic: true }
            || !RuntimeCollections.IsCollectionTypeName(member.DeclaringTypeFullName)
        )
            return;

        ExtractionDiagnostics.Report(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Warning,
                DiagnosticCodes.UnsupportedFeature,
                $"'{member.DeclaringTypeFullName}.{member.MemberName}' is not supported by the "
                    + $"metano-runtime collection: the {useNoun} is emitted by name and has no "
                    + "JavaScript counterpart.",
                UseSiteOf(member)
            )
        );
    }

    private static void ReportUnmappedForeignStaticCall(IrMemberOrigin method) =>
        ReportUnmappedForeignStatic(method, "call");

    private static void ReportUnmappedForeignStaticRead(IrMemberOrigin member) =>
        ReportUnmappedForeignStatic(member, "read");

    /// <summary>
    /// Reports MS0001 for a static member of a BCL or other untranspiled .NET
    /// type that no declarative mapping in scope covers: the call or read is
    /// emitted by name (<c>String.compareOrdinal(a, b)</c>,
    /// <c>Int32.maxValue</c>), and nothing on the JavaScript side declares it.
    /// </summary>
    private static void ReportUnmappedForeignStatic(IrMemberOrigin member, string useNoun) =>
        ExtractionDiagnostics.Report(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Warning,
                DiagnosticCodes.UnsupportedFeature,
                $"'{member.DeclaringTypeFullName}.{member.MemberName}' has no declarative "
                    + $"mapping to TypeScript: the {useNoun} is emitted by name and has no "
                    + "JavaScript counterpart.",
                UseSiteOf(member)
            )
        );

    /// <summary>
    /// Where the source uses <paramref name="member"/>, for the diagnostics about its use.
    /// </summary>
    private static Location? UseSiteOf(IrMemberOrigin? member) =>
        member?.Span is { } span ? IrSourceSpanLocations.ToLocation(span) : null;

    /// <summary>
    /// The arguments of a call, <c>new</c> or <c>super(...)</c> to a rest parameter, without a trailing <c>params</c>
    /// array passed as <c>null</c> (<c>f(null)</c>; the extractor normalizes casts and
    /// <c>default</c> to the null literal and reports the divergence). Spreading
    /// <c>null</c> throws and a rest parameter cannot hold it, so the argument is
    /// dropped and the callee receives an empty array where C# passes <c>null</c>. A
    /// call lowered through a declarative BCL mapping keeps the spread, since its
    /// template addresses arguments by position.
    /// </summary>
    internal static IReadOnlyList<TsExpression> WithoutNullRestArray(
        IReadOnlyList<IrArgument> arguments,
        IReadOnlyList<TsExpression> loweredArguments
    ) =>
        arguments is [.., { IsSpread: true, Value: IrLiteral { Kind: IrLiteralKind.Null } }]
            ? loweredArguments.Take(loweredArguments.Count - 1).ToList()
            : loweredArguments;

    private static TsCallExpression MapPlainObjectHelperCall(
        IrMemberOrigin method,
        IrExpression receiver,
        IReadOnlyList<TsExpression> loweredArgs,
        IrToTsBridgeContext context
    )
    {
        var helperName = method.EmittedName
            ?? IrToTsNamingPolicy.ToFunctionIdentifier(method.MemberName);

        return new TsCallExpression(
            ModuleExportReference(helperName, method.CompanionOwner),
            [Map(receiver, context), .. loweredArgs]
        );
    }

    /// <summary>
    /// The value reference to a function or variable exported from
    /// <paramref name="owner"/>'s module, carrying what the import collector
    /// needs to import it: the owner's cross-package origin, or else the owner
    /// type itself. A nested owner's export lives in its container's namespace
    /// (<c>Outer.dbl</c>), so it is reached through the container, which is
    /// imported like any type reference. A <c>private</c> nested owner is declared
    /// module-local, and its exports with it (#412), so they are reached bare.
    /// </summary>
    internal static TsExpression ModuleExportReference(string exportName, IrTypeReference? owner)
    {
        if (owner is null)
            return new TsIdentifier(exportName);

        if (ModuleLocalNaming.IsDeclaredModuleLocal(owner.Name, owner.PrivateNestedSegments))
            return new TsIdentifier(exportName);

        var containerLength = owner.Name.LastIndexOf('.');

        if (containerLength > 0)
            return new TsPropertyAccess(
                MapTypeReference(ContainerOf(owner, containerLength)),
                exportName
            );

        return IrToTsTypeMapper.TryResolveOrigin(owner) is { } origin
            ? new TsTypeReference(exportName, origin)
            : new TsModuleExportReference(exportName, owner.Name);
    }

    /// <summary>
    /// The reference to the container of a nested <paramref name="owner"/>: its
    /// qualified name up to <paramref name="containerLength"/>, keeping only the
    /// private-nested segments that still belong to it.
    /// </summary>
    private static IrTypeReference ContainerOf(IrTypeReference owner, int containerLength)
    {
        var containerName = owner.Name[..containerLength];
        var containerSegments = containerName.Count(c => c == '.') + 1;

        return owner with
        {
            Name = containerName,
            PrivateNestedSegments = Math.Min(owner.PrivateNestedSegments, containerSegments),
        };
    }

    private static string? TsTypeArgName(IrTypeRef type) =>
        IrToTsTypeMapper.Map(type) is TsNamedType n ? n.Name : null;

    internal static TsExpression MapArgument(IrArgument arg, IrToTsBridgeContext context)
    {
        // An omitted default filled only to reach a later argument: the callee
        // applies its own default for `undefined`, and the call stays minimal.
        if (arg.IsOmittedDefault)
            return new TsIdentifier("undefined");

        var value = Map(arg.Value, context);
        return arg.IsSpread ? new TsSpreadExpression(value) : value;
    }

    private static TsType? LowerLambdaParameterType(IrParameter p, IrToTsBridgeContext context)
    {
        // [External] ambient shapes have no emitted declaration in the
        // consumer's tree, so the lambda parameter type annotation is
        // omitted and TypeScript infers it from the surrounding signature
        // (the real .d.ts of the npm package). [Ignore] should be barred
        // by MS0013 before reaching emission, but the same drop is kept
        // so a suppressed-diagnostic run still produces compilable TS.
        //
        // A JSX-renderable type (native element, component, or imported
        // renderable) has no usable TS type name in value position: a
        // [JsxNativeElement] record lowers to an intrinsic tag (`<button>`),
        // never an emitted `Html.Button` type, so annotating a handler
        // parameter with it (`(_: Html.Button) => …`) references a name that
        // doesn't exist in the generated module. Omit the annotation and let
        // TS infer the parameter type from the surrounding JSX signature
        // (e.g. SolidJS's `onClick` handler type).
        if (
            p.Type is IrNamedTypeRef named
            && named.Semantics is { } sem
            && (sem.IsIgnored || sem.IsAmbient || sem.RendersAsJsxElement)
        )
            return null;

        return IrToTsTypeMapper.MapParameterType(p, context.TypeOverrides);
    }

    /// <summary>
    /// Lowers an <see cref="IrLinqChain"/> to the pipe-form runtime call:
    /// <c>linq(source, op1(...), op2(...), opN(...))</c>. Each stage maps
    /// to a single function call against the corresponding pipe operator.
    /// The wrapping <c>linq</c> + each operator name are registered as
    /// runtime imports from <c>metano-runtime/system/linq</c> so the
    /// import collector picks them up alongside the existing helper
    /// imports (Enumerable, HashSet, …).
    /// </summary>
    private static TsExpression MapLinqChain(IrLinqChain chain, IrToTsBridgeContext context)
    {
        var args = new List<TsExpression> { Map(chain.Source, context) };
        var importedHelpers = new HashSet<string>(StringComparer.Ordinal) { "linq" };

        foreach (var stage in chain.Stages)
        {
            var emittedName = Int64LinqTerminals.EmittedName(stage);
            importedHelpers.Add(emittedName);

            // The operator call travels as a helper reference bound to the
            // pipe subpath, so the printer aliases it together with the
            // `metano-runtime/system/linq` import when a user declaration
            // claims the name (#484).
            var pipeOperator = new TsRuntimeHelperReference(
                emittedName,
                TsRuntimeHelperReference.LinqPipeModule
            );

            args.Add(
                MapLinqStage(
                    stage,
                    pipeOperator,
                    context,
                    ReferenceEquals(stage, chain.Stages[^1]) && chain.ResultType is { } result
                        ? UnwrapNullable(result) as IrCollectionTypeRef
                        : null
                )
            );
        }

        var call = new TsLinqCall(args, importedHelpers);

        return Int64LinqTerminals.EndsInLongCount(chain) ? Int64TsExpressions.BigInt(call) : call;
    }

    /// <summary>
    /// One stage as the call of its pipe operator over the stage's arguments,
    /// which are in parameter order, then its queryable tree. Arguments C#
    /// evaluates in another order (named ones out of parameter order, #632)
    /// are bound first, in source order. The pipe evaluates its stages left
    /// to right, as C# evaluates the chain, so the binding stays in the
    /// stage's own position.
    /// </summary>
    private static TsExpression MapLinqStage(
        IrLinqStage stage,
        TsRuntimeHelperReference pipeOperator,
        IrToTsBridgeContext context,
        IrCollectionTypeRef? terminalResult
    )
    {
        var ordered = TsEvaluationOrder.Bind(
            stage.Arguments.Select(argument => Map(argument, context)).ToList(),
            stage.EvaluationOrder,
            BoundArgumentPrefix,
            context
        );

        var call = new TsCallExpression(
            pipeOperator,
            [
                .. LinqAggregateTerminals.LeadingArguments(stage),
                .. ordered.Arguments,
                .. QueryableArguments(stage, context),
            ]
        );

        var terminal = terminalResult is { } collection
            ? CollectionTypeArgumentSlots.AppendToTerminal(
                call,
                stage.Operator,
                collection,
                context.RuntimeTypes
            )
            : call;

        return BoundBefore(ordered.Bindings, terminal, context);
    }

    /// <summary>
    /// The queryable tree of a stage as its trailing argument. An
    /// <c>OrDefault</c> terminal takes it after its <c>defaultValue</c>, so a
    /// stage without one leaves that slot <c>undefined</c>. An operator that
    /// reads no tree (<c>aggregate</c>) gets none: the call runs the plain
    /// operator, with the value C# computes (#648).
    /// </summary>
    private static IEnumerable<TsExpression> QueryableArguments(
        IrLinqStage stage,
        IrToTsBridgeContext context
    )
    {
        var signature = IrLinqMapping.RuntimeSignatureOf(stage.Operator);

        if (stage.Queryable is not { } queryable || signature.QueryableSlot is null)
            return [];

        var omitted = signature.ArgumentsOmittedBeforeTree(stage.Arguments.Count);

        return
        [
            .. Enumerable.Repeat(new TsLiteral("undefined"), omitted),
            MapQueryableMeta(queryable, context),
        ];
    }

    /// <summary>
    /// Lowers an <see cref="IrQueryableMeta"/> into the runtime
    /// <c>QueryableMeta</c> object literal — <c>{ tree, captures? }</c>.
    /// The <c>tree</c> recursively materializes the
    /// <see cref="IrExprTreeNode"/> shape; <c>captures</c> emits a
    /// dictionary keyed by capture name whose values are the bridged
    /// IR expressions (e.g. closure locals, parameters).
    /// </summary>
    private static TsExpression MapQueryableMeta(IrQueryableMeta meta, IrToTsBridgeContext context)
    {
        var props = new List<TsObjectProperty> { new("tree", MapExprTree(meta.Tree)) };
        if (meta.Captures is { Count: > 0 } captures)
        {
            var captureProps = captures
                .Select(c => new TsObjectProperty(c.Name, MapCaptureValue(c, context)))
                .ToList();

            props.Add(new TsObjectProperty("captures", new TsObjectLiteral(captureProps)));
        }
        return new TsObjectLiteral(props);
    }

    private static TsExpression MapCaptureValue(
        IrQueryableCapture capture,
        IrToTsBridgeContext context
    )
    {
        var value = Map(capture.Value, context);

        if (capture.MemberName is not { } member)
            return value;

        var key = IrExprTreeNamingPolicy.MemberCasing(member, TargetLanguage.TypeScript);

        return new TsObjectLiteral([new TsObjectProperty(key, value, Getter: capture.ReadsLive)]);
    }

    private static TsExpression MapExprTree(IrExprTreeNode node) =>
        node switch
        {
            IrExprParam p => TreeNode(
                "param",
                ("name", new TsStringLiteral(p.Name)),
                ("type", MapOptionalType(p.Type))
            ),
            IrExprCapture c => TreeNode(
                "capture",
                ("name", new TsStringLiteral(c.Name)),
                ("type", MapOptionalType(c.Type))
            ),
            IrExprLiteral lit => TreeNode(
                "literal",
                ("value", MapLiteralValue(lit.Value)),
                ("type", MapOptionalType(lit.Type))
            ),
            // Member access on the lowered TS object lines up with the
            // member-casing rule (no reserved-word escape) used elsewhere
            // in the bridge. Casing is routed through
            // IrExprTreeNamingPolicy so future targets (Dart) reuse the
            // same hook with their own TargetLanguage.
            IrExprMember m => TreeNode(
                "member",
                ("target", MapExprTree(m.Target)),
                (
                    "member",
                    new TsStringLiteral(
                        IrExprTreeNamingPolicy.MemberCasing(m.Member, TargetLanguage.TypeScript)
                    )
                )
            ),
            // Method names follow the same member-casing rule so the
            // tree's `method` matches the actual TS property emitted on
            // the lowered runtime surface; ToCamelCase would escape JS
            // reserved words (e.g. Delete -> delete_) which would
            // diverge from the call site.
            IrExprCall call => TreeNode(
                "call",
                ("target", call.Target is null ? new TsLiteral("null") : MapExprTree(call.Target)),
                (
                    "method",
                    new TsStringLiteral(
                        IrExprTreeNamingPolicy.MemberCasing(call.Method, TargetLanguage.TypeScript)
                    )
                ),
                ("args", new TsArrayLiteral(call.Args.Select(MapExprTree).ToList()))
            ),
            IrExprBinary bin => TreeNode(
                "binary",
                ("op", new TsStringLiteral(bin.Op)),
                ("left", MapExprTree(bin.Left)),
                ("right", MapExprTree(bin.Right))
            ),
            IrExprUnary un => TreeNode(
                "unary",
                ("op", new TsStringLiteral(un.Op)),
                ("operand", MapExprTree(un.Operand))
            ),
            IrExprConvert convert => TreeNode(
                "convert",
                ("operand", MapExprTree(convert.Operand)),
                ("type", MapOptionalType(convert.Type))
            ),
            IrExprConditional cond => TreeNode(
                "conditional",
                ("condition", MapExprTree(cond.Condition)),
                ("whenTrue", MapExprTree(cond.WhenTrue)),
                ("whenFalse", MapExprTree(cond.WhenFalse))
            ),
            IrExprNew newExpr => MapExprNew(newExpr),
            IrExprLambda lambda => TreeNode(
                "lambda",
                ("params", new TsArrayLiteral(lambda.Params.Select(MapLambdaParam).ToList())),
                ("body", MapExprTree(lambda.Body))
            ),
            // Hoisted common-subexpression wrapper produced by
            // IrExprTreeHoister (#209). The runtime visitor / evaluator
            // resolves the bindings then walks the body.
            IrExprLet let => TreeNode(
                "let",
                (
                    "bindings",
                    new TsArrayLiteral(
                        let.Bindings.Select(b =>
                                (TsExpression)
                                    new TsObjectLiteral(
                                        new List<TsObjectProperty>
                                        {
                                            new("name", new TsStringLiteral(b.Name)),
                                            new("value", MapExprTree(b.Value)),
                                        }
                                    )
                            )
                            .ToList()
                    )
                ),
                ("body", MapExprTree(let.Body))
            ),
            IrExprRef refNode => TreeNode("ref", ("name", new TsStringLiteral(refNode.Name))),
            _ => throw new InvalidOperationException(
                $"Unsupported IrExprTreeNode shape: {node.GetType().Name}"
            ),
        };

    /// <summary>
    /// Lowers an <see cref="IrExprNew"/> to the runtime <c>ExprNew</c>
    /// shape. Initializer member names follow the same camelCase rule
    /// as <see cref="IrExprMember"/> so the emitted <c>name</c> matches
    /// the lowered TS property the provider would dispatch on at
    /// runtime.
    /// </summary>
    private static TsExpression MapExprNew(IrExprNew newExpr)
    {
        var entries = new List<(string, TsExpression?)>
        {
            ("type", MapOptionalType(newExpr.Type)),
            ("args", new TsArrayLiteral(newExpr.Args.Select(MapExprTree).ToList())),
        };
        if (newExpr.Initializers is { Count: > 0 } initializers)
        {
            var initializerLiterals = initializers
                .Select(init =>
                    (TsExpression)
                        new TsObjectLiteral(
                            new List<TsObjectProperty>
                            {
                                new(
                                    "name",
                                    new TsStringLiteral(
                                        TypeScriptNaming.ToCamelCaseMember(init.Member)
                                    )
                                ),
                                new("value", MapExprTree(init.Value)),
                            }
                        )
                )
                .ToList();
            entries.Add(("initializers", new TsArrayLiteral(initializerLiterals)));
        }
        return TreeNode("new", entries.ToArray());
    }

    /// <summary>
    /// Lowers a nested-lambda parameter to an
    /// <c>ExprParam</c>-shaped literal — <c>{ kind: "param", name,
    /// type? }</c>. The runtime <c>ExprLambda.params</c> array is typed
    /// as <c>readonly ExprParam[]</c>; emitting the full discriminator
    /// keeps assignment compatibility with the union and lets visitors
    /// dispatch consistently with top-level params. Parameter names are
    /// emitted verbatim — the evaluator matches them against
    /// <see cref="IrExprParam"/> nodes by string identity, so any
    /// rename would have to flow through both sides in lockstep.
    /// </summary>
    private static TsExpression MapLambdaParam(IrExprLambdaParam param) =>
        TreeNode(
            "param",
            ("name", new TsStringLiteral(param.Name)),
            ("type", MapOptionalType(param.Type))
        );

    /// <summary>
    /// Builds an object-literal entry for <paramref name="type"/> when
    /// non-null. Returns <c>null</c> for skipped fields so
    /// <see cref="TreeNode"/>'s <c>(key, null)</c> filter keeps the
    /// emitted JS object minimal.
    /// </summary>
    /// <remarks>
    /// Emitted shape: <c>{ name: string; from?: string }</c>.
    /// <c>name</c> is the simple identifier the provider sees at
    /// runtime; <c>from</c> carries the cross-assembly package id
    /// (from <c>[EmitPackage]</c>) so providers can disambiguate
    /// same-named types defined in different packages. Local types
    /// and primitives omit <c>from</c>.
    /// </remarks>
    private static TsExpression? MapOptionalType(IrTypeRef? type)
    {
        if (type is null)
            return null;

        var typeRef = ResolveStructuredType(type);
        var props = new List<TsObjectProperty> { new("name", new TsStringLiteral(typeRef.Name)) };
        if (typeRef.PackageId is { Length: > 0 } pkg)
            props.Add(new TsObjectProperty("from", new TsStringLiteral(pkg)));
        return new TsObjectLiteral(props);
    }

    /// <summary>
    /// Resolved pair the queryable expression-tree emitter writes for
    /// a single param / capture / literal node. <see cref="Name"/> is
    /// the identifier the provider dispatches on;
    /// <see cref="PackageId"/> is the <c>[EmitPackage]</c> id when the
    /// type comes from another assembly (and <c>null</c> otherwise,
    /// for local types and primitives).
    /// </summary>
    private readonly record struct StructuredTypeRef(string Name, string? PackageId);

    /// <summary>
    /// Splits an <see cref="IrTypeRef"/> into the structured pair the
    /// queryable expression-tree emitter writes. Named types contribute
    /// their bare identifier plus <see cref="IrTypeOrigin.PackageId"/>
    /// when present; primitives and everything else fall back to the
    /// rendered TS surface name with no origin.
    /// <see cref="IrNullableTypeRef"/> wrappers are unwrapped so a
    /// nullable capture/literal still carries the inner type's origin —
    /// nullability is not part of the expression-tree contract today.
    /// </summary>
    private static StructuredTypeRef ResolveStructuredType(IrTypeRef type) =>
        type switch
        {
            IrNullableTypeRef nullable => ResolveStructuredType(nullable.Inner),
            // A `bigint` is named by its .NET type, so a provider tells
            // `long` from `ulong` (spec 012 FR-044).
            IrPrimitiveTypeRef { Primitive: IrPrimitive.Int64 } => new(ExprTreeInt64TypeName, null),
            IrPrimitiveTypeRef { Primitive: IrPrimitive.UInt64 } => new(
                ExprTreeUInt64TypeName,
                null
            ),
            IrNamedTypeRef named => new(
                named.Name,
                IrToTsTypeMapper.ImportableOrigin(named)?.PackageId
            ),
            _ => new(Printer.RenderType(IrToTsTypeMapper.Map(type)), null),
        };

    private static TsObjectLiteral TreeNode(
        string kind,
        params (string Key, TsExpression? Value)[] fields
    )
    {
        var props = new List<TsObjectProperty>(fields.Length + 1)
        {
            new("kind", new TsStringLiteral(kind)),
        };

        foreach (var (key, value) in fields)
        {
            if (value is not null)
                props.Add(new TsObjectProperty(key, value));
        }

        return new TsObjectLiteral(props);
    }

    private static TsExpression MapLiteralValue(object? value) =>
        value switch
        {
            null => new TsLiteral("null"),
            long or ulong => new TsLiteral(
                string.Create(CultureInfo.InvariantCulture, $"{value}n")
            ),
            bool b => new TsLiteral(b ? "true" : "false"),
            string s => new TsStringLiteral(s),
            char c => new TsStringLiteral(c.ToString()),
            Enum e => new TsStringLiteral(e.ToString()),
            IFormattable f => new TsLiteral(f.ToString(null, CultureInfo.InvariantCulture)),
            _ => new TsLiteral(value.ToString() ?? "null"),
        };

    private static TsExpression MapLambda(IrLambdaExpression lambda, IrToTsBridgeContext context)
    {
        // Lambda params drop the annotation when the inferred type is
        // `[Ignore]` (ambient types from declaration files have no TS
        // identifier to emit) — matching the legacy `LambdaHandler`
        // behavior. Otherwise the full inferred type is emitted so the
        // generated TS keeps call-site type information.
        var mappedParameters = lambda
            .Parameters.Select(p => new TsParameter(
                IrToTsNamingPolicy.ToParameterName(p.Name),
                LowerLambdaParameterType(p, context),
                Rest: p.IsRestParams
            ))
            .ToList();

        var parameters = IrToTsClassBridge.InsertReifiedParameters(
            DeduplicateParameterNames(
                DropTrailingErasedDiscards(lambda.Parameters, mappedParameters)
            ),
            lambda.ReifiedTypeParameters
        );
        var body = MapLambdaBody(lambda, WithoutShadowedBindings(lambda, context));
        // Named function expression: emitted when the lambda is the
        // lowered body of a directly-recursive [Inline] method (#194).
        // The internal name lets the body call itself without relying
        // on the erased declaration's identifier.
        if (lambda.Name is { Length: > 0 } fnName)
        {
            var returnType = lambda.ReturnType is null
                ? null
                : IrToTsTypeMapper.Map(lambda.ReturnType);
            return new TsNamedFunctionExpression(
                fnName,
                parameters,
                returnType,
                body,
                Async: lambda.IsAsync
            );
        }
        var arrow = new TsArrowFunction(parameters, body, Async: lambda.IsAsync);
        // Lambdas bound to a `[This]`-bearing delegate: wrap the arrow
        // in a runtime `bindReceiver(...)` call. The helper's
        // `function`-keyword trampoline picks up the runtime `this`
        // from the caller and forwards it as the first positional
        // argument to the arrow — the arrow itself stays
        // lexically-scoped so any `this` captured from the enclosing
        // C# class still resolves through ordinary closure
        // semantics. Zero body rewriting needed; the arrow's
        // receiver parameter (e.g. `self`) carries the runtime
        // `this`.
        if (lambda.UsesThis)
            return new TsCallExpression(new TsRuntimeHelperReference("bindReceiver"), [arrow]);
        return arrow;
    }

    /// <summary>
    /// The lambda's statements. A <c>void</c> lambda's expression body
    /// (<c>() =&gt; handler?.()</c>) is discarded by its caller, so it maps
    /// null-tolerant: an <c>undefined</c> value needs no normalization.
    /// </summary>
    private static IReadOnlyList<TsStatement> MapLambdaBody(
        IrLambdaExpression lambda,
        IrToTsBridgeContext context
    ) =>
        lambda
            is {
                ReturnType: IrPrimitiveTypeRef { Primitive: IrPrimitive.Void },
                Body: [IrReturnStatement { Value: { } discarded and not IrLetExpression }],
            }
            ? MapDiscardedExpressionBody(discarded, context)
            : IrToTsStatementBridge.MapBody(lambda.Body, context);

    /// <summary>
    /// A discarded collection write is a statement: as a value it would hold the
    /// written element in a temporary nothing reads or types. Any other
    /// expression stays the arrow's (ignored) result.
    /// </summary>
    private static IReadOnlyList<TsStatement> MapDiscardedExpressionBody(
        IrExpression discarded,
        IrToTsBridgeContext context
    ) =>
        IsCollectionWrite(discarded)
            ? IrToTsStatementBridge.MapBody([new IrExpressionStatement(discarded)], context)
            : TsTemporaries.Around(context, scoped =>
                [new TsReturnStatement(MapNullTolerant(discarded, scoped))]
            );

    /// <summary>A plain or compound write through a collection indexer.</summary>
    private static bool IsCollectionWrite(IrExpression expression) =>
        expression switch
        {
            IrIndexerUpdateExpression => true,
            IrBinaryExpression store => IsIndexerStore(store),
            _ => false,
        };

    /// <summary>
    /// Drops a trailing C# discard parameter (named <c>_</c>) ONLY when its TS type
    /// annotation was erased (<see cref="LowerLambdaParameterType"/> returned
    /// <see langword="null"/> — e.g. a JSX event handler whose <c>[JsxNativeElement]</c>
    /// delegate type has no emitted name). Keeping such a discard would emit an
    /// implicit-<c>any</c> parameter (<c>(_) =&gt; …</c>) that fails under
    /// <c>noImplicitAny</c>; the discard is never read, and these lambdas only appear
    /// in contextually-typed callback positions (JSX handlers, hoisted <c>const</c>
    /// handlers), so the idiomatic zero/short-arg form
    /// (<c>_ =&gt; …</c> → <c>() =&gt; …</c>) is safe.
    /// <para>
    /// A discard that DOES carry a TS type is KEPT (<c>(_: number) =&gt; …</c>): it has
    /// no implicit-<c>any</c> risk, and dropping it would change the lambda's arity —
    /// breaking direct call sites (<c>f(42)</c> against a now-zero-arg arrow, TS2554)
    /// and runtime <c>fn.length</c> overload dispatch. Only TRAILING erased discards
    /// are dropped — a discard followed by a kept parameter must stay to preserve
    /// positional binding.
    /// </para>
    /// </summary>
    private static List<TsParameter> DropTrailingErasedDiscards(
        IReadOnlyList<IrParameter> source,
        List<TsParameter> mapped
    )
    {
        var lastKept = mapped.Count - 1;
        while (
            lastKept >= 0
            && string.Equals(source[lastKept].Name, "_", StringComparison.Ordinal)
            && mapped[lastKept].Type is null
        )
            lastKept--;
        return lastKept == mapped.Count - 1 ? mapped : mapped.Take(lastKept + 1).ToList();
    }

    /// <summary>
    /// Renames colliding lambda parameter names so the emitted TS parameter
    /// list is syntactically valid. C# permits repeated discards
    /// (<c>(_, _) =&gt; …</c>) and shadowing across positions, but TS rejects a
    /// duplicate binding name in a single parameter list. The first occurrence
    /// keeps its name; each later collision is suffixed with its positional
    /// index (<c>_</c>, <c>_1</c>, <c>_2</c>), and the suffixed name is itself
    /// checked against the running set so a synthesized name never collides
    /// with an explicit one. Order is preserved.
    /// </summary>
    private static List<TsParameter> DeduplicateParameterNames(List<TsParameter> parameters)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<TsParameter>(parameters.Count);
        for (var i = 0; i < parameters.Count; i++)
        {
            var p = parameters[i];
            if (seen.Add(p.Name))
            {
                result.Add(p);
                continue;
            }
            var candidate = $"{p.Name}{i}";
            while (!seen.Add(candidate))
                candidate = $"{candidate}_";
            result.Add(p with { Name = candidate });
        }
        return result;
    }

    /// <summary>
    /// Lowers a C# <c>with</c> expression. Two shapes are possible:
    /// <list type="bullet">
    ///   <item>Regular records → <c>source.with({ x: expr, y: expr2 })</c>,
    ///   calling the synthesized <c>with</c> method on the source.</item>
    ///   <item><c>[PlainObject]</c> records → <c>{ ...source, x: expr }</c>,
    ///   since plain-object shapes have no class prototype to host a
    ///   <c>with</c> method.</item>
    /// </list>
    /// The <c>[PlainObject]</c> discriminator comes from the source's
    /// semantic kind — no runtime resolution needed.
    /// </summary>
    private static TsExpression MapWithExpression(IrWithExpression w, IrToTsBridgeContext context)
    {
        var source = Map(w.Source, context);
        var properties = w
            .Assignments.Select(a => new TsObjectProperty(
                IrToTsNamingPolicy.ToDataMemberName(a.MemberName, a.EmittedName),
                Map(a.Value, context)
            ))
            .ToList();

        if (w.IsPlainObjectSource)
        {
            var spread = new List<TsObjectProperty>(properties.Count + 1)
            {
                new("", new TsSpreadExpression(source)),
            };
            spread.AddRange(properties);
            return new TsObjectLiteral(spread);
        }

        var copy = w.Overload is { } overload
            ? TsOverloadCallSites.MethodFastPathOf(overload)
            : null;

        return new TsCallExpression(
            new TsPropertyAccess(source, copy ?? IrToTsRecordSynthesisBridge.WithMethodName),
            [new TsObjectLiteral(properties)]
        );
    }

    /// <summary>
    /// Lowers <see cref="IrLetExpression"/> in expression position (a statement
    /// whose value it is hoists it first, see <see cref="TsLetHoisting"/>) to
    /// <c>(name = value, effect, …, result)</c> over a temporary declared at the
    /// head of the enclosing statement list (<see cref="TsTemporaries"/>), with
    /// no closure (rule 1a, W13-1): the value is evaluated once, before the body,
    /// and an <c>await</c> in the body stays in the enclosing async function.
    /// </summary>
    private static TsExpression MapLetExpression(IrLetExpression let, IrToTsBridgeContext context)
    {
        var value = Map(let.Value, context);

        return TryFoldPlainObjectInitializer(let, value, context)
            ?? TryMapLetInline(let, value, context)
            ?? MapLetAsImmediateInvocation(let, value, context);
    }

    /// <summary>
    /// The comma form of <see cref="MapLetExpression"/>, or <c>null</c> where it
    /// does not apply: outside a statement list, or when a function in the lowered
    /// body reads the binding (<see cref="CapturesABinding"/>). The temporary keeps
    /// the binding's name unless another temporary of the list holds it; then it
    /// takes a fresh one, which the body reads through
    /// <see cref="IrToTsBridgeContext.BoundElements"/>.
    /// </summary>
    private static TsExpression? TryMapLetInline(
        IrLetExpression let,
        TsExpression value,
        IrToTsBridgeContext context
    )
    {
        if (context.Temporaries is not { } temporaries)
            return null;

        var name = IrToTsNamingPolicy.ToLocalName(let.Name);

        var temporary = temporaries.TemporaryFor(let, () =>
            temporaries.TryClaimExactly(name)
                ? new TsIdentifier(name)
                : temporaries.Claim(name, context.ReservedLocals)
        );

        var bodyContext =
            temporary.Name == name
                ? context
                : context with
                {
                    BoundElements = context.BoundElements.SetItem(let.Name, temporary),
                };

        IReadOnlyList<IrExpression> body = let.Body is IrSequenceExpression sequence
            ? [.. sequence.Effects, sequence.Result]
            : [let.Body];

        var parts = body.Select(part => Map(part, bodyContext)).ToList();

        if (CapturesABinding(parts, [temporary.Name]))
            return null;

        temporaries.DeclareClaimed(temporary);

        return Sequence([new TsBinaryExpression(temporary, "=", value), .. parts]);
    }

    /// <summary>
    /// <see cref="IrLetExpression"/> as an IIFE (see <see cref="TsImmediateInvocation.Of"/>),
    /// the binding as the arrow's parameter. Left only where the comma form cannot
    /// apply: outside any statement list (a static field initializer, which runs
    /// once per class), where no temporary can be declared, and where a closure in
    /// the body reads the binding, which needs a scope of its own per evaluation. The arrow's body is a statement list with
    /// temporaries of its own, so none of the enclosing list is read inside a
    /// function. A body that awaits makes the IIFE async and awaited.
    /// </summary>
    private static TsExpression MapLetAsImmediateInvocation(
        IrLetExpression let,
        TsExpression value,
        IrToTsBridgeContext context
    ) =>
        TsImmediateInvocation.Of(
            [new TsImmediateBinding(IrToTsNamingPolicy.ToLocalName(let.Name), value)],
            TsTemporaries.Around(context, scoped => ReturningBody(let.Body, scoped)),
            isAsync: IrEvaluationTraits.ContainsAwait(let.Body)
        );

    /// <summary>
    /// Folds an object-initialized <c>[PlainObject]</c> construction —
    /// <c>let o = { a: x } in (o.b = y, o)</c>, the extractor's lowering of
    /// <c>new T(x) { B = y }</c> — into the single literal
    /// <c>{ a: x, b: y }</c>. Applies only when every effect assigns a member
    /// of the bound object and no key repeats (a repeated key is a TypeScript
    /// error); the literal evaluates its values in the same order. Returns
    /// <c>null</c> for any other let-binding.
    /// </summary>
    private static TsExpression? TryFoldPlainObjectInitializer(
        IrLetExpression let,
        TsExpression mappedValue,
        IrToTsBridgeContext context
    )
    {
        if (!IsPlainObjectInitializer(let) || mappedValue is not TsObjectLiteral literal)
            return null;

        var members = ((IrSequenceExpression)let.Body)
            .Effects.Select(effect => PlainObjectMemberWrite(effect, let.Name)!.Value)
            .ToList();

        var keys = members.Select(write => AccessedMemberName(write.Member)).ToList();

        if (
            keys.Concat(literal.Properties.Select(property => property.Key)).Distinct().Count()
            != keys.Count + literal.Properties.Count
        )
            return null;

        return new TsObjectLiteral([
            .. literal.Properties,
            .. members.Select(
                (write, index) => new TsObjectProperty(keys[index], Map(write.Value, context))
            ),
        ]);
    }

    /// <summary>
    /// Whether <paramref name="let"/> lowers to an expression that binds nothing:
    /// a <c>[PlainObject]</c> initializer folded into one literal, or an
    /// <c>as</c> whose <c>asType</c> call evaluates its operand once itself. A
    /// statement keeps such a value in place instead of hoisting its binding
    /// (<see cref="TsLetHoisting"/>).
    /// </summary>
    internal static bool LowersWithoutBinding(IrLetExpression let, IrToTsBridgeContext context) =>
        IsPlainObjectInitializer(let) || BoundAsCastDescriptorOf(let, context) is not null;

    /// <summary>
    /// Whether <paramref name="let"/> is the extractor's lowering of an
    /// object-initialized <c>[PlainObject]</c> construction whose effects all
    /// assign members of the bound object (see <see cref="TryFoldPlainObjectInitializer"/>).
    /// </summary>
    private static bool IsPlainObjectInitializer(IrLetExpression let) =>
        let
            is {
                Value: IrNewExpression { IsPlainObject: true },
                Body: IrSequenceExpression { Result: IrIdentifier result } sequence,
            }
        && result.Name == let.Name
        && sequence.Effects.All(effect => PlainObjectMemberWrite(effect, let.Name) is not null);

    /// <summary>
    /// The member and value of <c>instance.Member = value</c> written straight
    /// to the let-bound <paramref name="instanceName"/>; <c>null</c> for any
    /// other effect.
    /// </summary>
    private static (IrMemberAccess Member, IrExpression Value)? PlainObjectMemberWrite(
        IrExpression effect,
        string instanceName
    ) =>
        effect
            is IrBinaryExpression
            {
                Operator: IrBinaryOp.Assign,
                Left: IrMemberAccess { Target: IrIdentifier target } member,
                Right: var value,
            }
        && target.Name == instanceName
            ? (member, value)
            : null;

    /// <summary>
    /// Lowers <see cref="IrSequenceExpression"/> outside a let-binding to the
    /// comma expression <c>(effect, …, result)</c>.
    /// </summary>
    private static TsExpression MapSequence(
        IrSequenceExpression sequence,
        IrToTsBridgeContext context
    ) =>
        new TsParenthesized(
            sequence
                .Effects.Append(sequence.Result)
                .Select(part => Map(part, context))
                .Aggregate((left, right) => new TsBinaryExpression(left, ",", right))
        );

    /// <summary>
    /// The statements of an IIFE body that yields <paramref name="body"/>: a
    /// <see cref="IrSequenceExpression"/> spreads into one statement per
    /// effect followed by the <c>return</c> of its result, anything else is a
    /// single <c>return</c>.
    /// </summary>
    private static IReadOnlyList<TsStatement> ReturningBody(
        IrExpression body,
        IrToTsBridgeContext context
    ) =>
        body is IrSequenceExpression sequence
            ?
            [
                .. sequence.Effects.Select(effect => new TsExpressionStatement(
                    Map(effect, context)
                )),
                new TsReturnStatement(Map(sequence.Result, context)),
            ]
            : [new TsReturnStatement(Map(body, context))];

    private static TsExpression MapStringInterpolation(
        IrStringInterpolation interp,
        IrToTsBridgeContext context
    )
    {
        // Template literals alternate quasis (string text) with expressions; TS allows
        // an empty leading/trailing quasi so the invariant Quasis.Count == Expressions.Count + 1
        // holds even when the interpolation starts or ends with an expression.
        var quasis = new List<string>();
        var expressions = new List<TsExpression>();
        var pendingText = new System.Text.StringBuilder();

        foreach (var part in interp.Parts)
        {
            switch (part)
            {
                case IrInterpolationText text:
                    pendingText.Append(text.Text);
                    break;
                case IrInterpolationExpression expr:
                    quasis.Add(pendingText.ToString());
                    pendingText.Clear();
                    // A template-literal hole accepts any expression, so the
                    // hole needs no grouping of its own.
                    var value = Map(expr.Expression, context);

                    expressions.Add(FormatClauseLowering.TryLowerHole(expr, value) ?? value);
                    break;
            }
        }

        quasis.Add(pendingText.ToString());

        return new TsTemplateLiteral(quasis, expressions);
    }

    private static TsExpression MapNewTarget(IrTypeRef type) =>
        type switch
        {
            // The runtime class for Decimal is the decimal.js `Decimal`
            // constructor — the type mapper flattens it to `number` for
            // signature purposes, but `new` must reach the real class. The
            // origin carries the decimal.js import to the collector (issue
            // #477); without an [ExportFromBcl] the bare name stays.
            IrPrimitiveTypeRef { Primitive: IrPrimitive.Decimal } => BclDecimalValueReference(),
            // Dictionary / IDictionary / HashSet / ISet / List / IList lower
            // to their JS runtime equivalents; the type mapper collapses them
            // into IrMap/IrSet/IrArray refs, so we reconstruct the JS class
            // names here for `new` targets.
            IrCollectionTypeRef collection => RuntimeCollections.ReferenceTo(collection.Kind),
            IrMapTypeRef => new TsIdentifier("Map"),
            IrSetTypeRef => RuntimeCollections.ReferenceTo(IrCollectionKind.HashSet),
            _ => IrToTsTypeMapper.Map(type) switch
            {
                TsNamedType n => TypeValueReference(n.Name, n.Origin),
                _ => new TsIdentifier("Object"),
            },
        };

    /// <summary>
    /// The value-position reference to the decimal.js <c>Decimal</c> class,
    /// carrying the export's origin when the compilation declares the
    /// <c>[ExportFromBcl]</c> mapping (issue #477): the collector imports
    /// decimal.js only for this node.
    /// </summary>
    internal static TsExpression BclDecimalValueReference() =>
        IrToTsTypeMapper.BclOverrides?.OriginOf(IrPrimitive.Decimal) is { } origin
            ? new TsTypeReference("Decimal", origin)
            : new TsIdentifier("Decimal");

    /// <summary>
    /// Lowers <c>new T(a, b, …)</c>. For <c>[PlainObject]</c> targets the
    /// legacy handler emits <c>{ p1: a, p2: b, … }</c> keyed by the ctor's
    /// parameter names (camelCased), not a real <c>new T(…)</c> call — the
    /// whole point of the attribute is that the class wrapper is erased and
    /// consumers interact with plain JS objects. The extractor already
    /// populated <see cref="IrNewExpression.IsPlainObject"/> and
    /// <see cref="IrNewExpression.ParameterNames"/> for this case.
    /// </summary>
    private static TsExpression MapNewExpression(IrNewExpression ne, IrToTsBridgeContext context)
    {
        if (ne.Type is IrTypeParameterRef { Scope: IrTypeParameterScope.Receiver })
            return SelfTypedStatics.NewReceiver();

        if (ne.Type is IrTypeParameterRef tp)
        {
            return TypeParameterTsResolver.Resolve(tp, context.TypeParameters) is { } descriptor
                ? new TsCallExpression(new TsRuntimeHelperReference("createInstance"), [descriptor])
                : MapUnsupported(new IrUnsupportedExpression("NewTypeParameter"));
        }

        // JSX-renderable constructions (native elements + component composition)
        // lower to a TsJsxElement, never a `new T(…)` call. Decided purely off
        // the constructed value's type semantics (FR-012), so this must run
        // before the plain-object / branded / exception branches below.
        if (ne.Type is IrNamedTypeRef { Semantics.RendersAsJsxElement: true })
            return IrToTsJsxBridge.Convert(ne, context);

        if (MapCollectionLiteralConstruction(ne, context) is { } collectionLiteral)
            return collectionLiteral;

        // A role-mapped BCL exception lowers its own arguments: mapping them
        // here too would lower each one twice, and a switch expression among
        // them would declare its temporaries twice (#735).
        if (RoleMappedBclException(ne) is { } exception)
            return IrToTsExceptionConstructionBridge.MapNewException(ne, exception, context);

        var args = ne.Arguments.Select(a => MapArgument(a, context)).ToList();

        var ordered = TsEvaluationOrder.Bind(
            args,
            ne.EvaluationOrder,
            BoundArgumentPrefix,
            context
        );

        var construction = MapConstruction(ne, ordered.Arguments, context);

        return BoundBefore(
            ordered.Bindings,
            ne.Type is IrCollectionTypeRef collection
                ? CollectionTypeArgumentSlots.Append(construction, collection, context.RuntimeTypes)
                : construction,
            context
        );
    }

    /// <summary>
    /// The object literal of an <c>[ObjectArgs]</c> construction keyed by the
    /// wire names the <c>create</c> factory declares (the camel-cased C#
    /// parameter names: a positional record's <c>X</c> is keyed <c>x</c>).
    /// </summary>
    private static TsExpression ObjectArgsWireKeys(TsExpression argument) =>
        argument is TsObjectLiteral literal
            ? new TsObjectLiteral(
                literal
                    .Properties.Select(p => p with { Key = TypeScriptNaming.ToCamelCase(p.Key) })
                    .ToList()
            )
            : argument;

    /// <summary>
    /// The construction of <paramref name="ne"/> over its lowered arguments:
    /// an object literal, an array literal, a factory or <c>create</c> call,
    /// a mapped template or <c>new T(…)</c>.
    /// </summary>
    private static TsExpression MapConstruction(
        IrNewExpression ne,
        IReadOnlyList<TsExpression> args,
        IrToTsBridgeContext context
    )
    {
        if (ne.IsObjectArgsCtor && ne.Type is IrNamedTypeRef objectArgsTarget)
        {
            IReadOnlyList<TsType>? typeArguments = objectArgsTarget.TypeArguments
                is { Count: > 0 } tArgs
                ? tArgs.Select(t => IrToTsTypeMapper.Map(t)).ToList()
                : null;

            return new TsCallExpression(
                new TsPropertyAccess(
                    Specialized(
                        TypeValueReference(
                            objectArgsTarget.Name,
                            IrToTsTypeMapper.TryResolveOrigin(objectArgsTarget)
                        ),
                        ne,
                        context
                    ),
                    "create"
                ),
                args.Select(ObjectArgsWireKeys).ToList(),
                TypeArguments: typeArguments
            );
        }

        if (ne.IsPlainObject)
        {
            var properties = new List<TsObjectProperty>(args.Count);
            for (var i = 0; i < args.Count; i++)
            {
                var paramName =
                    ne.ParameterNames is { } names && i < names.Count ? names[i] : $"_{i}";
                properties.Add(
                    new TsObjectProperty(TypeScriptNaming.ToCamelCase(paramName), args[i])
                );
            }

            return new TsObjectLiteral(properties);
        }
        // `[JsTuple]` construction: `new T(a, b)` lowers to a positional array
        // literal `[a, b]`, the array-shape sibling of the `[PlainObject]`
        // object-literal lowering above. The class wrapper is erased; the
        // tuple IS the array.
        if (ne.IsJsTuple)
            return new TsArrayLiteral(args);
        if (ne.Type is IrNamedTypeRef named && named.Semantics is { } s)
        {
            // BCL exception types (InvalidOperationException, …) construct
            // their runtime class from the constructor-parameter roles (spec
            // 011 FR-014). Transpilable exception subclasses keep their
            // generated identity.
            if (BclExceptionClasses.IsBclException(named))
            {
                return MapBclExceptionCreation(ne, named, args, context);
            }

            // [Branded] structs compile to companion objects with a
            // `create` factory, not a runtime class. `new UserId(v)` therefore
            // lowers to `UserId.create(v)` on the TS side.
            if (s.Kind is IrNamedTypeKind.Branded)
                return new TsCallExpression(
                    new TsPropertyAccess(
                        TypeValueReference(named.Name, IrToTsTypeMapper.TryResolveOrigin(named)),
                        "create"
                    ),
                    args
                );
        }

        if (
            context.Bcl is not null
            && MapDeclarativeConstruction(ne, args, context.Bcl, context) is { } mapped
        )
            return mapped;

        if (
            ne.IsStructDefault
            || (
                args.Count == 0
                && ne.Overload is null
                && ne.Type
                    is IrNamedTypeRef
                    {
                        Origin: null,
                        TypeArguments: null or { Count: 0 },
                        Semantics:
                        {
                            IsValueType: true,
                            IsTranspilable: true,
                            IsAmbient: false,
                            IsIgnored: false,
                            IsPlainObject: false,
                            IsJsTuple: false,
                            HasExplicitParameterlessCtor: false,
                            Kind: not IrNamedTypeKind.Branded,
                        },
                    } nonGenericStruct
                && context.RuntimeTypes.Reaches(nonGenericStruct.SupertypeKey)
            )
        )
        {
            IReadOnlyList<TsExpression> defaultArgs = ne.ReifiedTypeArguments
                is { Count: > 0 } reified
                ? [BuildZeroValueTypeArgsTuple(reified, context)]
                : [];

            return new TsCallExpression(
                new TsPropertyAccess(MapNewTarget(ne.Type), "$default"),
                defaultArgs,
                TypeArguments: ConstructedTypeArgumentsOf(ne.Type, context)
            );
        }

        if (FactoryOf(ne) is { } factory)
        {
            // A generic class's factory re-declares the class's type
            // parameters (FR-028), so the constructed type's arguments go on
            // its call (`Box.fromValue<string>(s)`).
            var factoryCallee = new TsPropertyAccess(
                Specialized(MapNewTarget(ne.Type), ne, context),
                factory
            );

            var typeArguments = ConstructedTypeArgumentsOf(ne.Type, context);

            return InEvaluationOrder(ne, args, context, ordered => new TsCallExpression(
                factoryCallee,
                ordered,
                TypeArguments: typeArguments
            ));
        }

        // A runtime collection (`new HashSet<number | null>([1])`) carries the
        // C# type arguments: inference from the elements alone would narrow
        // the element type the later `add` calls must accept. So does a
        // generic class built with no arguments (`new Box<number>()`, a struct
        // default), which has nothing to infer them from, and a specialization,
        // whose descriptors say nothing to TypeScript about them.
        var explicitTypeArguments =
            KeepsTypeArguments(ne) || ne.ReifiedTypeArguments is { Count: > 0 }
                ? ConstructedTypeArgumentsOf(ne.Type, context)
                : null;

        var constructed = Specialized(MapNewTarget(ne.Type), ne, context);

        return InEvaluationOrder(ne, args, context, ordered => new TsNewExpression(
            constructed,
            ordered,
            explicitTypeArguments
        ));
    }

    /// <summary>The overload a <c>base.M(...)</c> call was bound to; <c>null</c> for any other call.</summary>
    private static IrSelectedOverload? BaseOverloadOf(IrCallExpression call) =>
        call.Target is IrMemberAccess { Target: IrBaseExpression } ? call.Overload : null;

    /// <summary>
    /// <c>base.M(...)</c> resolved into a dispatched group (spec 013 FR-018):
    /// <c>super.addX(x)</c>, the base overload's fast path, with Roslyn's
    /// bound arguments in C#'s evaluation order. <c>null</c> when the call
    /// has no resolved overload or its declaring type is not visible.
    /// </summary>
    private static TsExpression? BaseFastPathCallOf(
        IrCallExpression call,
        IReadOnlyList<TsExpression> loweredArgs,
        IrToTsBridgeContext context
    )
    {
        if (BaseOverloadOf(call) is not { } overload)
            return null;

        if (TsOverloadCallSites.MethodFastPathOf(overload) is not { } fastPath)
            return null;

        var ordered = TsEvaluationOrder.Bind(
            WithoutNullRestArray(call.Arguments, loweredArgs),
            overload.EvaluationOrder,
            BoundArgumentPrefix,
            context
        );

        var superCall = new TsCallExpression(
            new TsPropertyAccess(new TsIdentifier("super"), fastPath),
            WithReifiedCallArguments(ordered.Arguments, call, context),
            TypeArguments: call.TypeArguments?.Select(argument =>
                    IrToTsTypeMapper.Map(argument, context.TypeOverrides)
                )
                .ToList()
        );

        return BoundBefore(ordered.Bindings, superCall, context);
    }

    /// <summary>
    /// A call Roslyn resolved into a dispatched group (spec 013 FR-018): the
    /// claimed fast path of its overload — the receiver evaluated once in
    /// place, the type for a static, the imported bare name for a module
    /// function or extension, <c>T.__addMoneyInt32(a, 5)</c> for an operator
    /// — with Roslyn's bound arguments in C#'s evaluation order. A bound
    /// call whose declaring type's claims this transform cannot resolve (a
    /// metadata-only reference, DECIDED-24) keeps the dispatcher form, still
    /// with the bound arguments, which are correct for the resolved
    /// overload: explicit defaults, expanded or spread <c>params</c>.
    /// </summary>
    private static TsExpression? DispatchedFastPathCallOf(
        IrCallExpression call,
        IReadOnlyList<TsExpression> loweredArgs,
        IrToTsBridgeContext context
    )
    {
        if (call.Overload is not { } overload || BaseOverloadOf(call) is not null)
            return null;

        var ordered = TsEvaluationOrder.Bind(
            WithoutNullRestArray(call.Arguments, loweredArgs),
            overload.EvaluationOrder,
            BoundArgumentPrefix,
            context
        );

        var fastPath = TsOverloadCallSites.MethodFastPathOf(overload);

        // The argument bindings evaluate first, in the source's order — an
        // instance receiver with a side effect must evaluate before them, as
        // C# reads it, so it binds first too. Without out-of-order arguments
        // the receiver stays inline, evaluated before them in place. One that
        // may be read after them (MayBeReadAfterArguments) never binds.
        var boundReceiver = ordered.Bindings.Count > 0 ? BoundReceiverOf(call, context) : null;

        var callee = fastPath is null
            ? DispatcherCalleeOf(call, context, boundReceiver?.Reference)
            : DispatchedCalleeOf(call, fastPath, context, boundReceiver?.Reference);

        var fastPathCall = new TsCallExpression(
            callee,
            WithReifiedCallArguments(ordered.Arguments, call, context),
            TypeArguments: call.TypeArguments?.Select(argument =>
                    IrToTsTypeMapper.Map(argument, context.TypeOverrides)
                )
                .ToList()
        );

        IReadOnlyList<TsImmediateBinding> bindings = boundReceiver is { } receiver
            ? [receiver.Binding, .. ordered.Bindings]
            : ordered.Bindings;

        return BoundBefore(bindings, fastPathCall, context);
    }

    /// <summary>
    /// The receiver binding an out-of-order argument list needs: C# evaluates
    /// the receiver before every argument, so a receiver that is a
    /// computation — a call, a <c>new</c>, a member chain — binds first, and
    /// so does a variable C# copies before the arguments assign it.
    /// <c>null</c> for a static or module callee, whose target is a type, and
    /// for a receiver that may be read after them
    /// (<see cref="MayBeReadAfterArguments"/>).
    /// </summary>
    private static (TsImmediateBinding Binding, TsIdentifier Reference)? BoundReceiverOf(
        IrCallExpression call,
        IrToTsBridgeContext context
    )
    {
        if (call.Target is not IrMemberAccess { Target: { } receiver })
            return null;

        if (MayBeReadAfterArguments(receiver))
            return null;

        var reference = TsEvaluationOrder.NameOf(ReceiverArgumentPrefix, context);

        return (
            new TsImmediateBinding(reference.Name, MapNullTolerant(receiver, context)),
            reference
        );
    }

    /// <summary>
    /// A receiver or callee the call may read after its arguments and see what
    /// C# sees. Not one: a computation; a variable C# copies before the
    /// arguments assign it (<see cref="IrReceiverRead.BeforeRebinding"/>); a
    /// conditional receiver repeated as such a read
    /// (<c>holder.child?.M(…)</c>).
    /// </summary>
    private static bool MayBeReadAfterArguments(IrExpression expression) =>
        expression switch
        {
            IrIdentifier identifier => identifier.ReceiverRead != IrReceiverRead.BeforeRebinding,
            IrConditionalReceiver => CurrentConditionalReceiver().Repeated is not { } repeated
                || MayBeReadAfterArguments(repeated),
            IrThisExpression or IrBaseExpression or IrTypeReference or IrLiteral => true,
            _ => false,
        };

    /// <summary>
    /// The dispatcher-form callee of a bound call whose claims are missing:
    /// the access maps whole, so its flatten and rename lowerings still
    /// apply; with a bound receiver, the plain property access swaps its
    /// object for the receiver reference.
    /// </summary>
    private static TsExpression DispatcherCalleeOf(
        IrCallExpression call,
        IrToTsBridgeContext context,
        TsIdentifier? boundReceiver
    )
    {
        if (boundReceiver is null || call.Target is not IrMemberAccess access)
            return MapNullTolerant(call.Target, context);

        return new TsPropertyAccess(boundReceiver, AccessedMemberName(access));
    }

    /// <summary>
    /// The callee of a dispatched fast-path call: the fast path on the
    /// receiver the access evaluates — bound first when an out-of-order
    /// argument list captured it — or the bare fast-path name when the
    /// access lowered to anything else (a module export reference or the
    /// bare identifier of a flattened containerless call).
    /// </summary>
    private static TsExpression DispatchedCalleeOf(
        IrCallExpression call,
        string fastPath,
        IrToTsBridgeContext context,
        TsIdentifier? boundReceiver = null
    )
    {
        if (call.Target is not IrMemberAccess access)
            return new TsIdentifier(fastPath);

        if (CrossPackageFastPathReference(access, fastPath) is { } packageFastPath)
            return packageFastPath;

        // The access maps first, so its own lowerings — the containerless
        // flatten that turns `Greets.Twice` into the bare imported helper —
        // still apply; only the member name swaps for the claimed fast path.
        var mapped = MapNullTolerant(access, context) switch
        {
            TsAliasedReference aliased => aliased.Reference,
            var other => other,
        };

        TsExpression callee = mapped switch
        {
            TsPropertyAccess property => new TsPropertyAccess(
                boundReceiver ?? property.Object,
                fastPath,
                property.Optional,
                property.ContinuesChain
            ),
            TsModuleExportReference moduleExport => new TsModuleExportReference(
                fastPath,
                moduleExport.OwnerTypeName
            ),
            _ => new TsIdentifier(fastPath),
        };

        return context.ShadowedImports.IsEmpty
            ? callee
            : AliasedModuleMemberIfShadowed(callee, context);
    }

    /// <summary>
    /// The claimed factory of the overload a construction resolved to (spec
    /// 013 FR-017); <c>null</c> when it keeps the dispatcher.
    /// </summary>
    private static string? FactoryOf(IrNewExpression ne) =>
        ne.Overload is { } overload
            ? TsOverloadCallSites.ConstructorNamesOf(overload.Target)?.Factory
            : null;

    /// <summary>
    /// The construction <paramref name="build"/> makes from the arguments in
    /// parameter order — <c>Money.fromAmount(amount)</c> through the resolved
    /// overload's factory, which reaches its selector branch with no runtime
    /// check, or <c>new T(…)</c> when the overload has no claimed factory
    /// (a defensive fallback). Bound arguments
    /// that C# evaluates out of parameter order (named arguments with a side
    /// effect) are bound first, in that order, through an arrow invoked on
    /// the spot.
    /// </summary>
    private static TsExpression InEvaluationOrder(
        IrNewExpression ne,
        IReadOnlyList<TsExpression> args,
        IrToTsBridgeContext context,
        Func<IReadOnlyList<TsExpression>, TsExpression> build
    )
    {
        var ordered = TsEvaluationOrder.Bind(
            WithoutNullRestArray(ne.Arguments, args),
            ne.Overload?.EvaluationOrder,
            BoundArgumentPrefix,
            context
        );

        return BoundBefore(ordered.Bindings, build(ordered.Arguments), context);
    }

    private static bool KeepsTypeArguments(IrNewExpression ne) =>
        ne.Type is IrSetTypeRef or IrMapTypeRef or IrCollectionTypeRef
        || ne is { Arguments.Count: 0, Type: IrNamedTypeRef { TypeArguments.Count: > 0 } }
        || ne.HasUnreferencedConstructorTypeParameter
        || ne.Type is IrNamedTypeRef { ContainerTypeArguments.Count: > 0 };

    private static IReadOnlyList<TsType>? ConstructedTypeArgumentsOf(
        IrTypeRef type,
        IrToTsBridgeContext context
    )
    {
        IReadOnlyList<IrTypeRef>? typeArguments = type switch
        {
            IrCollectionTypeRef collection => collection.TypeArguments,
            IrNamedTypeRef named
                when IrToTsTypeMapper.AllTypeArgumentsOf(named) is { Count: > 0 } all => all,
            IrSetTypeRef set => [set.ElementType],
            IrMapTypeRef map => [map.KeyType, map.ValueType],
            _ => null,
        };

        return typeArguments
            ?.Select(argument => IrToTsTypeMapper.Map(argument, context.TypeOverrides))
            .ToList();
    }

    /// <summary>
    /// Lowers <c>new T(args)</c> through a declarative constructor mapping
    /// (<c>new List&lt;T&gt;(capacity)</c> → <c>[] as Array&lt;T&gt;</c>). A
    /// template may drop an argument with no JS counterpart (a capacity
    /// hint). When a dropped argument has side effects, every side-effecting
    /// argument is bound, in source order, to a parameter of an immediately
    /// invoked arrow and the template reads the parameters, so each argument
    /// is still evaluated exactly once and in C# order.
    /// </summary>
    private static TsExpression? MapDeclarativeConstruction(
        IrNewExpression ne,
        IReadOnlyList<TsExpression> args,
        DeclarativeMappingRegistry bclRegistry,
        IrToTsBridgeContext context
    )
    {
        var runtimeTypes = context.RuntimeTypes;
        var typeArguments = (ne.TypeArguments ?? [])
            .Select(typeArgument => IrToTsTypeMapper.Map(typeArgument))
            .ToList();
        var template = IrToTsBclMapper.TryMapConstruction(ne, args, typeArguments, bclRegistry);

        if (template is null)
            return null;

        if (ne.Type is IrCollectionTypeRef collection)
            template = CollectionTypeArgumentSlots.AppendToTemplate(
                template,
                collection,
                runtimeTypes
            );

        var referencedArgumentIndices = TsTemplatePlaceholder.ReferencedArgumentIndices(
            template.Template
        );

        return DropsASideEffect(ne.Arguments, referencedArgumentIndices)
            ? BindSideEffectsInSourceOrder(template, ne.Arguments, context)
            : template;
    }

    private static bool DropsASideEffect(
        IReadOnlyList<IrArgument> arguments,
        IReadOnlySet<int> referencedArgumentIndices
    ) =>
        arguments
            .Where((_, index) => !referencedArgumentIndices.Contains(index))
            .Any(argument => !IrEvaluationTraits.IsSideEffectFree(argument.Value));

    /// <summary>
    /// <c>($arg0 = read0, $arg1 = effect1, template($arg0, $arg1, pure2))</c>
    /// (<see cref="BoundBefore"/>).
    /// Every argument up to the last side-effecting one is bound, in source
    /// order, unless it is a literal: a side-effect-free read (a field, a
    /// local) placed before an effect must still observe the value from
    /// before that effect. Arguments after the last effect stay inline, as
    /// C# evaluates them after it too. The parameter names contain a
    /// <c>$</c>, which no C# identifier can, so they never shadow a user name;
    /// the template only reads them and values evaluated after every effect, so
    /// an arrow that binds them needs no <c>async</c> even when one awaits.
    /// The template arguments are the lowered <paramref name="arguments"/>,
    /// index for index.
    /// </summary>
    private static TsExpression BindSideEffectsInSourceOrder(
        TsTemplate template,
        IReadOnlyList<IrArgument> arguments,
        IrToTsBridgeContext context
    )
    {
        var bindings = new List<TsImmediateBinding>();
        var boundArguments = new List<TsExpression>(template.Arguments.Count);
        var lastEffectIndex = LastSideEffectIndex(arguments);

        for (var index = 0; index < template.Arguments.Count; index++)
        {
            // An argument past the source's own is the type-argument slot the bridge appended.
            if (
                index >= arguments.Count
                || index > lastEffectIndex
                || arguments[index].Value is IrLiteral
            )
            {
                boundArguments.Add(template.Arguments[index]);

                continue;
            }

            var name = TsEvaluationOrder.NameOf($"{BoundArgumentPrefix}{index}", context);
            var binding = new TsImmediateBinding(name.Name, template.Arguments[index]);
            bindings.Add(binding);
            boundArguments.Add(new TsIdentifier(binding.Name));
        }

        return BoundBefore(bindings, template with { Arguments = boundArguments }, context);
    }

    private static int LastSideEffectIndex(IReadOnlyList<IrArgument> arguments)
    {
        for (var index = arguments.Count - 1; index >= 0; index--)
        {
            if (!IrEvaluationTraits.IsSideEffectFree(arguments[index].Value))
                return index;
        }

        return -1;
    }

    /// <summary>
    /// The role mapping of a BCL exception construction
    /// (<see cref="MapBclExceptionCreation"/>), or <c>null</c> for any other
    /// construction.
    /// </summary>
    private static IrExceptionConstruction? RoleMappedBclException(IrNewExpression ne) =>
        ne.Type is IrNamedTypeRef { Semantics: not null } named
        && BclExceptionClasses.IsBclException(named)
            ? ne.ExceptionConstruction
            : null;

    private static TsExpression MapBclExceptionCreation(
        IrNewExpression ne,
        IrNamedTypeRef exceptionType,
        IReadOnlyList<TsExpression> positionalArgs,
        IrToTsBridgeContext context
    ) =>
        ne.ExceptionConstruction is { } construction
            ? IrToTsExceptionConstructionBridge.MapNewException(ne, construction, context)
            : new TsNewExpression(
                IrToTsTypeMapper.ExceptionClasses.ClassOf(exceptionType).ValueReference(),
                positionalArgs
            );

    private static TsExpression MapLiteral(IrLiteral lit, IrToTsBridgeContext context) =>
        lit.Kind switch
        {
            IrLiteralKind.Null => new TsLiteral("null"),
            IrLiteralKind.Boolean => new TsLiteral((bool)lit.Value! ? "true" : "false"),
            IrLiteralKind.String => new TsStringLiteral((string)lit.Value!),
            IrLiteralKind.Char => new TsStringLiteral(lit.Value?.ToString() ?? ""),
            IrLiteralKind.Default => new TsLiteral("undefined"),
            // Decimal literals (1.5m / implicit-to-decimal conversions) must
            // wrap as decimal.js Decimal instances so downstream arithmetic
            // (already method-call shaped by the extractor) has the correct
            // receiver type. The extractor passes through the raw source
            // token text so precision is preserved. The origin carries the
            // decimal.js import to the collector (issue #477).
            IrLiteralKind.Decimal => MapDecimalLiteral(lit, context),
            // BigInteger literals use the native bigint suffix `n`, and so do
            // 64-bit ones (spec 012 FR-007).
            IrLiteralKind.BigInteger or IrLiteralKind.Int64 or IrLiteralKind.UInt64 =>
                BigIntLiteral(lit.Value),
            _ => new TsLiteral(FormatNumericValue(lit.Value)),
        };

    private static TsLiteral BigIntLiteral(object? value) => new(FormatNumericValue(value) + "n");

    private static TsExpression MapDecimalLiteral(IrLiteral literal, IrToTsBridgeContext context)
    {
        var text = FormatNumericValue(literal.Value);
        var value = new TsNewExpression(BclDecimalValueReference(), [new TsStringLiteral(text)]);
        var point = text.IndexOf('.');

        if (point < 0 || !text.EndsWith('0') || !UsesDecimalScaleText(context.Bcl))
            return value;

        return new TsTemplate(
            "withDecimalScale($0, $1)",
            Receiver: null,
            [value, new TsLiteral((text.Length - point - 1).ToString(CultureInfo.InvariantCulture))]
        )
        {
            RuntimeImports = ["withDecimalScale"],
        };
    }

    /// <summary>Register presentation scale only when the mapped default formatter reads it.</summary>
    private static bool UsesDecimalScaleText(DeclarativeMappingRegistry? mappings) =>
        mappings?.TryGetMethodsByFullName("decimal", nameof(ToString), out var entries) == true
        && entries
            .FirstOrDefault(entry =>
                entry.HasJsMapping
                && entry.MatchesOverload(0, [])
                && DeclarativeMappingRendering.MatchesArgFilter(entry, [])
            )
            ?.RuntimeImportsList.Contains("formatText") == true;

    private static string FormatNumericValue(object? value) =>
        value is IFormattable f
            ? f.ToString(null, CultureInfo.InvariantCulture)
            : value?.ToString() ?? "0";

    /// <summary>
    /// True when either side of a binary comparison is the IR null
    /// literal. Pairs with the loose <c>==</c> / <c>!=</c> emission path
    /// so <c>x == null</c> matches both <c>null</c> and <c>undefined</c>
    /// on the JS side — necessary for TS consumers that may produce
    /// <c>undefined</c> (absent optional property, uninitialized field)
    /// where the C# contract only knows about <c>null</c>.
    /// </summary>
    private static bool IsNullCompare(IrExpression? left, IrExpression? right) =>
        left is IrLiteral { Kind: IrLiteralKind.Null }
        || right is IrLiteral { Kind: IrLiteralKind.Null };

    /// <summary>
    /// Picks the JS operator token for an IR binary operator. Equal /
    /// NotEqual normally lower to strict <c>===</c> / <c>!==</c>, but
    /// when either operand is a null literal the bridge emits the loose
    /// <c>==</c> / <c>!=</c> form so that a TS consumer reading the
    /// compared expression cannot be tripped by an <c>undefined</c> that
    /// came across the boundary (Kotlin/JS uses the same strategy). C#
    /// does not expose <c>undefined</c>, so this relaxation is safe for
    /// round-trip semantics — only the JS-visible check broadens.
    /// </summary>
    private static string BinaryOperatorToken(
        IrBinaryOp op,
        IrExpression? left = null,
        IrExpression? right = null
    ) =>
        op switch
        {
            IrBinaryOp.Add => "+",
            IrBinaryOp.Subtract => "-",
            IrBinaryOp.Multiply => "*",
            IrBinaryOp.Divide => "/",
            IrBinaryOp.Modulo => "%",
            IrBinaryOp.Equal => IsNullCompare(left, right) ? "==" : "===",
            IrBinaryOp.NotEqual => IsNullCompare(left, right) ? "!=" : "!==",
            IrBinaryOp.LessThan => "<",
            IrBinaryOp.LessThanOrEqual => "<=",
            IrBinaryOp.GreaterThan => ">",
            IrBinaryOp.GreaterThanOrEqual => ">=",
            IrBinaryOp.LogicalAnd => "&&",
            IrBinaryOp.LogicalOr => "||",
            IrBinaryOp.BitwiseAnd => "&",
            IrBinaryOp.BitwiseOr => "|",
            IrBinaryOp.BitwiseXor => "^",
            IrBinaryOp.LeftShift => "<<",
            IrBinaryOp.RightShift => ">>",
            IrBinaryOp.UnsignedRightShift => ">>>",
            IrBinaryOp.NullCoalescing => "??",
            IrBinaryOp.Assign => "=",
            IrBinaryOp.AddAssign => "+=",
            IrBinaryOp.SubtractAssign => "-=",
            IrBinaryOp.MultiplyAssign => "*=",
            IrBinaryOp.DivideAssign => "/=",
            IrBinaryOp.ModuloAssign => "%=",
            IrBinaryOp.BitwiseAndAssign => "&=",
            IrBinaryOp.BitwiseOrAssign => "|=",
            IrBinaryOp.BitwiseXorAssign => "^=",
            IrBinaryOp.LeftShiftAssign => "<<=",
            IrBinaryOp.RightShiftAssign => ">>=",
            IrBinaryOp.UnsignedRightShiftAssign => ">>>=",
            IrBinaryOp.NullCoalescingAssign => "??=",
            IrBinaryOp.IntegerDivide => throw new System.Diagnostics.UnreachableException(
                "Integer division has no JS operator; it lowers through MapIntegerDivision."
            ),
            IrBinaryOp.BooleanAnd or IrBinaryOp.BooleanOr or IrBinaryOp.BooleanXor =>
                throw new System.Diagnostics.UnreachableException(
                    "Boolean logic has no JS operator; it lowers through MapBooleanLogic."
                ),
            IrBinaryOp.ValueEqual or IrBinaryOp.ValueNotEqual or IrBinaryOp.DefaultEqual =>
                throw new System.Diagnostics.UnreachableException(
                    "Value equality has no JS operator; it lowers through a runtime helper."
                ),
            _ => "?",
        };

    private static string PrefixOperatorToken(IrUnaryOp op) =>
        op switch
        {
            IrUnaryOp.Negate => "-",
            IrUnaryOp.LogicalNot => "!",
            IrUnaryOp.BitwiseNot => "~",
            IrUnaryOp.Increment => "++",
            IrUnaryOp.Decrement => "--",
            _ => "",
        };

    private static string PostfixOperatorToken(IrUnaryOp op) =>
        op switch
        {
            IrUnaryOp.Increment => "++",
            IrUnaryOp.Decrement => "--",
            IrUnaryOp.NonNullAssertion => "!",
            _ => "",
        };

    private static string FormatInner(IrExpression expr) =>
        expr is IrIdentifier id ? id.Name : expr.GetType().Name;

    /// <summary>
    /// <paramref name="expression"/>, when it is a call or a <c>new</c>, with
    /// <see cref="InlinedSpreadLiterals(IReadOnlyList{TsExpression})"/> applied to its
    /// arguments. Done on the finished expression, after evaluation order and
    /// template binding have taken their positions from the arguments.
    /// </summary>
    internal static TsExpression InlinedSpreadLiterals(TsExpression expression) =>
        expression switch
        {
            TsCallExpression call when HasSpreadLiteral(call.Arguments) => call with
            {
                Arguments = InlinedSpreadLiterals(call.Arguments),
            },
            TsNewExpression construction when HasSpreadLiteral(construction.Arguments) =>
                construction with
                {
                    Arguments = InlinedSpreadLiterals(construction.Arguments),
                },
            _ => expression,
        };

    /// <summary>
    /// The arguments of a call, <c>new</c> or <c>super(...)</c>, with a spread array
    /// literal (<c>...[a, b]</c>) replaced by its elements (<c>a, b</c>): the same
    /// values in the same order, without allocating an array only to spread it. An
    /// element that is itself a spread stays one.
    /// </summary>
    internal static IReadOnlyList<TsExpression> InlinedSpreadLiterals(
        IReadOnlyList<TsExpression> arguments
    ) =>
        HasSpreadLiteral(arguments)
            ?
            [
                .. arguments.SelectMany(argument =>
                    argument is TsSpreadExpression { Expression: TsArrayLiteral literal }
                        ? literal.Elements
                        : [argument]
                ),
            ]
            : arguments;

    private static bool HasSpreadLiteral(IReadOnlyList<TsExpression> arguments) =>
        arguments.Any(argument => argument is TsSpreadExpression { Expression: TsArrayLiteral });
}
