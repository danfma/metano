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
        var locals = new LocalFunctionCaptureRemap();

        // RewriteList allocates every tracked body list, including branches, lambda
        // bodies and local-function bodies; none aliases a list in the input IR.
        // The rebuilt records and lists are exclusively owned here and unpublished
        // until this method returns. CapturingDeclarations only reads them, so Apply
        // may replace local declarations in these lists before publishing the result.
        // Keep this invariant if the walker ever starts reusing unchanged body lists.
        var rewritten = RewriteList(body, propNames, referenced, locals);
        var capturing = ContainingInstanceUsage.CapturingDeclarations(rewritten);
        locals.Apply(capturing);

        return (rewritten, referenced);
    }

    private static IReadOnlyList<IrStatement> RewriteList(
        IReadOnlyList<IrStatement> body,
        HashSet<string> propNames,
        HashSet<string> referenced,
        LocalFunctionCaptureRemap? capturing = null
    )
    {
        var rewritten = body.Select(s => RewriteStatement(s, propNames, referenced, capturing))
            .ToList();

        capturing?.Track(rewritten);
        return rewritten;
    }

    private static IrStatement RewriteStatement(
        IrStatement stmt,
        HashSet<string> propNames,
        HashSet<string> referenced,
        LocalFunctionCaptureRemap? capturing = null
    ) =>
        stmt switch
        {
            IrLocalFunctionStatement local => RewriteLocalFunction(
                local,
                propNames,
                referenced,
                capturing
            ),
            IrExpressionStatement es => new IrExpressionStatement(
                Rewrite(es.Expression, propNames, referenced, capturing)
            ),
            IrReturnStatement ret => new IrReturnStatement(
                ret.Value is null ? null : Rewrite(ret.Value, propNames, referenced, capturing)
            ),
            IrVariableDeclaration vd => vd with
            {
                Initializer = vd.Initializer is null
                    ? null
                    : Rewrite(vd.Initializer, propNames, referenced, capturing),
            },
            // A deconstructing declaration can hold a prop read in its initializer.
            // descend so `this.Count` is rewritten to the hoisted local. The
            // bound element names are fresh locals, never prop reads.
            IrTupleDeconstruction td => td with
            {
                Initializer = Rewrite(td.Initializer, propNames, referenced, capturing),
            },
            IrIfStatement ifs => new IrIfStatement(
                Rewrite(ifs.Condition, propNames, referenced, capturing),
                RewriteList(ifs.Then, propNames, referenced, capturing),
                ifs.Else is null ? null : RewriteList(ifs.Else, propNames, referenced, capturing)
            ),
            IrLockGateCheckStatement gateCheck => gateCheck with
            {
                Gate = Rewrite(gateCheck.Gate, propNames, referenced, capturing),
            },
            IrThrowStatement th => new IrThrowStatement(
                Rewrite(th.Expression, propNames, referenced, capturing)
            ),
            IrForEachStatement fe => fe with
            {
                Collection = Rewrite(fe.Collection, propNames, referenced, capturing),
                Body = RewriteList(fe.Body, propNames, referenced, capturing),
            },
            IrForStatement fs => fs with
            {
                Initializers = fs
                    .Initializers.Select(i => RewriteStatement(i, propNames, referenced, capturing))
                    .ToList(),
                Condition = fs.Condition is null
                    ? null
                    : Rewrite(fs.Condition, propNames, referenced, capturing),
                Incrementors = fs
                    .Incrementors.Select(i => Rewrite(i, propNames, referenced, capturing))
                    .ToList(),
                Body = RewriteList(fs.Body, propNames, referenced, capturing),
            },
            IrWhileStatement ws => ws with
            {
                Condition = Rewrite(ws.Condition, propNames, referenced, capturing),
                Body = RewriteList(ws.Body, propNames, referenced, capturing),
            },
            IrDoWhileStatement dw => dw with
            {
                Body = RewriteList(dw.Body, propNames, referenced, capturing),
                Condition = Rewrite(dw.Condition, propNames, referenced, capturing),
            },
            IrBlockStatement block => new IrBlockStatement(
                RewriteList(block.Statements, propNames, referenced, capturing)
            ),
            IrSwitchStatement sw => sw with
            {
                Expression = Rewrite(sw.Expression, propNames, referenced, capturing),
                Cases = sw
                    .Cases.Select(c =>
                        c with
                        {
                            Labels = c
                                .Labels.Select(l =>
                                    l.MapExpressions(e =>
                                        Rewrite(e, propNames, referenced, capturing)
                                    )
                                )
                                .ToList(),
                            Body = RewriteList(c.Body, propNames, referenced, capturing),
                        }
                    )
                    .ToList(),
            },
            IrTryStatement ts => ts with
            {
                Body = RewriteList(ts.Body, propNames, referenced, capturing),
                Catches = ts
                    .Catches?.Select(c =>
                        c with
                        {
                            Filter = c.Filter is null
                                ? null
                                : Rewrite(c.Filter, propNames, referenced, capturing),
                            Body = RewriteList(c.Body, propNames, referenced, capturing),
                        }
                    )
                    .ToList(),
                Finally = ts.Finally is null
                    ? null
                    : RewriteList(ts.Finally, propNames, referenced, capturing),
            },
            IrInlineCodeStatement inlineCode => inlineCode with
            {
                Parts = IrInlineCodeParts.MapHoles(inlineCode.Parts, hole =>
                    Rewrite(hole, propNames, referenced, capturing)
                ),
            },
            // True leaves — no nested expression/statement to descend into.
            IrBreakStatement
            or IrContinueStatement
            or IrYieldBreakStatement
            or IrRethrowStatement
            or IrCommentStatement => stmt,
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
        HashSet<string> referenced,
        LocalFunctionCaptureRemap? capturing = null
    )
    {
        var body = local.Function.Body is null
            ? null
            : RewriteList(local.Function.Body, propNames, referenced, capturing);

        return local with
        {
            Function = local.Function with { Body = body },
        };
    }

    internal static IrExpression Rewrite(
        IrExpression expr,
        HashSet<string> propNames,
        HashSet<string> referenced,
        LocalFunctionCaptureRemap? capturing = null
    )
    {
        // A target may emit the retained call instead of the substituted expression.
        // Rewrite both forms without making every node arm duplicate this metadata rule.
        if (expr.BoundStaticCall is { MaterializedCall: { } materialized } boundCall)
        {
            return Rewrite(
                expr with
                {
                    BoundStaticCall = null,
                },
                propNames,
                referenced,
                capturing
            ) with
            {
                BoundStaticCall = boundCall with
                {
                    MaterializedCall = (IrCallExpression)Rewrite(
                        materialized,
                        propNames,
                        referenced,
                        capturing
                    ),
                },
            };
        }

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
            IrMemberAccess ma => ma with
            {
                Target = Rewrite(ma.Target, propNames, referenced, capturing),
            },
            IrElementAccess ea => ea with
            {
                Target = Rewrite(ea.Target, propNames, referenced, capturing),
                Index = Rewrite(ea.Index, propNames, referenced, capturing),
            },
            IrIndexerUpdateExpression update => update with
            {
                Element = update.Element with
                {
                    Receiver = Rewrite(update.Element.Receiver, propNames, referenced, capturing),
                    Index = Rewrite(update.Element.Index, propNames, referenced, capturing),
                },
                NewValue = Rewrite(update.NewValue, propNames, referenced, capturing),
            },
            IrFromEndElementAccess fromEnd => fromEnd with
            {
                Receiver = Rewrite(fromEnd.Receiver, propNames, referenced, capturing),
                Offset = Rewrite(fromEnd.Offset, propNames, referenced, capturing),
            },
            IrCollectionInitialization initialization => initialization with
            {
                Creation = Rewrite(initialization.Creation, propNames, referenced, capturing),
                Comparer = initialization.Comparer is null
                    ? null
                    : Rewrite(initialization.Comparer, propNames, referenced, capturing),
                Elements = initialization
                    .Elements.Select(element =>
                        (IReadOnlyList<IrExpression>)
                            element
                                .Select(value => Rewrite(value, propNames, referenced, capturing))
                                .ToList()
                    )
                    .ToList(),
            },
            IrArrayToCollectionConversion conversion => conversion with
            {
                Value = Rewrite(conversion.Value, propNames, referenced, capturing),
            },
            IrListInterfaceCast cast => cast with
            {
                Value = Rewrite(cast.Value, propNames, referenced, capturing),
            },
            IrSliceExpression slice => slice with
            {
                Target = Rewrite(slice.Target, propNames, referenced, capturing),
                Start = slice.Start is null
                    ? null
                    : Rewrite(slice.Start, propNames, referenced, capturing),
                End = slice.End is null
                    ? null
                    : Rewrite(slice.End, propNames, referenced, capturing),
            },
            IrNullConditionalAccess nca => nca with
            {
                Receiver = Rewrite(nca.Receiver, propNames, referenced, capturing),
                WhenNotNull = Rewrite(nca.WhenNotNull, propNames, referenced, capturing),
            },
            IrCallExpression call => call with
            {
                Target = Rewrite(call.Target, propNames, referenced, capturing),
                Arguments = call
                    .Arguments.Select(a =>
                        a with
                        {
                            Value = Rewrite(a.Value, propNames, referenced, capturing),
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
                            Value = Rewrite(a.Value, propNames, referenced, capturing),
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
                            Value = Rewrite(a.Value, propNames, referenced, capturing),
                        }
                    )
                    .ToList(),
                Initializers = ne.Initializers is null
                    ? null
                    : ne
                        .Initializers.Select(i =>
                            i with
                            {
                                Value = Rewrite(i.Value, propNames, referenced, capturing),
                            }
                        )
                        .ToList(),
            },
            IrBinaryExpression bin => bin with
            {
                Left = Rewrite(bin.Left, propNames, referenced, capturing),
                Right = Rewrite(bin.Right, propNames, referenced, capturing),
            },
            IrUnaryExpression un => un with
            {
                Operand = Rewrite(un.Operand, propNames, referenced, capturing),
            },
            IrConditionalExpression cond => cond with
            {
                Condition = Rewrite(cond.Condition, propNames, referenced, capturing),
                WhenTrue = Rewrite(cond.WhenTrue, propNames, referenced, capturing),
                WhenFalse = Rewrite(cond.WhenFalse, propNames, referenced, capturing),
            },
            IrCastExpression cast => cast with
            {
                Expression = Rewrite(cast.Expression, propNames, referenced, capturing),
            },
            IrNumericConversion conversion => conversion with
            {
                Operand = Rewrite(conversion.Operand, propNames, referenced, capturing),
            },
            IrUserOperatorApplication application => application with
            {
                Operands = application
                    .Operands.Select(operand => Rewrite(operand, propNames, referenced, capturing))
                    .ToList(),
            },
            IrUserOperatorStore store => store with
            {
                SourceForm = Rewrite(store.SourceForm, propNames, referenced, capturing),
                ReadModifyWrite = Rewrite(store.ReadModifyWrite, propNames, referenced, capturing),
            },
            IrUserConversion userConversion => userConversion with
            {
                Operand = Rewrite(userConversion.Operand, propNames, referenced, capturing),
                SourceForm = Rewrite(userConversion.SourceForm, propNames, referenced, capturing),
            },
            IrIntegerOverflow overflow => overflow with
            {
                Value = Rewrite(overflow.Value, propNames, referenced, capturing),
            },
            IrAwaitExpression aw => aw with
            {
                Expression = Rewrite(aw.Expression, propNames, referenced, capturing),
            },
            IrThrowExpression th => th with
            {
                Expression = Rewrite(th.Expression, propNames, referenced, capturing),
            },
            IrArrayLiteral arr => arr with
            {
                Elements = arr
                    .Elements.Select(e => Rewrite(e, propNames, referenced, capturing))
                    .ToList(),
            },
            IrArrayCreation creation => creation with
            {
                Length = Rewrite(creation.Length, propNames, referenced, capturing),
                ElementDefault = Rewrite(creation.ElementDefault, propNames, referenced, capturing),
            },
            IrTupleLiteral tuple => tuple with
            {
                Elements = tuple
                    .Elements.Select(e => Rewrite(e, propNames, referenced, capturing))
                    .ToList(),
            },
            IrTupleEqualityExpression tupleEquality => tupleEquality with
            {
                Left = Rewrite(tupleEquality.Left, propNames, referenced, capturing),
                Right = Rewrite(tupleEquality.Right, propNames, referenced, capturing),
            },
            IrSpreadExpression spread => spread with
            {
                Expression = Rewrite(spread.Expression, propNames, referenced, capturing),
            },
            IrLambdaExpression lambda => lambda with
            {
                Body = RewriteList(lambda.Body, propNames, referenced, capturing),
            },
            IrWithExpression w => w with
            {
                Source = Rewrite(w.Source, propNames, referenced, capturing),
                Assignments = w
                    .Assignments.Select(a =>
                        a with
                        {
                            Value = Rewrite(a.Value, propNames, referenced, capturing),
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
                                Expression = Rewrite(
                                    ie.Expression,
                                    propNames,
                                    referenced,
                                    capturing
                                ),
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
                    : Rewrite(tpl.Receiver, propNames, referenced, capturing),
                Arguments = tpl
                    .Arguments.Select(a => Rewrite(a, propNames, referenced, capturing))
                    .ToList(),
            },
            IrTypeCheck tc => tc with
            {
                Expression = Rewrite(tc.Expression, propNames, referenced, capturing),
            },
            IrYieldExpression ye => ye with
            {
                Value = ye.Value is null
                    ? null
                    : Rewrite(ye.Value, propNames, referenced, capturing),
            },
            IrObjectLiteral ol => ol with
            {
                Properties = ol
                    .Properties.Select(p =>
                        (p.Name, Rewrite(p.Value, propNames, referenced, capturing))
                    )
                    .ToList(),
            },
            IrIsPatternExpression ip => ip with
            {
                Expression = Rewrite(ip.Expression, propNames, referenced, capturing),
            },
            IrSwitchExpression sw => sw with
            {
                Scrutinee = Rewrite(sw.Scrutinee, propNames, referenced, capturing),
                Arms = sw
                    .Arms.Select(arm =>
                        arm with
                        {
                            WhenClause = arm.WhenClause is null
                                ? null
                                : Rewrite(arm.WhenClause, propNames, referenced, capturing),
                            Result = Rewrite(arm.Result, propNames, referenced, capturing),
                        }
                    )
                    .ToList(),
            },
            IrLetExpression le => le with
            {
                Value = Rewrite(le.Value, propNames, referenced, capturing),
                Body = Rewrite(le.Body, propNames, referenced, capturing),
            },
            IrSequenceExpression sequence => sequence with
            {
                Effects = sequence
                    .Effects.Select(e => Rewrite(e, propNames, referenced, capturing))
                    .ToList(),
                Result = Rewrite(sequence.Result, propNames, referenced, capturing),
            },
            IrOutArgumentCall outCall => outCall.MapExpressions(e =>
                Rewrite(e, propNames, referenced, capturing)
            ),
            IrEventSubscription subscription => subscription with
            {
                Receiver = Rewrite(subscription.Receiver, propNames, referenced, capturing),
                Handler = Rewrite(subscription.Handler, propNames, referenced, capturing),
            },
            IrRuntimeHelperCall rh => rh with
            {
                Arguments = rh
                    .Arguments.Select(a => Rewrite(a, propNames, referenced, capturing))
                    .ToList(),
            },
            // A LINQ chain (`Items.Select(x => …)`) holds prop reads in its source
            // and in each stage's argument lambdas — descend both so e.g.
            // `this.Items` is hoisted. (The Phase-B Queryable expr-tree is null on
            // the JSX path and carries closure captures, not this-prop reads.)
            IrLinqChain linq => linq with
            {
                Source = Rewrite(linq.Source, propNames, referenced, capturing),
                Stages = linq
                    .Stages.Select(stage =>
                        stage with
                        {
                            Arguments = stage
                                .Arguments.Select(a => Rewrite(a, propNames, referenced, capturing))
                                .ToList(),
                        }
                    )
                    .ToList(),
            },
            IrInlineCodeExpression inlineCode => inlineCode with
            {
                Parts = IrInlineCodeParts.MapHoles(inlineCode.Parts, hole =>
                    Rewrite(hole, propNames, referenced, capturing)
                ),
            },
            IrUnsafeCastExpression unsafeCast => unsafeCast with
            {
                Value = Rewrite(unsafeCast.Value, propNames, referenced, capturing),
            },
            IrAsDynamicExpression asDynamic => asDynamic with
            {
                Value = Rewrite(asDynamic.Value, propNames, referenced, capturing),
            },
            IrBoxExpression box => box with
            {
                Value = Rewrite(box.Value, propNames, referenced, capturing),
            },
            IrUnboxExpression unbox => unbox with
            {
                Value = Rewrite(unbox.Value, propNames, referenced, capturing),
            },
            IrTextValue text => text with
            {
                Value = Rewrite(text.Value, propNames, referenced, capturing),
            },
            // True leaves — no nested expression to descend into. An
            // unsupported placeholder was already reported by the extractor.
            IrLiteral
            or IrReifiedDefaultExpression
            or IrTypeOfExpression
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
