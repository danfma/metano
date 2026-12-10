using Metano.Compiler.Analysis;
using Metano.Compiler.IR;
using Metano.Compiler.Mappings;
using Metano.Compiler.TypeScript.AST;
using Metano.Compiler.TypeScript.Transformation;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// Lowers a C# <c>switch</c> statement. One whose labels are all plain
/// constants maps to a JS <c>switch</c> on the subject. Every other label
/// needs a test a JS <c>switch</c> cannot express by <c>===</c> — a pattern, a
/// <c>when</c> guard, a NaN constant (<c>NaN === NaN</c> is false), or
/// <c>null</c> (which C# also matches against an absent value) — so the
/// statement becomes <c>switch (true)</c> with one boolean test per label:
/// <list type="bullet">
///   <item>Labels keep their source order, sections their fallthrough shape
///   (empty cases ahead of the shared body) and <c>default</c> its place;
///   <c>break</c> keeps leaving the switch.</item>
///   <item>The tests read the subject once each, so a subject other than
///   <c>this</c> or a local no guard reassigns is first evaluated into a
///   block-scoped <c>const $subject</c>.</item>
///   <item>A single-label section whose pattern declares locals binds them at
///   the top of its body, in a block of its own (sections share one JS
///   scope); TypeScript narrows the subject there by the case test.</item>
///   <item>An unguarded <c>case var x:</c> / <c>case _:</c> matches whatever
///   is left, so without an explicit <c>default</c> it becomes the
///   <c>default</c> case, which also lets TypeScript see the switch is
///   exhaustive.</item>
/// </list>
/// </summary>
internal static class IrToTsSwitchStatementBridge
{
    /// <summary>
    /// The block-scoped local holding a hoisted subject. <c>$</c> keeps it
    /// clear of every C# identifier; a nested switch shadows it in its own
    /// block.
    /// </summary>
    private const string SubjectLocalName = "$subject";

    internal static TsStatement Map(IrSwitchStatement sw, IrToTsBridgeContext context)
    {
        var subject = IrToTsExpressionBridge.Map(sw.Expression, context);
        var (sharedLocals, hoistedSwitch) = SwitchSharedLocals.Hoist(sw);

        // A module member and a hoisted function or variable can render as the same
        // free name. Evaluate the discriminant outside the new declaration scope.
        var subjectReads = new TsIdentifierReads([new TsExpressionStatement(subject)]);

        if (
            sharedLocals.Any(declaration =>
                declaration switch
                {
                    IrLocalFunctionStatement function => subjectReads.Mentions(
                        IrToTsNamingPolicy.ToLocalName(function.Function.Name)
                    ),
                    IrVariableDeclaration variable => subjectReads.Mentions(
                        IrToTsNamingPolicy.ToLocalName(variable.Name)
                    ),
                    _ => false,
                }
            )
        )
        {
            var name = TsTemporaries.Reserve(context, [SubjectLocalName], out var bodyContext)[0];
            var savedSubject = new TsIdentifier(name);

            return new TsBlockStatement([
                new TsVariableDeclaration(name, HoistedSubjectValue(subject)),
                new TsBlockStatement([
                    .. sharedLocals.Select(local => IrToTsStatementBridge.Map(local, bodyContext)),
                    .. SwitchStatements(
                        hoistedSwitch with
                        {
                            Expression = new IrIdentifier(name),
                        },
                        savedSubject,
                        bodyContext
                    ),
                ]),
            ]);
        }

        var switchStatements = SwitchStatements(hoistedSwitch, subject, context);
        var needsEnclosingBlock = sharedLocals.Count > 0 || switchStatements.Count > 1;

        if (!needsEnclosingBlock)
            return switchStatements[0];

        return new TsBlockStatement([
            .. sharedLocals.Select(local => IrToTsStatementBridge.Map(local, context)),
            .. switchStatements,
        ]);
    }

    /// <summary>
    /// A JS <c>switch</c> on the subject when every label is a plain
    /// constant; otherwise the boolean case tests.
    /// </summary>
    private static IReadOnlyList<TsStatement> SwitchStatements(
        IrSwitchStatement sw,
        TsExpression subject,
        IrToTsBridgeContext context
    )
    {
        if (NeedsBooleanCaseTests(sw))
            return SubjectAndCaseTests(sw, subject, context);

        return
        [
            new TsSwitchStatement(
                subject,
                [.. sw.Cases.SelectMany(section => MapConstantSection(section, context))]
            )
            {
                Label = LabelOf(sw),
            },
        ];
    }

    /// <summary>
    /// The boolean case tests, preceded by the hoisted subject when the
    /// tests cannot read it directly.
    /// </summary>
    private static IReadOnlyList<TsStatement> SubjectAndCaseTests(
        IrSwitchStatement sw,
        TsExpression subject,
        IrToTsBridgeContext context
    )
    {
        if (CanReadSubjectPerTest(sw))
            return [LowerToBooleanCaseTests(sw, subject, context)];

        return
        [
            new TsVariableDeclaration(SubjectLocalName, HoistedSubjectValue(subject)),
            LowerToBooleanCaseTests(sw, new TsIdentifier(SubjectLocalName), context),
        ];
    }

    /// <summary>
    /// An element read is asserted non-undefined (<c>xs[0]!</c>): the
    /// <c>undefined</c> that <c>noUncheckedIndexedAccess</c> adds stands for
    /// an out-of-range read, which C# would have thrown on, and would
    /// otherwise reach every designator bound from the subject.
    /// </summary>
    private static TsExpression HoistedSubjectValue(TsExpression subject) =>
        subject is TsElementAccess ? new TsPostfixUnaryExpression(subject, "!") : subject;

    private static bool NeedsBooleanCaseTests(IrSwitchStatement sw) =>
        sw.Cases.SelectMany(section => section.Labels).Any(NeedsBooleanTest);

    private static bool NeedsBooleanTest(IrCaseLabel label) =>
        label switch
        {
            IrPatternCaseLabel => true,
            // A boxed enum constant compares through the box (spec 011 FR-050).
            IrConstantCaseLabel { InputType: not null } => true,
            // A decimal constant compares by value, never by `===` (#875).
            IrConstantCaseLabel { ComparesDecimal: true } => true,
            IrConstantCaseLabel constant => DefeatsStrictEquality(constant),
            _ => false,
        };

    /// <summary>
    /// <c>NaN</c> is never <c>===</c> to itself, and C# <c>null</c> also
    /// matches the <c>undefined</c> of an absent value.
    /// </summary>
    private static bool DefeatsStrictEquality(IrConstantCaseLabel constant) =>
        constant.IsNaN || constant.Value is IrLiteral { Kind: IrLiteralKind.Null };

    /// <summary>
    /// Whether re-reading the subject in every case test observes the value
    /// C# evaluated once: <c>this</c>, or a local that no guard reassigns.
    /// </summary>
    private static bool CanReadSubjectPerTest(IrSwitchStatement sw) =>
        sw.Expression switch
        {
            IrThisExpression => true,
            IrIdentifier { Name: var name } => !IrLocalReassignmentCollector
                .CollectFromExpressions([.. sw.Cases.SelectMany(GuardsOf)])
                .Contains(name),
            _ => false,
        };

    private static IEnumerable<IrExpression?> GuardsOf(IrSwitchCase section) =>
        section.Labels.OfType<IrPatternCaseLabel>().Select(label => label.WhenClause);

    /// <summary>
    /// <c>switch (true)</c> with one test per label. Without an explicit
    /// <c>default</c>, an unguarded <c>case var x:</c> / <c>case _:</c> is
    /// promoted to the <c>default</c> case; its section still binds <c>x</c>.
    /// </summary>
    private static TsSwitchStatement LowerToBooleanCaseTests(
        IrSwitchStatement sw,
        TsExpression subject,
        IrToTsBridgeContext context
    )
    {
        var promoteCatchAllToDefault = !sw.Cases.SelectMany(c => c.Labels).Any(IsDefaultLabel);

        var cases = sw.Cases.SelectMany(section =>
            MapTestedSection(section, subject, promoteCatchAllToDefault, context)
        );

        return new TsSwitchStatement(new TsLiteral("true"), [.. cases]) { Label = LabelOf(sw) };
    }

    private static bool IsDefaultLabel(IrCaseLabel label) => label is IrDefaultCaseLabel;

    /// <summary>An unguarded <c>case var x:</c> or <c>case _:</c>.</summary>
    private static bool IsCatchAllLabel(IrCaseLabel label) =>
        label is IrPatternCaseLabel { WhenClause: null, Pattern.AlwaysMatches: true };

    private static IEnumerable<TsSwitchCase> MapConstantSection(
        IrSwitchCase section,
        IrToTsBridgeContext context
    ) =>
        AttachBody(
            section.Labels.Select(label =>
                label is IrConstantCaseLabel constant
                    ? IrToTsExpressionBridge.Map(constant.Value, context)
                    : null
            ),
            IrToTsStatementBridge.MapSectionBody(section.Body, context)
        );

    private static IEnumerable<TsSwitchCase> MapTestedSection(
        IrSwitchCase section,
        TsExpression subject,
        bool promoteCatchAllToDefault,
        IrToTsBridgeContext context
    ) =>
        AttachBody(
            section.Labels.Select(label =>
                promoteCatchAllToDefault && IsCatchAllLabel(label)
                    ? null
                    : BuildLabelTest(label, subject, context)
            ),
            BuildTestedSectionBody(section, subject, context)
        );

    /// <summary>The label's case test; <c>null</c> for <c>default</c>.</summary>
    private static TsExpression? BuildLabelTest(
        IrCaseLabel label,
        TsExpression subject,
        IrToTsBridgeContext context
    ) =>
        label switch
        {
            IrConstantCaseLabel constant => IrToTsExpressionBridge.BuildCaseLabelTest(
                subject,
                constant,
                context
            ),
            IrPatternCaseLabel pattern => IrToTsExpressionBridge.BuildCasePatternTest(
                subject,
                pattern,
                context
            ),
            _ => null,
        };

    /// <summary>
    /// The section body, preceded by its designator bindings in a block of
    /// their own. Only a single-label section binds: C# never lets the body
    /// of a multi-label section read a designator, since no one label is
    /// known to have matched.
    /// </summary>
    private static IReadOnlyList<TsStatement> BuildTestedSectionBody(
        IrSwitchCase section,
        TsExpression subject,
        IrToTsBridgeContext context
    )
    {
        var body = IrToTsStatementBridge.MapSectionBody(section.Body, context);

        if (!SwitchSharedLocals.BindsDesignators(section))
            return body;

        var label = (IrPatternCaseLabel)section.Labels[0];
        var reassigned = IrLocalReassignmentCollector.CollectFromStatements(section.Body);

        var bindings = IrToTsExpressionBridge.BuildCaseLabelBindings(
            subject,
            label,
            reassigned,
            context
        );

        return [new TsBlockStatement([.. bindings, .. body])];
    }

    /// <summary>
    /// One JS case per label, in order: every label but the last gets an
    /// empty body and falls through to the shared one, as C# lets the labels
    /// of a section share it. A <c>null</c> test is the <c>default</c> case.
    /// </summary>
    private static IEnumerable<TsSwitchCase> AttachBody(
        IEnumerable<TsExpression?> tests,
        IReadOnlyList<TsStatement> body
    )
    {
        var labelTests = tests.ToList();

        return labelTests.Select(
            (test, i) => new TsSwitchCase(test, i == labelTests.Count - 1 ? body : [])
        );
    }

    /// <summary>The JavaScript label of a labeled <c>switch</c> (#772), spelled as C# names it.</summary>
    private static string? LabelOf(IrSwitchStatement sw) =>
        sw.Label is { } label ? TypeScriptNaming.ToLabel(label) : null;
}
