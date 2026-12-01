using Metano.Compiler.Analysis;
using Metano.Compiler.Extraction;
using Metano.Compiler.IR;
using Metano.Compiler.Mappings;
using Metano.Compiler.TypeScript.AST;
using Metano.Compiler.TypeScript.Transformation;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// Lowers a JSX component record (an <see cref="IrClassDeclaration"/> whose
/// <see cref="IrTypeSemantics.IsJsxComponent"/> is true) into a SolidJS-style
/// TSX function component:
/// <list type="number">
///   <item>an <c>export type &lt;Name&gt;Props = { … }</c> alias with one
///   optional member per settable property (<c>init</c>/<c>set</c>) and record
///   positional parameter (computed / get-only / <c>[Ignore]</c> members
///   excluded);</item>
///   <item>an <c>export function &lt;Name&gt;(props: &lt;Name&gt;Props)</c>
///   whose body is the lowered <c>Render()</c> body;</item>
///   <item>for every prop referenced in the body, a hoisted
///   <c>const props$&lt;camel&gt; = props.&lt;camel&gt; ?? &lt;default&gt;;</c>
///   with the referencing <c>this.&lt;Prop&gt;</c> reads rewritten to that
///   local.</item>
/// </list>
/// A JSX component never emits a class, <c>equals</c>/<c>hashCode</c>/<c>with</c>,
/// or constructor — it is purely a function + props type.
/// </summary>
public static class IrToTsJsxComponentBridge
{
    /// <summary>The C# render entry method on the <c>[JsxComponentBuilder]</c> base.</summary>
    private const string RenderMethod = "Render";

    /// <summary>Prefix for hoisted prop locals (<c>props$count</c>).</summary>
    private const string HoistPrefix = "props$";

    /// <summary>
    /// Emits the props type alias + function component for
    /// <paramref name="ir"/> into <paramref name="sink"/>.
    /// <paramref name="componentName"/> is the resolved TS name (honoring
    /// <c>[Name]</c>); the props type is <c>&lt;componentName&gt;Props</c> and
    /// the single parameter is <c>props: &lt;componentName&gt;Props</c>.
    /// </summary>
    internal static void Convert(
        IrClassDeclaration ir,
        string componentName,
        List<TsTopLevel> sink,
        IrToTsBridgeContext context
    )
    {
        var propsTypeName = componentName + "Props";

        var props = CollectProps(ir);

        // T016 — props type alias. Every member is optional.
        var fields = props
            .Select(p => new TsObjectTypeField(
                TypeScriptNaming.ToCamelCaseMember(p.SourceName),
                IrToTsTypeMapper.Map(p.Type),
                Optional: true
            ))
            .ToList();
        sink.Add(new TsTypeAlias(propsTypeName, new TsObjectType(fields)));

        // T017/T018 — function body: render body lowered, prop reads rewritten,
        // referenced props hoisted.
        var renderBody = FindRenderBody(ir);
        var (rewrittenBody, referenced) = RewritePropReferences(renderBody, props);

        var statements = new List<TsStatement>();

        foreach (var prop in props)
        {
            if (!referenced.Contains(prop.SourceName))
                continue;
            statements.Add(BuildHoist(prop, context));
        }

        statements.AddRange(IrToTsStatementBridge.MapBody(rewrittenBody, context));

        sink.Add(
            new TsFunction(
                componentName,
                [new TsParameter("props", new TsNamedType(propsTypeName))],
                ReturnType: null,
                statements
            )
        );
    }

    /// <summary>
    /// A prop sourced either from a settable property or a record positional
    /// parameter. <see cref="SourceName"/> is the original C# name (used for
    /// camelCasing, the hoist local, and the <c>this.&lt;Name&gt;</c> rewrite
    /// match); <see cref="Initializer"/> carries an explicit
    /// <c>= value</c> default when present.
    /// </summary>
    private sealed record PropInfo(string SourceName, IrTypeRef Type, IrExpression? Initializer);

    /// <summary>
    /// Collects component props: every non-static settable property
    /// (<c>GetSet</c>/<c>GetInit</c>) that is not computed (no getter body),
    /// not <c>[Ignore]</c>, plus every record positional parameter. Order is
    /// declaration order (properties first, then positional parameters) — the
    /// golden tests pin it.
    /// </summary>
    private static List<PropInfo> CollectProps(IrClassDeclaration ir)
    {
        var props = new List<PropInfo>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        if (ir.Members is { } members)
        {
            foreach (var member in members)
            {
                if (member is not IrPropertyDeclaration prop)
                    continue;
                if (prop.IsStatic)
                    continue;
                if (
                    prop.Accessors
                    is not (IrPropertyAccessors.GetSet or IrPropertyAccessors.GetInit)
                )
                    continue;
                // Computed/expression-bodied getters are not settable state.
                if (prop.Semantics is { HasGetterBody: true })
                    continue;
                if (HasIgnore(prop.Attributes))
                    continue;
                if (seen.Add(prop.Name))
                    props.Add(new PropInfo(prop.Name, prop.Type, prop.Initializer));
            }
        }

        // Record positional parameters become props as well (FR-003).
        if (ir.Constructor is { } ctor)
        {
            foreach (var ctorParam in ctor.Parameters)
            {
                if (ctorParam.Promotion == IrParameterPromotion.None)
                    continue;
                var param = ctorParam.Parameter;
                if (seen.Add(param.Name))
                    props.Add(new PropInfo(param.Name, param.Type, param.DefaultValue));
            }
        }

        return props;
    }

    private static bool HasIgnore(IReadOnlyList<IrAttribute>? attributes) =>
        attributes is not null
        && attributes.Any(a => string.Equals(a.Name, "Ignore", StringComparison.Ordinal));

    /// <summary>
    /// Finds the overridden render method's body. Matches the method named
    /// <c>Render</c> (the <c>[JsxComponentBuilder]</c> entry that returns the
    /// marked element type); returns an empty body when absent so the function
    /// still emits.
    /// </summary>
    private static IReadOnlyList<IrStatement> FindRenderBody(IrClassDeclaration ir)
    {
        if (ir.Members is not { } members)
            return [];
        foreach (var member in members)
        {
            if (
                member is IrMethodDeclaration { Name: RenderMethod, Body: { } body }
                && !member.IsStatic
            )
                return body;
        }
        return [];
    }

    /// <summary>
    /// Builds the hoisted <c>const props$&lt;camel&gt; = props.&lt;camel&gt; ?? &lt;default&gt;;</c>
    /// for a referenced prop. The default is the prop's explicit initializer
    /// when present, otherwise the C# type default (numeric → <c>0</c>, bool →
    /// <c>false</c>, everything else → <c>null</c>).
    /// </summary>
    private static TsStatement BuildHoist(PropInfo prop, IrToTsBridgeContext context)
    {
        var camel = TypeScriptNaming.ToCamelCaseMember(prop.SourceName);
        var local = HoistPrefix + camel;
        var propsAccess = new TsPropertyAccess(new TsIdentifier("props"), camel);

        var defaultValue = prop.Initializer is not null
            ? IrToTsExpressionBridge.Map(prop.Initializer, context)
            : DefaultForType(prop.Type);

        var initializer = new TsBinaryExpression(propsAccess, "??", defaultValue);
        return new TsVariableDeclaration(local, initializer, Const: true);
    }

    /// <summary>
    /// The C# <c>default(T)</c> literal for a prop type: <c>0</c> for numeric
    /// primitives, <c>false</c> for booleans, and <c>null</c> for strings,
    /// reference types, and nullable types (matching the
    /// <c>T | null = null</c> convention).
    /// </summary>
    private static TsExpression DefaultForType(IrTypeRef type) =>
        type switch
        {
            IrPrimitiveTypeRef { Primitive: IrPrimitive.Boolean } => new TsLiteral("false"),
            IrPrimitiveTypeRef { Primitive: IrPrimitive.Int64 or IrPrimitive.UInt64 } =>
                IrToTsClassBridge.SixtyFourBitZero(),
            IrPrimitiveTypeRef p when IsNumericPrimitive(p.Primitive) => new TsLiteral("0"),
            _ => new TsLiteral("null"),
        };

    private static bool IsNumericPrimitive(IrPrimitive primitive) =>
        primitive
            is IrPrimitive.Byte
                or IrPrimitive.Int16
                or IrPrimitive.Int32
                or IrPrimitive.Float32
                or IrPrimitive.Float64
                or IrPrimitive.Decimal;

    // ─── Prop-reference rewrite ─────────────────────────────────────────────
    //
    // A read of a prop inside the render body is `this.<Prop>` (the extractor
    // promotes the implicit-this shorthand). Each such read is rewritten to the
    // hoisted local `props$<camel>` and the prop is recorded as referenced so
    // its hoist is emitted. The walker recurses through every body node — most
    // importantly `IrNewExpression.Initializers` (JSX attributes + children)
    // and lambda bodies (event handlers) — so a prop read nested in JSX or a
    // handler is rewritten too.

    private static (
        IReadOnlyList<IrStatement> Body,
        HashSet<string> Referenced
    ) RewritePropReferences(IReadOnlyList<IrStatement> body, IReadOnlyList<PropInfo> props)
    {
        var propNames = new HashSet<string>(
            props.Select(p => p.SourceName),
            StringComparer.Ordinal
        );
        var referenced = new HashSet<string>(StringComparer.Ordinal);
        var rewritten = body.Select(s => RewriteStatement(s, propNames, referenced)).ToList();
        return (rewritten, referenced);
    }

    private static IReadOnlyList<IrStatement> RewriteList(
        IReadOnlyList<IrStatement> body,
        HashSet<string> propNames,
        HashSet<string> referenced
    ) => body.Select(s => RewriteStatement(s, propNames, referenced)).ToList();

    private static IrStatement RewriteStatement(
        IrStatement stmt,
        HashSet<string> propNames,
        HashSet<string> referenced
    ) =>
        stmt switch
        {
            IrLocalFunctionStatement local => RewriteLocalFunction(local, propNames, referenced),
            IrExpressionStatement es => new IrExpressionStatement(
                Rewrite(es.Expression, propNames, referenced)
            ),
            IrReturnStatement ret => new IrReturnStatement(
                ret.Value is null ? null : Rewrite(ret.Value, propNames, referenced)
            ),
            IrVariableDeclaration vd => vd with
            {
                Initializer = vd.Initializer is null
                    ? null
                    : Rewrite(vd.Initializer, propNames, referenced),
            },
            // A deconstructing declaration (`var (count, setCount) =
            // Solid.CreateSignal(Count)`) holds a prop read in its initializer;
            // descend so `this.Count` is rewritten to the hoisted local. The
            // bound element names are fresh locals, never prop reads.
            IrTupleDeconstruction td => td with
            {
                Initializer = Rewrite(td.Initializer, propNames, referenced),
            },
            IrIfStatement ifs => new IrIfStatement(
                Rewrite(ifs.Condition, propNames, referenced),
                RewriteList(ifs.Then, propNames, referenced),
                ifs.Else is null ? null : RewriteList(ifs.Else, propNames, referenced)
            ),
            IrThrowStatement th => new IrThrowStatement(
                Rewrite(th.Expression, propNames, referenced)
            ),
            IrForEachStatement fe => fe with
            {
                Collection = Rewrite(fe.Collection, propNames, referenced),
                Body = RewriteList(fe.Body, propNames, referenced),
            },
            IrForStatement fs => fs with
            {
                Initializers = fs
                    .Initializers.Select(i => RewriteStatement(i, propNames, referenced))
                    .ToList(),
                Condition = fs.Condition is null
                    ? null
                    : Rewrite(fs.Condition, propNames, referenced),
                Incrementors = fs
                    .Incrementors.Select(i => Rewrite(i, propNames, referenced))
                    .ToList(),
                Body = RewriteList(fs.Body, propNames, referenced),
            },
            IrWhileStatement ws => ws with
            {
                Condition = Rewrite(ws.Condition, propNames, referenced),
                Body = RewriteList(ws.Body, propNames, referenced),
            },
            IrDoWhileStatement dw => dw with
            {
                Body = RewriteList(dw.Body, propNames, referenced),
                Condition = Rewrite(dw.Condition, propNames, referenced),
            },
            IrBlockStatement block => new IrBlockStatement(
                RewriteList(block.Statements, propNames, referenced)
            ),
            IrSwitchStatement sw => sw with
            {
                Expression = Rewrite(sw.Expression, propNames, referenced),
                Cases = sw
                    .Cases.Select(c =>
                        c with
                        {
                            Labels = c
                                .Labels.Select(l =>
                                    l.MapExpressions(e => Rewrite(e, propNames, referenced))
                                )
                                .ToList(),
                            Body = RewriteList(c.Body, propNames, referenced),
                        }
                    )
                    .ToList(),
            },
            IrTryStatement ts => ts with
            {
                Body = RewriteList(ts.Body, propNames, referenced),
                Catches = ts
                    .Catches?.Select(c =>
                        c with
                        {
                            Filter = c.Filter is null
                                ? null
                                : Rewrite(c.Filter, propNames, referenced),
                            Body = RewriteList(c.Body, propNames, referenced),
                        }
                    )
                    .ToList(),
                Finally = ts.Finally is null
                    ? null
                    : RewriteList(ts.Finally, propNames, referenced),
            },
            IrInlineCodeStatement inlineCode => inlineCode with
            {
                Parts = IrInlineCodeParts.MapHoles(inlineCode.Parts, hole =>
                    Rewrite(hole, propNames, referenced)
                ),
            },
            // True leaves — no nested expression/statement to descend into.
            IrBreakStatement
            or IrContinueStatement
            or IrYieldBreakStatement
            or IrRethrowStatement => stmt,
            // Fail loud instead of silently passing an unhandled node through: a
            // prop read nested inside an un-rewritten node would leak as a `this`
            // reference into the function component (no `this` at runtime). A new
            // IR statement kind must add an explicit arm here.
            _ => throw new NotSupportedException(
                $"JSX prop-reference rewrite does not handle IR statement node "
                    + $"'{stmt.GetType().Name}'. Add an explicit arm so a prop read nested "
                    + "inside it is hoisted rather than leaking as a `this` reference."
            ),
        };

    private static IrLocalFunctionStatement RewriteLocalFunction(
        IrLocalFunctionStatement local,
        HashSet<string> propNames,
        HashSet<string> referenced
    )
    {
        var body = local.Function.Body is null
            ? null
            : RewriteList(local.Function.Body, propNames, referenced);

        return local with
        {
            Function = local.Function with { Body = body },
            UsesContainingInstance =
                local.UsesContainingInstance
                && body is not null
                && body.Any(ContainsContainingInstance),
        };
    }

    private static bool ContainsContainingInstance(IrStatement statement) =>
        IrNodeChildren.ExpressionsOf(statement).Any(ContainsContainingInstance)
        || IrNodeChildren.StatementsOf(statement).Any(ContainsContainingInstance);

    private static bool ContainsContainingInstance(IrExpression expression) =>
        expression
            is IrThisExpression
                or IrBaseExpression
                or IrBaseObjectMemberCall { Member: IrObjectMember.Equals }
        || IrNodeChildren.ExpressionsOf(expression).Any(ContainsContainingInstance)
        || IrNodeChildren.StatementsOf(expression).Any(ContainsContainingInstance);

    internal static IrExpression Rewrite(
        IrExpression expr,
        HashSet<string> propNames,
        HashSet<string> referenced
    )
    {
        // The rewrite target: a prop read through the implicit-this shorthand.
        if (
            expr is IrMemberAccess { Target: IrThisExpression, MemberName: var name }
            && propNames.Contains(name)
        )
        {
            referenced.Add(name);
            return new IrIdentifier(HoistPrefix + TypeScriptNaming.ToCamelCaseMember(name));
        }

        return expr switch
        {
            IrMemberAccess ma => ma with { Target = Rewrite(ma.Target, propNames, referenced) },
            IrElementAccess ea => ea with
            {
                Target = Rewrite(ea.Target, propNames, referenced),
                Index = Rewrite(ea.Index, propNames, referenced),
            },
            IrIndexerUpdateExpression update => update with
            {
                Element = update.Element with
                {
                    Receiver = Rewrite(update.Element.Receiver, propNames, referenced),
                    Index = Rewrite(update.Element.Index, propNames, referenced),
                },
                NewValue = Rewrite(update.NewValue, propNames, referenced),
            },
            IrFromEndElementAccess fromEnd => fromEnd with
            {
                Receiver = Rewrite(fromEnd.Receiver, propNames, referenced),
                Offset = Rewrite(fromEnd.Offset, propNames, referenced),
            },
            IrCollectionInitialization initialization => initialization with
            {
                Creation = Rewrite(initialization.Creation, propNames, referenced),
                Comparer = initialization.Comparer is null
                    ? null
                    : Rewrite(initialization.Comparer, propNames, referenced),
                Elements = initialization
                    .Elements.Select(element =>
                        (IReadOnlyList<IrExpression>)
                            element.Select(value => Rewrite(value, propNames, referenced)).ToList()
                    )
                    .ToList(),
            },
            IrArrayToCollectionConversion conversion => conversion with
            {
                Value = Rewrite(conversion.Value, propNames, referenced),
            },
            IrListInterfaceCast cast => cast with
            {
                Value = Rewrite(cast.Value, propNames, referenced),
            },
            IrSliceExpression slice => slice with
            {
                Target = Rewrite(slice.Target, propNames, referenced),
                Start = slice.Start is null ? null : Rewrite(slice.Start, propNames, referenced),
                End = slice.End is null ? null : Rewrite(slice.End, propNames, referenced),
            },
            IrNullConditionalAccess nca => nca with
            {
                Receiver = Rewrite(nca.Receiver, propNames, referenced),
                WhenNotNull = Rewrite(nca.WhenNotNull, propNames, referenced),
            },
            IrCallExpression call => call with
            {
                Target = Rewrite(call.Target, propNames, referenced),
                Arguments = call
                    .Arguments.Select(a =>
                        a with
                        {
                            Value = Rewrite(a.Value, propNames, referenced),
                        }
                    )
                    .ToList(),
            },
            // The object-default base call carries no receiver `this`, but
            // its arguments can hold one (`base.Equals(this.x)`) — descend.
            IrBaseObjectMemberCall baseCall => baseCall with
            {
                Arguments = baseCall
                    .Arguments.Select(a =>
                        a with
                        {
                            Value = Rewrite(a.Value, propNames, referenced),
                        }
                    )
                    .ToList(),
            },
            IrNewExpression ne => ne with
            {
                Arguments = ne
                    .Arguments.Select(a =>
                        a with
                        {
                            Value = Rewrite(a.Value, propNames, referenced),
                        }
                    )
                    .ToList(),
                Initializers = ne.Initializers is null
                    ? null
                    : ne
                        .Initializers.Select(i =>
                            i with
                            {
                                Value = Rewrite(i.Value, propNames, referenced),
                            }
                        )
                        .ToList(),
            },
            IrBinaryExpression bin => bin with
            {
                Left = Rewrite(bin.Left, propNames, referenced),
                Right = Rewrite(bin.Right, propNames, referenced),
            },
            IrUnaryExpression un => un with
            {
                Operand = Rewrite(un.Operand, propNames, referenced),
            },
            IrConditionalExpression cond => cond with
            {
                Condition = Rewrite(cond.Condition, propNames, referenced),
                WhenTrue = Rewrite(cond.WhenTrue, propNames, referenced),
                WhenFalse = Rewrite(cond.WhenFalse, propNames, referenced),
            },
            IrCastExpression cast => cast with
            {
                Expression = Rewrite(cast.Expression, propNames, referenced),
            },
            IrNumericConversion conversion => conversion with
            {
                Operand = Rewrite(conversion.Operand, propNames, referenced),
            },
            IrUserOperatorApplication application => application with
            {
                Operands = application
                    .Operands.Select(operand => Rewrite(operand, propNames, referenced))
                    .ToList(),
            },
            IrUserOperatorStore store => store with
            {
                SourceForm = Rewrite(store.SourceForm, propNames, referenced),
                ReadModifyWrite = Rewrite(store.ReadModifyWrite, propNames, referenced),
            },
            IrUserConversion userConversion => userConversion with
            {
                Operand = Rewrite(userConversion.Operand, propNames, referenced),
                SourceForm = Rewrite(userConversion.SourceForm, propNames, referenced),
            },
            IrIntegerOverflow overflow => overflow with
            {
                Value = Rewrite(overflow.Value, propNames, referenced),
            },
            IrAwaitExpression aw => aw with
            {
                Expression = Rewrite(aw.Expression, propNames, referenced),
            },
            IrThrowExpression th => th with
            {
                Expression = Rewrite(th.Expression, propNames, referenced),
            },
            IrArrayLiteral arr => arr with
            {
                Elements = arr.Elements.Select(e => Rewrite(e, propNames, referenced)).ToList(),
            },
            IrArrayCreation creation => creation with
            {
                Length = Rewrite(creation.Length, propNames, referenced),
            },
            IrTupleLiteral tuple => tuple with
            {
                Elements = tuple.Elements.Select(e => Rewrite(e, propNames, referenced)).ToList(),
            },
            IrTupleEqualityExpression tupleEquality => tupleEquality with
            {
                Left = Rewrite(tupleEquality.Left, propNames, referenced),
                Right = Rewrite(tupleEquality.Right, propNames, referenced),
            },
            IrSpreadExpression spread => spread with
            {
                Expression = Rewrite(spread.Expression, propNames, referenced),
            },
            IrLambdaExpression lambda => lambda with
            {
                Body = RewriteList(lambda.Body, propNames, referenced),
            },
            IrWithExpression w => w with
            {
                Source = Rewrite(w.Source, propNames, referenced),
                Assignments = w
                    .Assignments.Select(a =>
                        a with
                        {
                            Value = Rewrite(a.Value, propNames, referenced),
                        }
                    )
                    .ToList(),
            },
            IrStringInterpolation interp => interp with
            {
                Parts = interp
                    .Parts.Select(p =>
                        p is IrInterpolationExpression ie
                            ? ie with
                            {
                                Expression = Rewrite(ie.Expression, propNames, referenced),
                            }
                            : p
                    )
                    .ToList(),
            },
            // [Emit]/[Import] call sites (e.g. `Solid.CreateSignal(Count)`)
            // lower to a template during extraction; a prop read survives as a
            // template argument / receiver, so the rewrite must descend here
            // too — otherwise `this.Count` leaks past the hoist (checklist #5).
            IrTemplateExpression tpl => tpl with
            {
                Receiver = tpl.Receiver is null
                    ? null
                    : Rewrite(tpl.Receiver, propNames, referenced),
                Arguments = tpl.Arguments.Select(a => Rewrite(a, propNames, referenced)).ToList(),
            },
            IrTypeCheck tc => tc with
            {
                Expression = Rewrite(tc.Expression, propNames, referenced),
            },
            IrYieldExpression ye => ye with
            {
                Value = ye.Value is null ? null : Rewrite(ye.Value, propNames, referenced),
            },
            IrObjectLiteral ol => ol with
            {
                Properties = ol
                    .Properties.Select(p => (p.Name, Rewrite(p.Value, propNames, referenced)))
                    .ToList(),
            },
            IrIsPatternExpression ip => ip with
            {
                Expression = Rewrite(ip.Expression, propNames, referenced),
            },
            IrSwitchExpression sw => sw with
            {
                Scrutinee = Rewrite(sw.Scrutinee, propNames, referenced),
                Arms = sw
                    .Arms.Select(arm =>
                        arm with
                        {
                            WhenClause = arm.WhenClause is null
                                ? null
                                : Rewrite(arm.WhenClause, propNames, referenced),
                            Result = Rewrite(arm.Result, propNames, referenced),
                        }
                    )
                    .ToList(),
            },
            IrLetExpression le => le with
            {
                Value = Rewrite(le.Value, propNames, referenced),
                Body = Rewrite(le.Body, propNames, referenced),
            },
            IrSequenceExpression sequence => sequence with
            {
                Effects = sequence.Effects.Select(e => Rewrite(e, propNames, referenced)).ToList(),
                Result = Rewrite(sequence.Result, propNames, referenced),
            },
            IrOutArgumentCall outCall => outCall.MapExpressions(e =>
                Rewrite(e, propNames, referenced)
            ),
            IrRuntimeHelperCall rh => rh with
            {
                Arguments = rh.Arguments.Select(a => Rewrite(a, propNames, referenced)).ToList(),
            },
            // A LINQ chain (`Items.Select(x => …)`) holds prop reads in its source
            // and in each stage's argument lambdas — descend both so e.g.
            // `this.Items` is hoisted. (The Phase-B Queryable expr-tree is null on
            // the JSX path and carries closure captures, not this-prop reads.)
            IrLinqChain linq => linq with
            {
                Source = Rewrite(linq.Source, propNames, referenced),
                Stages = linq
                    .Stages.Select(stage =>
                        stage with
                        {
                            Arguments = stage
                                .Arguments.Select(a => Rewrite(a, propNames, referenced))
                                .ToList(),
                        }
                    )
                    .ToList(),
            },
            IrInlineCodeExpression inlineCode => inlineCode with
            {
                Parts = IrInlineCodeParts.MapHoles(inlineCode.Parts, hole =>
                    Rewrite(hole, propNames, referenced)
                ),
            },
            IrUnsafeCastExpression unsafeCast => unsafeCast with
            {
                Value = Rewrite(unsafeCast.Value, propNames, referenced),
            },
            IrAsDynamicExpression asDynamic => asDynamic with
            {
                Value = Rewrite(asDynamic.Value, propNames, referenced),
            },
            IrBoxExpression box => box with { Value = Rewrite(box.Value, propNames, referenced) },
            IrUnboxExpression unbox => unbox with
            {
                Value = Rewrite(unbox.Value, propNames, referenced),
            },
            IrTextValue text => text with { Value = Rewrite(text.Value, propNames, referenced) },
            // True leaves — no nested expression to descend into. An
            // unsupported placeholder was already reported by the extractor.
            IrLiteral
            or IrIdentifier
            or IrTypeReference
            or IrThisExpression
            or IrBaseExpression
            or IrConditionalReceiver
            or IrUnsupportedExpression => expr,
            // Fail loud instead of silently passing an unhandled node through: a
            // prop read nested inside an un-rewritten node would leak as a `this`
            // reference into the function component (no `this` at runtime). A new
            // IR expression kind must add an explicit arm here.
            _ => throw new NotSupportedException(
                $"JSX prop-reference rewrite does not handle IR expression node "
                    + $"'{expr.GetType().Name}'. Add an explicit arm so a prop read nested "
                    + "inside it is hoisted rather than leaking as a `this` reference."
            ),
        };
    }
}
