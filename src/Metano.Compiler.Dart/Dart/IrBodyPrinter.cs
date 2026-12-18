using System.Globalization;
using System.Text;
using Metano.Compiler.Analysis;
using Metano.Compiler.Dart.AST;
using Metano.Compiler.Dart.Bridge;
using Metano.Compiler.Extraction;
using Metano.Compiler.IR;

namespace Metano.Compiler.Dart;

/// <summary>
/// Renders IR statements and expressions directly as Dart source, appending into a
/// <see cref="StringBuilder"/>. Keeps the output idiomatic for the supported subset
/// (see <c>IrExpressionExtractor</c>/<c>IrStatementExtractor</c>).
/// <para>
/// Unsupported IR nodes produce a visible comment so the resulting Dart stays
/// syntactically valid and reviewers can spot gaps.
/// </para>
/// </summary>
public static class IrBodyPrinter
{
    /// <param name="allowArrow">Whether a single-statement body may print as
    /// <c>=&gt; expr;</c>. A generative constructor passes <c>false</c>: Dart
    /// rejects an arrow body there (<c>return_in_generative_constructor</c>).</param>
    public static void PrintBody(
        StringBuilder sb,
        IReadOnlyList<IrStatement> body,
        int indentLevel,
        bool allowArrow = true
    )
    {
        // An expression body prints its one statement without visiting it.
        using var location = body is [var only] ? DroppedCodeDiagnostics.At(only) : null;

        var indent = new string(' ', indentLevel * 2);

        // Expression-bodied optimization: single return of an expression → `=> expr;`
        if (allowArrow && body.Count == 1 && body[0] is IrReturnStatement { Value: { } returned })
        {
            sb.Append(" => ");
            PrintExpression(sb, returned);
            sb.AppendLine(";");
            return;
        }
        if (allowArrow && body.Count == 1 && body[0] is IrExpressionStatement singleExpr)
        {
            sb.Append(" => ");
            PrintExpression(sb, singleExpr.Expression);
            sb.AppendLine(";");
            return;
        }

        sb.AppendLine(" {");
        foreach (var stmt in body)
            PrintStatement(sb, stmt, indentLevel + 1);
        sb.Append(indent).AppendLine("}");
    }

    // ── Statements ────────────────────────────────────────────────────────

    private static void PrintStatement(StringBuilder sb, IrStatement stmt, int indentLevel)
    {
        using var location = DroppedCodeDiagnostics.At(stmt);

        var indent = new string(' ', indentLevel * 2);

        switch (stmt)
        {
            case IrReturnStatement ret:
                sb.Append(indent).Append("return");
                if (ret.Value is not null)
                {
                    sb.Append(' ');
                    PrintExpression(sb, ret.Value);
                }
                sb.AppendLine(";");
                break;

            case IrExpressionStatement es:
                sb.Append(indent);
                PrintExpression(sb, es.Expression);
                sb.AppendLine(";");
                break;

            case IrVariableDeclaration vd:
                sb.Append(indent);
                if (vd.Type is not null)
                    sb.Append(FormatType(vd.Type)).Append(' ');
                else
                    sb.Append("var ");
                sb.Append(IrToDartNamingPolicy.ToParameterName(vd.Name));
                if (vd.Initializer is not null)
                {
                    sb.Append(" = ");
                    PrintExpression(sb, vd.Initializer);
                }
                sb.AppendLine(";");
                break;

            case IrTupleDeconstruction td when DartRecordPattern.Of(td) is { } pattern:
                sb.Append(indent).Append("var ").Append(pattern).Append(" = ");
                PrintExpression(sb, td.Initializer);
                sb.AppendLine(";");
                break;

            case IrIfStatement ifs:
                sb.Append(indent).Append("if (");
                PrintExpression(sb, ifs.Condition);
                sb.AppendLine(") {");
                foreach (var s in ifs.Then)
                    PrintStatement(sb, s, indentLevel + 1);
                sb.Append(indent).Append('}');
                if (ifs.Else is not null)
                {
                    sb.AppendLine(" else {");
                    foreach (var s in ifs.Else)
                        PrintStatement(sb, s, indentLevel + 1);
                    sb.Append(indent).AppendLine("}");
                }
                else
                {
                    sb.AppendLine();
                }
                break;

            case IrBlockStatement block:
                sb.Append(indent).AppendLine("{");
                foreach (var s in block.Statements)
                    PrintStatement(sb, s, indentLevel + 1);
                sb.Append(indent).AppendLine("}");
                break;

            case IrThrowStatement th:
                sb.Append(indent).Append("throw ");
                PrintExpression(sb, th.Expression);
                sb.AppendLine(";");
                break;

            case IrLockGateCheckStatement gateCheck:
                sb.Append(indent).Append("ArgumentError.checkNotNull(");
                PrintExpression(sb, gateCheck.Gate);
                sb.AppendLine(");");
                break;

            case IrRethrowStatement:
                sb.Append(indent).AppendLine("rethrow;");
                break;

            case IrBreakStatement jump:
                sb.Append(indent).AppendLine(Jump("break", jump.Label));
                break;

            case IrContinueStatement jump:
                sb.Append(indent).AppendLine(Jump("continue", jump.Label));
                break;

            case IrForEachStatement fe:
                sb.Append(indent).Append(LabelOf(fe)).Append(fe.IsAwait ? "await for (" : "for (");
                if (fe.VariableType is not null)
                    sb.Append(FormatType(fe.VariableType)).Append(' ');
                else
                    sb.Append("var ");
                sb.Append(IrToDartNamingPolicy.ToParameterName(fe.Variable)).Append(" in ");
                PrintExpression(sb, fe.Collection);
                sb.AppendLine(") {");
                foreach (var s in fe.Body)
                    PrintStatement(sb, s, indentLevel + 1);
                sb.Append(indent).AppendLine("}");
                break;

            case IrWhileStatement ws:
                sb.Append(indent).Append(LabelOf(ws)).Append("while (");
                PrintExpression(sb, ws.Condition);
                sb.AppendLine(") {");
                foreach (var s in ws.Body)
                    PrintStatement(sb, s, indentLevel + 1);
                sb.Append(indent).AppendLine("}");
                break;

            case IrDoWhileStatement dw:
                sb.Append(indent).Append(LabelOf(dw)).AppendLine("do {");
                foreach (var s in dw.Body)
                    PrintStatement(sb, s, indentLevel + 1);
                sb.Append(indent).Append("} while (");
                PrintExpression(sb, dw.Condition);
                sb.AppendLine(");");
                break;

            case IrTryStatement ts:
                sb.Append(indent).AppendLine("try {");
                foreach (var s in ts.Body)
                    PrintStatement(sb, s, indentLevel + 1);
                sb.Append(indent).Append('}');

                if (ts.Catches is not null)
                {
                    foreach (var c in ts.Catches)
                    {
                        if (c.ExceptionType is not null)
                        {
                            sb.Append(" on ").Append(FormatType(c.ExceptionType));
                        }

                        sb.Append(" catch (")
                            .Append(IrToDartNamingPolicy.ToParameterName(c.VariableName ?? "e"))
                            .AppendLine(") {");

                        foreach (var s in c.Body)
                            PrintStatement(sb, s, indentLevel + 1);
                        sb.Append(indent).Append('}');
                    }
                }

                if (ts.Finally is not null)
                {
                    sb.AppendLine(" finally {");
                    foreach (var s in ts.Finally)
                        PrintStatement(sb, s, indentLevel + 1);
                    sb.Append(indent).AppendLine("}");
                }
                else
                {
                    sb.AppendLine();
                }
                break;

            case IrSwitchStatement sw:
                sb.Append(indent).Append(LabelOf(sw)).Append("switch (");
                PrintExpression(sb, sw.Expression);
                sb.AppendLine(") {");
                foreach (var c in sw.Cases)
                {
                    foreach (var label in c.Labels)
                        PrintCaseLabel(sb, indent, label);

                    foreach (var s in c.Body)
                        PrintStatement(sb, s, indentLevel + 2);
                }
                sb.Append(indent).AppendLine("}");
                break;

            // Already reported where it was extracted.
            case IrUnsupportedStatement unsupported:
                sb.Append(indent)
                    .Append("// TODO: unsupported IR statement ")
                    .AppendLine(unsupported.Kind);

                break;

            default:
                sb.Append(indent);

                AppendDropped(
                    sb,
                    $"// TODO: unsupported IR statement {stmt.GetType().Name}\n",
                    $"The C# {DroppedCodeDiagnostics.ConstructName(stmt)}"
                );

                break;
        }
    }

    /// <summary>
    /// The Dart label a loop or <c>switch</c> starts with (<c>outer: </c>), the
    /// target of a labeled <c>break</c> / <c>continue</c> (#772), spelled as C#
    /// names it so two labels C# tells apart stay apart; empty when it has none.
    /// </summary>
    private static string LabelOf(IrBreakableStatement target) =>
        target.Label is { } label ? $"{label}: " : string.Empty;

    /// <summary><c>break;</c> / <c>continue;</c>, naming the label it targets, if any.</summary>
    private static string Jump(string keyword, string? label) =>
        label is null ? $"{keyword};" : $"{keyword} {label};";

    /// <summary>
    /// A non-null assertion the IR inserted from C# flow analysis (#775) that
    /// Dart leaves out: a local or parameter read after <c>x!</c>, which Dart
    /// promotes itself, and the read of a reassigned local inside a closure
    /// (<see cref="IrFlowNonNullProof.CapturedLocalRead"/>, which only a
    /// TypeScript checker needs). A member read keeps it: Dart never promotes a
    /// non-final field (its <c>!</c> may then throw where a call changed the
    /// field, which C# does not track; FR-101). Also the <c>!</c> over a
    /// <c>null</c> literal (<c>null!</c>, <c>default!</c>), which on Dart would
    /// throw: Dart takes the bare literal for a non-nullable type.
    /// </summary>
    private static bool IsLeftOutOnDart(IrUnaryExpression unary) =>
        unary.FlowProof
            is IrFlowNonNullProof.ForgivenLocalRead
                or IrFlowNonNullProof.CapturedLocalRead
        || unary
            is {
                Operator: IrUnaryOp.NonNullAssertion,
                Operand: IrLiteral { Kind: IrLiteralKind.Null }
            };

    /// <summary>
    /// Appends a placeholder that drops code, reporting it (W9-13 / W9-13a).
    /// </summary>
    private static void AppendDropped(StringBuilder sb, string placeholder, string construct)
    {
        DroppedCodeDiagnostics.Report($"{construct} is not supported by the Dart target.");
        sb.Append(placeholder);
    }

    // ── Expressions ───────────────────────────────────────────────────────

    public static void PrintExpression(StringBuilder sb, IrExpression expr)
    {
        switch (expr)
        {
            case IrUserOperatorApplication or IrUserOperatorStore or IrUserConversion:
                PrintExpression(sb, DartUserOperatorForms.SourceFormOf(expr));
                break;
            case IrLiteral lit:
                PrintLiteral(sb, lit);
                break;
            case IrIdentifier id:
                sb.Append(IrToDartNamingPolicy.ToParameterName(id.Name));
                break;
            case IrTypeReference tr:
                // Type references keep their source casing — Dart classes and enums are
                // PascalCase and should surface as written (e.g., `Counter.zero`).
                // Dart flattens nested types, so drop the container qualification.
                sb.Append(IrToDartNamingPolicy.InnermostTypeSegment(tr.Name));
                break;
            case IrThisExpression:
                sb.Append("this");
                break;
            case IrBaseExpression:
                sb.Append("super");
                break;
            case IrMemberAccess { Origin: { } origin } ma when IsRecordFieldRead(origin):
                PrintAccessTarget(sb, ma.Target);
                sb.Append(".$").Append(origin.TupleIndex + 1);
                break;
            case IrMemberAccess { Target: IrTypeReference, Origin: { } origin } ma
                when IsContainerlessFunction(origin):
                // A [NoContainer] static class lowers to top-level functions, so the
                // class qualifier vanishes at the call site (`DelExt.twice(x)` → `twice(x)`).
                sb.Append(MemberNameOf(ma));
                break;
            case IrMemberAccess ma:
                PrintAccessTarget(sb, ma.Target);
                sb.Append('.').Append(MemberNameOf(ma));
                break;
            case IrElementAccess ea:
                PrintAccessTarget(sb, ea.Target);
                sb.Append('[');
                PrintExpression(sb, ea.Index);
                sb.Append(']');
                break;
            case IrSliceExpression slice:
                PrintSlice(sb, slice);
                break;
            case IrLetExpression let:
                PrintLet(sb, let);
                break;
            case IrSequenceExpression sequence:
                // Dart has no comma operator: `(() { effect; return result; })()`.
                var awaitsSequence = IrEvaluationTraits.ContainsAwait(sequence);

                sb.Append(awaitsSequence ? "await (() async" : "(()");
                PrintClosureBody(sb, sequence);
                sb.Append(")()");
                break;
            case IrBaseObjectMemberCall baseCall:
                PrintBaseObjectMemberCall(sb, baseCall);
                break;
            case IrCallExpression
            {
                Target: IrMemberAccess hashed,
                Arguments.Count: 0,
                Origin: { } hashOrigin,
            } when IsHashCodeCall(hashOrigin):
                PrintAccessTarget(sb, hashed.Target);
                sb.Append(".hashCode");
                break;
            case IrCallExpression call:
                PrintReceiver(sb, call.Target);
                if (call.IsOptional)
                    sb.Append("?.call");
                PrintCallTypeArguments(sb, call);
                sb.Append('(');
                PrintArgs(sb, call.Arguments);
                sb.Append(')');
                break;
            case IrNewExpression { Arguments: [{ Value: IrArrayLiteral elements }] } collection
                when collection.Type.WithLegacyCollection()
                    is (IrSetTypeRef or IrMapTypeRef)
                        and var legacyCollection:
                // A set or dictionary collection expression: Dart's `Set` and
                // `Map` constructors take no elements, their `.of` /
                // `.fromEntries` factories take the iterable.
                var factory = legacyCollection is IrSetTypeRef ? ".of(" : ".fromEntries(";

                sb.Append(FormatType(collection.Type)).Append(factory);
                PrintExpression(sb, elements);
                sb.Append(')');
                break;
            case DartNamedConstruction construction:
                var constructor = $"{FormatType(construction.Type)}.{construction.ConstructorName}";

                sb.Append(constructor).Append('(');
                PrintArgs(sb, construction.Arguments);
                sb.Append(')');

                break;
            case IrNewExpression ne:
                // Dart has no `new` keyword (optional since Dart 2). Constructor call
                // with positional args matches the common idiom for classes with
                // `this.field` field initializers.
                sb.Append(FormatType(ne.Type)).Append('(');
                PrintArgs(sb, ne.Arguments);
                sb.Append(')');
                break;
            case IrBinaryExpression bin
                when DartNumericConversions.LeftOperandSelector(bin) is { } leftSelector:
                PrintOperand(sb, bin.Left, ReceiverRequiresParens(bin.Left));
                sb.Append(leftSelector);
                sb.Append(' ').Append(FormatBinaryOp(bin.Operator)).Append(' ');
                PrintOperand(sb, bin.Right, DartBinaryOperandGrouping.NeedsRightParentheses(bin));
                break;
            case IrBinaryExpression bin:
                PrintOperand(sb, bin.Left, DartBinaryOperandGrouping.NeedsLeftParentheses(bin));
                sb.Append(' ').Append(FormatBinaryOp(bin.Operator)).Append(' ');
                PrintOperand(sb, bin.Right, DartBinaryOperandGrouping.NeedsRightParentheses(bin));
                break;
            case IrUnaryExpression flow when IsLeftOutOnDart(flow):
                PrintExpression(sb, flow.Operand);
                break;
            case IrUnaryExpression un:
                if (un.IsPrefix)
                {
                    sb.Append(FormatUnaryOp(un.Operator));
                    PrintGroupedOperand(sb, un.Operand);
                }
                else
                {
                    PrintGroupedOperand(sb, un.Operand);
                    sb.Append(FormatUnaryOp(un.Operator));
                }
                break;
            case IrConditionalExpression cond:
                PrintOperand(
                    sb,
                    cond.Condition,
                    DartBinaryOperandGrouping.BindsLooserThanAnyOperator(cond.Condition)
                );
                sb.Append(" ? ");
                PrintExpression(sb, cond.WhenTrue);
                sb.Append(" : ");
                PrintExpression(sb, cond.WhenFalse);
                break;
            case IrAwaitExpression aw:
                sb.Append("await ");
                PrintExpression(sb, aw.Expression);
                break;
            case IrThrowExpression th:
                sb.Append("throw ");
                PrintExpression(sb, th.Expression);
                break;
            case IrNumericConversion conversion
                when DartNumericConversions.ConversionSelector(conversion) is { } selector:
                PrintOperand(sb, conversion.Operand, ReceiverRequiresParens(conversion.Operand));
                sb.Append(selector);
                break;
            case IrIntegerOverflow overflow
                when DartNumericConversions.OverflowSelector(overflow) is { } selector:
                PrintOperand(sb, overflow.Value, ReceiverRequiresParens(overflow.Value));
                sb.Append(selector);
                break;
            case IrIntegerOverflow or IrNumericConversion:
                PrintExpression(sb, DartNumericConversions.Unwrap(expr));
                break;
            case IrCastExpression cast:
                // Dart uses `expr as Type` for downcasts.
                PrintGroupedOperand(sb, cast.Expression);
                sb.Append(" as ").Append(FormatType(cast.TargetType));
                break;
            case IrLambdaExpression lambda:
                PrintLambda(sb, lambda);
                break;
            case IrStringInterpolation interp:
                PrintStringInterpolation(sb, interp);
                break;
            case IrIsPatternExpression isPattern:
                PrintIsPattern(sb, isPattern);
                break;
            case IrSwitchExpression switchExpr:
                PrintSwitchExpression(sb, switchExpr);
                break;
            case IrWithExpression withExpr:
                // C# `source with { X = e }` → Dart `source.copyWith(x: e)`
                // (the synthesized copyWith method is already emitted on
                // every record class by IrToDartClassBridge).
                PrintReceiver(sb, withExpr.Source);
                sb.Append(".copyWith(");

                for (var i = 0; i < withExpr.Assignments.Count; i++)
                {
                    if (i > 0)
                        sb.Append(", ");
                    var a = withExpr.Assignments[i];

                    sb.Append(
                            a.EmittedName ?? IrToDartNamingPolicy.ToMemberName(a.MemberName, null)
                        )
                        .Append(": ");

                    PrintExpression(sb, a.Value);
                }

                sb.Append(')');
                break;
            case IrTupleLiteral tuple:
                PrintRecordLiteral(sb, tuple);
                break;
            case IrTupleEqualityExpression tupleEquality:
                // C# tuples are Dart records: `==` compares them
                // element-wise at every level, and a `List` element by
                // reference — C#'s answers (a nullable tuple element is the
                // value or null, so `null == null` holds). Divergence: Dart
                // `==` on doubles is `NaN != NaN`, where C#
                // `(double.NaN, 1).Equals((double.NaN, 1))` is true.
                PrintGroupedOperand(sb, tupleEquality.Left);
                sb.Append(" == ");
                PrintGroupedOperand(sb, tupleEquality.Right);
                break;
            case IrArrayLiteral array:
                sb.Append('[');
                for (var i = 0; i < array.Elements.Count; i++)
                {
                    if (i > 0)
                        sb.Append(", ");
                    PrintExpression(sb, array.Elements[i]);
                }
                sb.Append(']');
                break;
            case IrSpreadExpression spread:
                // A collection-expression element (or a String.Join / JSX
                // children list), so it sits inside a list literal, where Dart
                // spreads any Iterable. A Dart Map and String are not
                // Iterable: a map spreads its entries (the KeyValuePair is a
                // MapEntry) and a string its characters.
                sb.Append("...");
                PrintSpreadOperand(sb, spread);
                break;
            case IrArrayCreation creation:
                // Dart's `int` is 64-bit, so a `long` length needs no conversion.
                sb.Append("List<").Append(FormatType(creation.ElementType)).Append(">.filled(");
                PrintExpression(sb, creation.Length);
                sb.Append(", ");
                PrintExpression(sb, creation.ElementDefault);
                sb.Append(')');
                break;
            case IrTemplateExpression tpl:
                // `[Emit("…")]` templates are defined against JavaScript
                // syntax. Dart can't reproduce them, so we emit a TODO
                // marker — real usage should gate [Emit] methods with
                // `[Ignore(TargetLanguage.Dart)]` or provide a Dart-
                // specific implementation.
                AppendDropped(
                    sb,
                    $"/* TODO: [Emit] template ‘{tpl.Template}’ has no Dart mapping */ null",
                    $"The [Emit] template '{tpl.Template}'"
                );

                break;
            case IrNullConditionalAccess access:
                PrintNullConditionalAccess(sb, access);
                break;
            case IrConditionalReceiver:
                // Read outside an access chain only under a guard, where it
                // is the bound parameter.
                PrintExpression(sb, CurrentConditionalReceiver().Expression);
                break;
            case IrReifiedDefaultExpression:
                sb.Append("null");
                break;
            case IrUnsupportedExpression u:
                PrintUnsupported(sb, u);
                break;
            default:
                AppendDropped(
                    sb,
                    $"/* TODO: {expr.GetType().Name} */",
                    $"The C# {DroppedCodeDiagnostics.ConstructName(expr)}"
                );

                break;
        }
    }

    /// <summary>
    /// Print the operand of a spread element as an iterable: a map spreads its
    /// <c>entries</c> and a string its UTF-16 code units, as C# spreads them.
    /// </summary>
    private static void PrintSpreadOperand(StringBuilder sb, IrSpreadExpression spread)
    {
        if (spread.Source is IrSpreadSource.Iterable)
        {
            PrintExpression(sb, spread.Expression);

            return;
        }

        PrintReceiver(sb, spread.Expression);
        sb.Append(spread.Source is IrSpreadSource.Map ? ".entries" : ".split('')");
    }

    /// <summary>
    /// Print a call target or the object of a member / element access,
    /// wrapping it in parentheses when its node kind binds looser than the
    /// call or selector that follows. Required because the IR carries
    /// grouping only as tree shape: <c>(a ?? b)?.Invoke()</c> and
    /// <c>(value ?? "").Trim()</c> put a binary expression in receiver
    /// position, which printed bare would parse as <c>a ?? b()</c> and
    /// <c>value ?? ''.trim()</c>.
    /// </summary>
    private static void PrintReceiver(StringBuilder sb, IrExpression receiver) =>
        PrintOperand(sb, receiver, ReceiverRequiresParens(receiver));

    /// <summary>
    /// Whether <paramref name="expression"/> binds looser than a Dart
    /// selector (<c>.name</c>, <c>[index]</c>, <c>(args)</c>): every
    /// operator expression — binary, prefix unary (<c>-a.abs()</c> negates
    /// the call), <c>as</c> / <c>is</c>, <c>await</c>, <c>throw</c> — and
    /// the conditional and lambda forms, and a negative numeric literal.
    /// </summary>
    private static bool ReceiverRequiresParens(IrExpression expression)
    {
        var printed = DartNumericConversions.Unwrap(expression);

        if (IsAwaitedClosure(printed))
            return true;

        return printed
                is IrBinaryExpression
                    or IrUnaryExpression { IsPrefix: true }
                    or IrCastExpression
                    or IrIsPatternExpression
                    or IrConditionalExpression
                    or IrAwaitExpression
                    or IrThrowExpression
                    or IrLambdaExpression
            || DartNumericLiterals.IsNegative(printed);
    }

    /// <summary>A let-binding or sequence whose closure body awaits, which prints as an <c>await</c> expression (see <see cref="PrintLet"/>).</summary>
    private static bool IsAwaitedClosure(IrExpression expression) =>
        (expression is IrLetExpression let && IrEvaluationTraits.ContainsAwait(let.Body))
        || (expression is IrSequenceExpression seq && IrEvaluationTraits.ContainsAwait(seq));

    /// <summary>
    /// Dart renders <c>x is Foo</c> natively. A type-with-designator (<c>x is Foo f</c>)
    /// needs the Dart 3 switch-expression form for a binding — outside an expression
    /// context we emit a TODO so callers see the gap instead of producing wrong code.
    /// Constant patterns become an equality check; discard patterns collapse to
    /// <c>true</c>.
    /// </summary>
    private static void PrintIsPattern(StringBuilder sb, IrIsPatternExpression node)
    {
        switch (node.Pattern)
        {
            case IrConstantPattern constant:
                PrintGroupedOperand(sb, node.Expression);
                sb.Append(" == ");
                PrintExpression(sb, constant.Value);
                break;
            case IrTypePattern { Designator: null } typePat:
                PrintGroupedOperand(sb, node.Expression);
                sb.Append(" is ").Append(FormatType(typePat.Type));
                break;
            case IrDiscardPattern:
                sb.Append("true");
                break;
            case IrPropertyPattern { Designator: null } prop:
                // Dart lifts property patterns into the same `is X && a.b == …`
                // conjunction the TS bridge emits, because `is` isn't itself
                // pattern-aware in expression contexts — it's the `switch` arm
                // that hosts the pattern-matching syntax natively.
                PrintPropertyPatternAsBooleanExpression(sb, node.Expression, prop);
                break;
            case IrRelationalPattern or IrLogicalPattern:
                PrintSubPatternAsBooleanExpression(sb, node.Expression, node.Pattern);
                break;
            default:
                AppendDropped(
                    sb,
                    $"/* TODO: unsupported is-pattern {node.Pattern.GetType().Name} */",
                    $"The C# {DroppedCodeDiagnostics.ConstructName(node.Pattern)} in an 'is' expression"
                );

                break;
        }
    }

    private static void PrintPropertyPatternAsBooleanExpression(
        StringBuilder sb,
        IrExpression value,
        IrPropertyPattern pattern
    )
    {
        var wroteAny = false;
        if (pattern.Type is not null)
        {
            PrintExpression(sb, value);
            sb.Append(" is ").Append(FormatType(pattern.Type));
            wroteAny = true;
        }
        foreach (var sub in pattern.Subpatterns)
        {
            if (wroteAny)
                sb.Append(" && ");
            // The member name stays in its original C# casing; `IrMemberAccess`
            // is rendered via the body printer which in turn calls the naming
            // policy, so we don't camelCase it twice here.
            var member = new IrMemberAccess(
                value,
                sub.MemberName,
                Origin: sub.EmittedName is { } emitted
                    ? new IrMemberOrigin(
                        "",
                        sub.MemberName,
                        false,
                        false,
                        false,
                        EmittedName: emitted
                    )
                    : null
            );

            PrintSubPatternAsBooleanExpression(sb, member, sub.Pattern);
            wroteAny = true;
        }

        if (!wroteAny)
            sb.Append("true");
    }

    private static void PrintSubPatternAsBooleanExpression(
        StringBuilder sb,
        IrExpression value,
        IrPattern pattern
    )
    {
        switch (pattern)
        {
            case IrConstantPattern constant:
                PrintExpression(sb, value);
                sb.Append(" == ");
                PrintExpression(sb, constant.Value);
                break;
            case IrTypePattern { Designator: null } typePat:
                PrintExpression(sb, value);
                sb.Append(" is ").Append(FormatType(typePat.Type));
                break;
            case IrDiscardPattern or IrVarPattern:
                sb.Append("true");
                break;
            case IrPropertyPattern { Designator: null } prop:
                PrintPropertyPatternAsBooleanExpression(sb, value, prop);
                break;
            case IrRelationalPattern rel:
                PrintExpression(sb, value);
                sb.Append(' ').Append(RelationalOpToken(rel.Operator)).Append(' ');
                PrintExpression(sb, rel.Value);
                break;
            case IrLogicalPattern { Operator: IrLogicalOp.Not } notPat:
                sb.Append("!(");
                PrintSubPatternAsBooleanExpression(sb, value, notPat.Left);
                sb.Append(')');
                break;
            case IrLogicalPattern log:
                PrintSubPatternAsBooleanExpression(sb, value, log.Left);
                sb.Append(log.Operator is IrLogicalOp.And ? " && " : " || ");
                PrintSubPatternAsBooleanExpression(sb, value, log.Right!);
                break;
            case IrListPattern:
            case IrPositionalPattern:
                // List / positional patterns in an `is` expression need a
                // destructuring binding to reach the sub-pattern values,
                // which Dart only offers inside switch arms — emit a TODO.
                AppendDropped(
                    sb,
                    "/* TODO: Dart list/positional pattern outside switch */ false",
                    "The C# list or positional pattern outside a switch"
                );

                break;
            default:
                AppendDropped(
                    sb,
                    $"/* TODO: unsupported pattern {pattern.GetType().Name} */",
                    $"The C# {DroppedCodeDiagnostics.ConstructName(pattern)}"
                );

                break;
        }
    }

    private static string RelationalOpToken(IrRelationalOp op) =>
        op switch
        {
            IrRelationalOp.LessThan => "<",
            IrRelationalOp.LessThanOrEqual => "<=",
            IrRelationalOp.GreaterThan => ">",
            IrRelationalOp.GreaterThanOrEqual => ">=",
            _ => "<",
        };

    /// <summary>
    /// One label of a switch statement. Dart 3 switch statements match
    /// patterns natively, so a pattern label prints as
    /// <c>case pattern when guard:</c>.
    /// </summary>
    private static void PrintCaseLabel(StringBuilder sb, string indent, IrCaseLabel label)
    {
        switch (label)
        {
            case IrConstantCaseLabel constant:
                sb.Append(indent).Append("  case ");
                PrintExpression(sb, constant.Value);
                sb.AppendLine(":");
                break;

            case IrPatternCaseLabel pattern:
                sb.Append(indent).Append("  case ");
                PrintSwitchPattern(sb, pattern.Pattern);

                if (pattern.WhenClause is not null)
                {
                    sb.Append(" when ");
                    PrintExpression(sb, pattern.WhenClause);
                }

                sb.AppendLine(":");
                break;

            default:
                sb.Append(indent).AppendLine("  default:");
                break;
        }
    }

    /// <summary>
    /// Dart 3 has native switch expressions with the same shape as C#'s. Each
    /// arm lowers to <c>pattern => result</c>, with an optional <c>when guard</c>
    /// after the pattern. The rendering mirrors C# semantics — there is no IIFE
    /// wrapping needed here because Dart's switch itself is already an
    /// expression.
    /// </summary>
    private static void PrintSwitchExpression(StringBuilder sb, IrSwitchExpression sw)
    {
        sb.Append("switch (");
        PrintExpression(sb, sw.Scrutinee);
        sb.Append(") { ");
        for (var i = 0; i < sw.Arms.Count; i++)
        {
            if (i > 0)
                sb.Append(", ");
            var arm = sw.Arms[i];
            PrintSwitchPattern(sb, arm.Pattern);
            if (arm.WhenClause is not null)
            {
                sb.Append(" when ");
                PrintExpression(sb, arm.WhenClause);
            }
            sb.Append(" => ");
            PrintExpression(sb, arm.Result);
        }

        if (NeedsNonExhaustiveTail(sw))
            sb.Append(", _ => throw StateError('Non-exhaustive switch expression')");

        sb.Append(" }");
    }

    /// <summary>
    /// C# proves a switch over a <c>closed</c> class exhaustive with no catch-all,
    /// but the Dart <c>abstract class</c> it lowers to has no exhaustiveness, so
    /// such a switch needs a throwing default to compile (spec 010 FR-C2).
    /// </summary>
    private static bool NeedsNonExhaustiveTail(IrSwitchExpression sw) =>
        sw.ScrutineeIsClosed && !sw.Arms.Any(arm => arm.IsCatchAll);

    /// <summary>
    /// Renders the `...` rest element inside a Dart list pattern. When the
    /// slice carries an inner pattern (<c>.. var tail</c> / <c>.. [0, _]</c>),
    /// Dart 3 spells it as `...tail` for a var-binding or `...pattern` for an
    /// inline pattern; a bare `..` becomes `...`.
    /// </summary>
    private static void PrintSliceToken(StringBuilder sb, IrPattern? slicePattern)
    {
        sb.Append("...");
        if (slicePattern is null)
            return;

        if (slicePattern is IrVarPattern varPat)
            sb.Append(IrToDartNamingPolicy.ToParameterName(varPat.Designator.Name));
        else
            PrintSwitchPattern(sb, slicePattern);
    }

    /// <summary>
    /// A bound type pattern prints as the typed variable pattern <c>Circle c</c>. A
    /// bare <c>Circle</c> would be a constant pattern that matches the <c>Type</c>
    /// object and never an instance, so it prints as the object pattern
    /// <c>Circle()</c>; a nullable, record or function type has no object-pattern
    /// form and prints as the typed wildcard (<c>Circle? _</c>, <c>(int, String) _</c>).
    /// </summary>
    private static void PrintTypePattern(StringBuilder sb, IrTypePattern typePat)
    {
        var type = IrToDartTypeMapper.Map(typePat.Type);
        sb.Append(DartTypeFormatter.Format(type));

        if (typePat.Designator is not null)
            sb.Append(' ').Append(IrToDartNamingPolicy.ToParameterName(typePat.Designator.Name));
        else if (type is DartNamedType)
            sb.Append("()");
        else
            sb.Append(" _");
    }

    private static void PrintSwitchPattern(StringBuilder sb, IrPattern pattern)
    {
        switch (pattern)
        {
            case IrConstantPattern constant:
                PrintExpression(sb, constant.Value);
                break;
            case IrTypePattern typePat:
                PrintTypePattern(sb, typePat);
                break;
            case IrVarPattern varPat:
                sb.Append("var ")
                    .Append(IrToDartNamingPolicy.ToParameterName(varPat.Designator.Name));

                break;
            case IrDiscardPattern:
                sb.Append('_');
                break;
            case IrPropertyPattern prop:
                if (ObjectPatternTypeOf(prop) is { } patternType)
                    sb.Append(FormatObjectPatternType(patternType));

                sb.Append('(');

                for (var i = 0; i < prop.Subpatterns.Count; i++)
                {
                    if (i > 0)
                        sb.Append(", ");
                    // Dart 3 object pattern subpatterns: `getterName: pattern`.
                    sb.Append(
                            prop.Subpatterns[i].EmittedName
                                ?? IrToDartNamingPolicy.ToParameterName(
                                    prop.Subpatterns[i].MemberName
                                )
                        )
                        .Append(": ");

                    PrintSwitchPattern(sb, prop.Subpatterns[i].Pattern);
                }

                sb.Append(')');

                if (prop.Designator is not null)
                    sb.Append(' ')
                        .Append(IrToDartNamingPolicy.ToParameterName(prop.Designator.Name));

                break;
            case IrRelationalPattern rel:
                // Dart 3 relational patterns match C#'s shape syntactically:
                // `> 0`, `<= 10`, etc.
                sb.Append(RelationalOpToken(rel.Operator)).Append(' ');
                PrintExpression(sb, rel.Value);
                break;
            case IrLogicalPattern
            {
                Operator: IrLogicalOp.Not,
                Left: IrConstantPattern { Value: IrLiteral { Kind: IrLiteralKind.Null } },
            }:
                // `not null` is Dart's null-check pattern on a wildcard.
                sb.Append("_?");
                break;
            case IrLogicalPattern { Operator: IrLogicalOp.Not } notPat:
                // Dart doesn't have a unary `not` pattern; the idiomatic form
                // uses a when-guard instead. At the pattern level we fall back
                // to `_ when !(<inner as boolean expression>)` by emitting a
                // discard and letting the caller attach the when clause — but
                // since we're building the pattern itself here, we route
                // through a best-effort wildcard + negated test by lowering to
                // a `_` pattern with a TODO marker for callers that should
                // rewrite into a when-guard.
                AppendDropped(
                    sb,
                    "/* TODO: Dart lacks `not` patterns — rewrite as when-guard */ _",
                    "The C# 'not' pattern in a switch"
                );

                break;
            case IrLogicalPattern log:
                PrintSwitchPattern(sb, log.Left);
                sb.Append(log.Operator is IrLogicalOp.And ? " && " : " || ");
                PrintSwitchPattern(sb, log.Right!);
                break;
            case IrListPattern list:
                sb.Append('[');
                for (var i = 0; i < list.Elements.Count; i++)
                {
                    if (i > 0)
                        sb.Append(", ");
                    if (list.SliceIndex == i)
                    {
                        PrintSliceToken(sb, list.SlicePattern);
                        sb.Append(", ");
                    }
                    PrintSwitchPattern(sb, list.Elements[i]);
                }
                if (list.SliceIndex == list.Elements.Count)
                {
                    if (list.Elements.Count > 0)
                        sb.Append(", ");
                    PrintSliceToken(sb, list.SlicePattern);
                }
                sb.Append(']');
                break;
            case IrPositionalPattern pos:
                if (pos.Type is not null)
                    sb.Append(FormatType(pos.Type));
                sb.Append('(');

                for (var i = 0; i < pos.Elements.Count; i++)
                {
                    if (i > 0)
                        sb.Append(", ");

                    if (
                        pos.Type is not null
                        && pos.ElementMembers is { } elementMembers
                        && i < elementMembers.Count
                        && elementMembers[i] is { } member
                    )
                    {
                        sb.Append(
                                member.EmittedName
                                    ?? IrToDartNamingPolicy.ToMemberName(member.Name, null)
                            )
                            .Append(": ");
                    }

                    PrintSwitchPattern(sb, pos.Elements[i]);
                }

                sb.Append(')');

                if (pos.Designator is not null)
                    sb.Append(' ')
                        .Append(IrToDartNamingPolicy.ToParameterName(pos.Designator.Name));

                break;
            default:
                AppendDropped(
                    sb,
                    $"/* TODO: unsupported pattern {pattern.GetType().Name} */",
                    $"The C# {DroppedCodeDiagnostics.ConstructName(pattern)}"
                );

                break;
        }
    }

    /// <summary>
    /// The parameter a guarded null-conditional access binds its receiver
    /// to. Nested guards may reuse the name: a nested receiver is the
    /// closure's argument, printed outside the nested closure, where the
    /// name still means the enclosing receiver. <c>$</c> cannot appear in a
    /// C# identifier, so the name never captures a source local.
    /// </summary>
    private const string GuardedReceiverParameter = "$receiver";

    /// <summary>
    /// What each <see cref="IrConditionalReceiver"/> prints as, innermost
    /// access on top, while that access's <c>WhenNotNull</c> is printed:
    /// the receiver itself followed by the null-shorting <c>?</c>, or the
    /// guard's bound parameter.
    /// </summary>
    [ThreadStatic]
    private static Stack<ConditionalReceiver>? _conditionalReceivers;

    private sealed record ConditionalReceiver(IrExpression Expression, bool IsNullShorting);

    /// <summary>
    /// Dart null-shorting covers the rest of a <c>?.</c> chain like C#, so a
    /// null-conditional access whose steps read the receiver once, at the
    /// root of a member/element chain, prints natively
    /// (<c>order?.items.length</c>). Other shapes (an operator over the
    /// chain, a step lowered to a helper that takes the receiver as an
    /// argument, a receiver read twice) bind the receiver once and guard it:
    /// <c>(($receiver) =&gt; $receiver == null ? null : step($receiver))(order)</c>.
    /// </summary>
    private static void PrintNullConditionalAccess(StringBuilder sb, IrNullConditionalAccess access)
    {
        if (!PrintsAsNullShortingChain(access))
        {
            PrintGuardedNullConditionalAccess(sb, access);
            return;
        }

        PrintWithConditionalReceiver(
            sb,
            access.WhenNotNull,
            new ConditionalReceiver(access.Receiver, IsNullShorting: true)
        );
    }

    private static bool PrintsAsNullShortingChain(IrNullConditionalAccess access) =>
        IrEvaluationTraits.CountConditionalReceiverReads(access.WhenNotNull) == 1
        && ReadsConditionalReceiverAtChainRoot(access.WhenNotNull);

    private static void PrintGuardedNullConditionalAccess(
        StringBuilder sb,
        IrNullConditionalAccess access
    )
    {
        sb.Append("((")
            .Append(GuardedReceiverParameter)
            .Append(") => ")
            .Append(GuardedReceiverParameter)
            .Append(" == null ? null : ");

        PrintWithConditionalReceiver(
            sb,
            access.WhenNotNull,
            new ConditionalReceiver(
                new IrIdentifier(GuardedReceiverParameter),
                IsNullShorting: false
            )
        );

        sb.Append(")(");
        PrintExpression(sb, access.Receiver);
        sb.Append(')');
    }

    private static void PrintWithConditionalReceiver(
        StringBuilder sb,
        IrExpression whenNotNull,
        ConditionalReceiver receiver
    )
    {
        var receivers = _conditionalReceivers ??= new Stack<ConditionalReceiver>();
        receivers.Push(receiver);

        try
        {
            PrintExpression(sb, whenNotNull);
        }
        finally
        {
            receivers.Pop();
        }
    }

    private static ConditionalReceiver CurrentConditionalReceiver() =>
        _conditionalReceivers is { Count: > 0 } receivers
            ? receivers.Peek()
            : throw new InvalidOperationException(
                "A conditional receiver was printed outside its null-conditional access."
            );

    private static bool ReadsConditionalReceiverAtChainRoot(IrExpression step) =>
        step switch
        {
            IrMemberAccess { Target: IrConditionalReceiver } => true,
            IrElementAccess { Target: IrConditionalReceiver } => true,
            IrMemberAccess access => ReadsConditionalReceiverAtChainRoot(access.Target),
            IrElementAccess element => ReadsConditionalReceiverAtChainRoot(element.Target),
            IrCallExpression { IsOptional: false } call => ReadsConditionalReceiverAtChainRoot(
                call.Target
            ),
            _ => false,
        };

    /// <summary>
    /// The object of a member or element access; the conditional receiver
    /// of a null-shorting chain prints as the link (<c>receiver?</c>,
    /// followed by the access's own <c>.name</c> / <c>[index]</c>).
    /// </summary>
    private static void PrintAccessTarget(StringBuilder sb, IrExpression target)
    {
        if (target is not IrConditionalReceiver)
        {
            PrintReceiver(sb, target);
            return;
        }

        var receiver = CurrentConditionalReceiver();

        PrintReceiver(sb, receiver.Expression);

        if (receiver.IsNullShorting)
            sb.Append('?');
    }

    /// <summary>
    /// The operand of a unary operator, <c>is</c>, <c>as</c> or a constant
    /// pattern, parenthesized when it would otherwise regroup.
    /// </summary>
    private static void PrintGroupedOperand(StringBuilder sb, IrExpression operand) =>
        PrintOperand(sb, operand, DartBinaryOperandGrouping.NeedsUnaryOperandParentheses(operand));

    private static void PrintOperand(StringBuilder sb, IrExpression operand, bool parenthesize)
    {
        if (parenthesize)
            sb.Append('(');

        PrintExpression(sb, operand);

        if (parenthesize)
            sb.Append(')');
    }

    /// <summary>
    /// <c>((name) =&gt; body)(value)</c>: evaluates the value once and scopes
    /// the binding to the body, like the TypeScript IIFE. A body that awaits
    /// needs an async closure, whose call is awaited in turn
    /// (<c>await ((name) async =&gt; body)(value)</c>): Dart rejects
    /// <c>await</c> inside a closure that is not async.
    /// </summary>
    private static void PrintLet(StringBuilder sb, IrLetExpression let)
    {
        var awaits = IsAwaitedClosure(let);

        sb.Append(awaits ? "await ((" : "((")
            .Append(IrToDartNamingPolicy.ToParameterName(let.Name))
            .Append(awaits ? ") async" : ")");

        PrintClosureBody(sb, let.Body);
        sb.Append(")(");
        PrintExpression(sb, let.Value);
        sb.Append(')');
    }

    /// <summary>
    /// The body of a closure that yields <paramref name="body"/>: an arrow
    /// (<c> => body</c>) for a plain expression, or a block running each effect
    /// of an <see cref="IrSequenceExpression"/> before returning its result.
    /// </summary>
    private static void PrintClosureBody(StringBuilder sb, IrExpression body)
    {
        if (body is not IrSequenceExpression sequence)
        {
            sb.Append(" => ");
            PrintExpression(sb, body);

            return;
        }

        sb.Append(" { ");

        foreach (var effect in sequence.Effects)
        {
            PrintExpression(sb, effect);
            sb.Append("; ");
        }

        sb.Append("return ");
        PrintExpression(sb, sequence.Result);
        sb.Append("; }");
    }

    /// <summary>
    /// <c>s.substring(start, end)</c> for a string, <c>list.sublist(start, end)</c>
    /// otherwise; an absent start is <c>0</c> and an absent end is omitted.
    /// </summary>
    private static void PrintSlice(StringBuilder sb, IrSliceExpression slice)
    {
        var method = slice.TargetType is IrPrimitiveTypeRef { Primitive: IrPrimitive.String }
            ? "substring"
            : "sublist";

        PrintExpression(sb, slice.Target);
        sb.Append('.').Append(method).Append('(');

        if (slice.Start is null)
            sb.Append('0');
        else
            PrintExpression(sb, slice.Start);

        if (slice.End is not null)
        {
            sb.Append(", ");
            PrintExpression(sb, slice.End);
        }

        sb.Append(')');
    }

    /// <summary>
    /// The placeholder of an expression the extractor already reported as MS0001. `throw` is an
    /// expression in Dart, so it parses anywhere; a thunk declares the delegate's parameters,
    /// whose count Dart function types check.
    /// </summary>
    private static void PrintUnsupported(StringBuilder sb, IrUnsupportedExpression unsupported)
    {
        var failure = $"(throw UnsupportedError('Unsupported expression: {unsupported.Kind}'))";

        if (unsupported.ThunkArity is not { } arity)
        {
            sb.Append(failure);
            return;
        }

        var parameters = Enumerable.Range(1, arity).Select(position => $"arg{position}");

        sb.Append("((").AppendJoin(", ", parameters).Append(") => ").Append(failure).Append(')');
    }

    private static void PrintLambda(StringBuilder sb, IrLambdaExpression lambda)
    {
        sb.Append('(');

        for (var i = 0; i < lambda.Parameters.Count; i++)
        {
            if (i > 0)
                sb.Append(", ");

            // Dart allows implicit-type parameters in lambda literals — drop the
            // type when the extractor couldn't resolve it (IrUnknownTypeRef) so we
            // don't emit the unresolved marker into the source, and when it is
            // `dynamic`, which an untyped lambda parameter already is.
            var param = lambda.Parameters[i];

            if (param.Type is not (IrUnknownTypeRef or IrDynamicTypeRef))
                sb.Append(FormatType(param.Type)).Append(' ');

            sb.Append(IrToDartNamingPolicy.ToParameterName(param.Name));
        }

        sb.Append(") ");
        if (lambda.IsAsync)
            sb.Append("async ");
        // Single-return bodies collapse to arrow form; otherwise we emit a block
        // with the same indentation hint the method printer uses.
        if (lambda.Body is [IrReturnStatement { Value: { } returned }])
        {
            sb.Append("=> ");
            PrintExpression(sb, returned);
        }
        else
        {
            sb.AppendLine("{");
            foreach (var stmt in lambda.Body)
                PrintStatement(sb, stmt, indentLevel: 2);
            sb.Append("  }");
        }
    }

    private static void PrintStringInterpolation(StringBuilder sb, IrStringInterpolation interp)
    {
        // Dart single-quoted strings with ${expr} interpolation. Expressions that are
        // a bare identifier can use the shorthand $name, but the general-purpose
        // `${expr}` form always works — stick with it for consistency and to avoid
        // ambiguity when the expression is a member access or call.
        sb.Append('\'');

        foreach (var part in interp.Parts)
        {
            switch (part)
            {
                case IrInterpolationText text:
                    sb.Append(DartStringLiteral.Escape(text.Text));
                    break;
                case IrInterpolationExpression expr:
                    sb.Append("${");
                    PrintExpression(sb, expr.Expression);
                    sb.Append('}');
                    break;
            }
        }

        sb.Append('\'');
    }

    /// <summary>
    /// Dart's transpiled declarations use positional parameters only, so
    /// arguments print as values in parameter order (named arguments were
    /// already reordered and defaults filled by extraction).
    /// </summary>
    private static void PrintArgs(StringBuilder sb, IReadOnlyList<IrArgument> args)
    {
        for (var i = 0; i < args.Count; i++)
        {
            if (i > 0)
                sb.Append(", ");
            PrintExpression(sb, args[i].Value);
        }
    }

    private static void PrintLiteral(StringBuilder sb, IrLiteral lit)
    {
        switch (lit.Kind)
        {
            case IrLiteralKind.Null:
                sb.Append("null");
                break;
            case IrLiteralKind.Boolean:
                sb.Append((bool)lit.Value! ? "true" : "false");
                break;
            case IrLiteralKind.String:
                sb.Append('\'').Append(DartStringLiteral.Escape((string)lit.Value!)).Append('\'');
                break;
            case IrLiteralKind.Char:
                sb.Append('\'')
                    .Append(DartStringLiteral.Escape(lit.Value!.ToString()!))
                    .Append('\'');

                break;
            case IrLiteralKind.Default:
                sb.Append("/* default */ null");
                break;
            // The zero the compiler gives `default(BigInteger)`: a bare `0` is an `int`.
            case IrLiteralKind.BigInteger when lit.Value is IrLiteral.BigIntegerZeroDigits:
                sb.Append("BigInt.zero");
                break;
            default:
                sb.Append(DartNumericLiterals.TextOf(lit));
                break;
        }
    }

    private static bool IsContainerlessFunction(IrMemberOrigin origin) =>
        origin is { IsStatic: true, IsDeclaringTypeNoContainer: true };

    /// <summary>
    /// A positional element read of a C# tuple, which Dart models as a record:
    /// its positional fields are <c>$1</c>, <c>$2</c>, … whatever the C#
    /// element name. A <c>[JsTuple]</c> record's positional member is a plain
    /// field of the emitted class and keeps its name.
    /// </summary>
    private static bool IsRecordFieldRead(IrMemberOrigin origin) =>
        origin is { TupleElement: IrTupleElementKind.ValueTuple, TupleIndex: >= 0 };

    /// <summary>
    /// A <c>GetHashCode()</c> call: <c>object.GetHashCode</c>'s origin, which
    /// every such call carries, or an emitted override's (a
    /// <c>base.GetHashCode()</c>). Both read Dart's <c>hashCode</c> getter, the
    /// member a <c>GetHashCode</c> override is declared as.
    /// </summary>
    private static bool IsHashCodeCall(IrMemberOrigin origin) =>
        IrObjectContract.IsObjectGetHashCode(origin)
        || IrObjectContract.IsHashCodeOverrideAccess(origin);

    /// <summary>
    /// A <c>base.M(...)</c> whose member no emitted base declares (#506):
    /// Dart's own <c>Object</c> provides the contract, so Equals reads
    /// <c>identical(this, other)</c> (Dart's equality operator cannot take a
    /// <c>super</c> receiver) and GetHashCode keeps <c>super.hashCode</c> —
    /// Dart's <c>Object</c> hash is the identity hash .NET's default models.
    /// ToString prints the <c>Type.ToString()</c> text the extraction recorded.
    /// </summary>
    private static void PrintBaseObjectMemberCall(StringBuilder sb, IrBaseObjectMemberCall baseCall)
    {
        switch (baseCall.Member)
        {
            case IrObjectMember.Equals:
                sb.Append("identical(this, ");
                PrintExpression(sb, baseCall.Arguments.Single().Value);
                sb.Append(')');
                break;

            case IrObjectMember.GetHashCode:
                sb.Append("super.hashCode");
                break;

            default:
                sb.Append('\'').Append(DartStringLiteral.Escape(baseCall.TypeName)).Append('\'');
                break;
        }
    }

    /// <summary>
    /// A C# tuple literal as a Dart 3 record literal, <c>(a, b)</c>; a
    /// one-element record needs the trailing comma, <c>(a,)</c>.
    /// </summary>
    private static void PrintRecordLiteral(StringBuilder sb, IrTupleLiteral tuple)
    {
        sb.Append('(');

        for (var i = 0; i < tuple.Elements.Count; i++)
        {
            if (i > 0)
                sb.Append(", ");

            PrintExpression(sb, tuple.Elements[i]);
        }

        if (tuple.Elements.Count == 1)
            sb.Append(',');

        sb.Append(')');
    }

    private static string FormatBinaryOp(IrBinaryOp op) =>
        op switch
        {
            IrBinaryOp.Add => "+",
            IrBinaryOp.Subtract => "-",
            IrBinaryOp.Multiply => "*",
            IrBinaryOp.Divide => "/",
            IrBinaryOp.IntegerDivide => "~/",
            IrBinaryOp.Modulo => "%",
            // Dart's `==` dispatches to the operand's `operator ==`, which is
            // value equality for the classes emitted from records.
            IrBinaryOp.Equal or IrBinaryOp.ValueEqual => "==",
            IrBinaryOp.NotEqual or IrBinaryOp.ValueNotEqual => "!=",
            IrBinaryOp.LessThan => "<",
            IrBinaryOp.LessThanOrEqual => "<=",
            IrBinaryOp.GreaterThan => ">",
            IrBinaryOp.GreaterThanOrEqual => ">=",
            IrBinaryOp.LogicalAnd => "&&",
            IrBinaryOp.LogicalOr => "||",
            IrBinaryOp.BitwiseAnd or IrBinaryOp.BooleanAnd => "&",
            IrBinaryOp.BitwiseOr or IrBinaryOp.BooleanOr => "|",
            IrBinaryOp.BitwiseXor or IrBinaryOp.BooleanXor => "^",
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
            _ => "/* ?? */",
        };

    private static string FormatUnaryOp(IrUnaryOp op) =>
        op switch
        {
            IrUnaryOp.Negate => "-",
            IrUnaryOp.LogicalNot => "!",
            IrUnaryOp.BitwiseNot => "~",
            IrUnaryOp.Increment => "++",
            IrUnaryOp.Decrement => "--",
            IrUnaryOp.NonNullAssertion => "!",
            _ => "",
        };

    /// <summary>
    /// The name a member access spells: a method's <c>[Name]</c>, which its
    /// declaration emits verbatim (<see cref="IrToDartNamingPolicy.ToMemberName"/>),
    /// else the camelCase C# name. A method origin is the one that carries
    /// parameter types; a <c>[Name]</c> that pins an overload's suffix reaches
    /// the call site as the fast path itself (<see cref="Bridge.DartIrRewriter"/>),
    /// never as an emitted name.
    /// </summary>
    private static string MemberNameOf(IrMemberAccess access) =>
        access.Origin is { IsStringEnumMember: false, EmittedName: { } emittedName }
            ? emittedName
            : IrToDartNamingPolicy.ToMemberName(access.MemberName, null);

    private static void PrintCallTypeArguments(StringBuilder sb, IrCallExpression call)
    {
        if (call is not { HasExplicitTypeArguments: true, TypeArguments: { Count: > 0 } typeArgs })
            return;

        sb.Append('<');

        for (var i = 0; i < typeArgs.Count; i++)
        {
            if (i > 0)
                sb.Append(", ");

            sb.Append(FormatType(typeArgs[i]));
        }

        sb.Append('>');
    }

    private static IrTypeRef? ObjectPatternTypeOf(IrPropertyPattern prop) =>
        prop.Type ?? prop.InputType;

    private static string FormatObjectPatternType(IrTypeRef type)
    {
        var nonNull = type is IrNullableTypeRef nullable ? nullable.Inner : type;

        return nonNull is IrDynamicTypeRef or IrUnknownTypeRef ? "Object" : FormatType(nonNull);
    }

    private static string FormatType(IrTypeRef type) =>
        DartTypeFormatter.Format(IrToDartTypeMapper.Map(type));
}
