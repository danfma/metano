using Metano.Compiler.Analysis;
using Metano.Compiler.Diagnostics;
using Metano.Compiler.Extraction;
using Metano.Compiler.IR;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// C# scopes a local declared directly in a <c>switch</c> section to the whole
/// switch block, so a later section may assign and read it without the
/// declaring section having run. In JS such a section-level <c>let</c> or
/// <c>const</c> would hit the temporal dead zone (#755), and a section that
/// binds pattern designators is emitted in a block of its own, which would
/// hide the local altogether. Each local another section uses — in its body or
/// in its labels — is therefore declared ahead of the switch and its
/// declaration in the section becomes a plain assignment. A deconstruction, and
/// an <c>out</c> call in statement position (its result and its <c>out</c>
/// locals), declare several locals at once: when one of them is hoisted, all of
/// them are, and the statement stores into them (<c>[$found0, p] = call</c>,
/// <c>({ x, y } = point)</c>) instead of declaring them.
/// </summary>
internal static class SwitchSharedLocals
{
    /// <summary>
    /// The declarations to place before <paramref name="sw"/>, and the switch
    /// with those locals' declarations turned into assignments.
    /// </summary>
    public static (IReadOnlyList<IrStatement> Declarations, IrSwitchStatement Switch) Hoist(
        IrSwitchStatement sw
    )
    {
        // Sections are alternatives, not sequential scopes. Declare every direct
        // independent local function before the switch, including inert lexical-this
        // arrows. A designator-bound callable and its callers stay in their section.
        var functions = sw.Cases.SelectMany(section => HoistableFunctions(section, sw)).ToList();

        var shared = sw
            .Cases.SelectMany(section => SharedDeclarations(section, sw))
            .Select(declaration => declaration.Name)
            .ToHashSet();

        foreach (var declaration in SectionDeclarations(sw))
        {
            if (
                functions.Any(function =>
                    IrReferencedNames.AnyIn(function.Function.Body ?? [], [declaration.Name])
                )
            )
                shared.Add(declaration.Name);
        }

        if (shared.Count == 0 && functions.Count == 0)
            return ([], sw);

        var hoistedNames = WithDeconstructionSiblings(WithConstantDependencies(shared, sw), sw);

        var declarations = SectionDeclarations(sw)
            .Where(declaration => hoistedNames.Contains(declaration.Name))
            .ToList();

        var cases = sw
            .Cases.Select(section =>
                AssignHoisted(
                    section with
                    {
                        Body = section
                            .Body.Where(statement =>
                                statement is not IrLocalFunctionStatement local
                                || !functions.Contains(local)
                            )
                            .ToList(),
                    },
                    hoistedNames
                )
            )
            .ToList();

        return (
            [
                .. declarations.Select(BeforeSwitch),
                .. functions.Select(function =>
                    function with
                    {
                        IsReferencedBeforeDeclaration = false,
                    }
                ),
            ],
            sw with
            {
                Cases = cases,
            }
        );
    }

    private static IEnumerable<IrLocalFunctionStatement> HoistableFunctions(
        IrSwitchCase section,
        IrSwitchStatement sw
    )
    {
        var designators = section
            .Labels.OfType<IrPatternCaseLabel>()
            .SelectMany(label => IrPatternDesignators.DeclaredBy(label.Pattern))
            .Select(designator => designator.Name)
            .ToList();

        var functions = section.Body.OfType<IrLocalFunctionStatement>().ToList();

        var confined = functions
            .Where(function => IrReferencedNames.AnyIn(function.Function.Body ?? [], designators))
            .Select(function => function.Function.Name)
            .ToHashSet();

        // A callable that reaches a designator-bound callable must share its block.
        // Otherwise an apparently independent function would lose its callee when hoisted.
        while (true)
        {
            var added = false;

            foreach (var function in functions)
            {
                if (
                    !confined.Contains(function.Function.Name)
                    && IrReferencedNames.AnyIn(function.Function.Body ?? [], confined)
                )
                    added |= confined.Add(function.Function.Name);
            }

            if (!added)
                break;
        }

        foreach (var function in functions)
        {
            if (confined.Contains(function.Function.Name))
            {
                if (IsUsedInAnotherSection(function.Function.Name, section, sw))
                    DroppedCodeDiagnostics.Report(
                        $"Local function '{function.Function.Name}' captures a switch pattern designator; hoisting this capture is not supported.",
                        function.Span is { } span ? IrSourceSpanLocations.ToLocation(span) : null
                    );

                continue;
            }

            yield return function;
        }
    }

    /// <summary>
    /// Whether the section's body is emitted in a block of its own: a single
    /// pattern label that declares locals.
    /// </summary>
    internal static bool BindsDesignators(IrSwitchCase section) =>
        section.Labels is [IrPatternCaseLabel label]
        && IrPatternDesignators.Declares(label.Pattern);

    private static IEnumerable<IrVariableDeclaration> SharedDeclarations(
        IrSwitchCase section,
        IrSwitchStatement sw
    ) =>
        section
            .Body.SelectMany(DeclarationsOf)
            .Where(declaration => IsUsedInAnotherSection(declaration.Name, section, sw));

    private static IEnumerable<IrVariableDeclaration> SectionDeclarations(IrSwitchStatement sw) =>
        sw.Cases.SelectMany(section => section.Body.SelectMany(DeclarationsOf));

    /// <summary>
    /// The locals a section-level statement declares: a variable declaration,
    /// the <c>out var</c> locals of a call in statement position (#755), or the
    /// parts of a declaring deconstruction (#783), as uninitialized declarations
    /// of their types.
    /// </summary>
    private static IEnumerable<IrVariableDeclaration> DeclarationsOf(IrStatement statement) =>
        statement switch
        {
            IrVariableDeclaration declaration => [declaration],
            IrTupleDeconstruction { IsAssignment: false } deconstruction => PartsDeclaredBy(
                deconstruction
            ),
            _ => [],
        };

    private static IEnumerable<IrVariableDeclaration> PartsDeclaredBy(
        IrTupleDeconstruction deconstruction
    ) =>
        deconstruction.Initializer is IrOutArgumentCall call
            ? OutCallLocalsOf(deconstruction, call)
            : IrDeconstructionElement
                .BoundElementsOf(deconstruction.Elements)
                .Select(element => new IrVariableDeclaration(element.Name!, element.Type, null));

    /// <summary>
    /// Every local an <c>out</c> call's deconstruction binds, in slot order
    /// <c>[result, out1, …]</c>: the call's result (a condition's
    /// <c>$found</c>, or <c>ok</c> in <c>var ok = TryGet(s, out var p)</c>)
    /// typed by the call's result type, and each <c>out</c> local or the
    /// temporary of an existing target, typed by its declaration.
    /// </summary>
    private static IEnumerable<IrVariableDeclaration> OutCallLocalsOf(
        IrTupleDeconstruction deconstruction,
        IrOutArgumentCall call
    )
    {
        var slotTypes = call
            .OutArguments.Select(argument => (argument.Target as IrOutLocalDeclaration)?.Type)
            .ToList();

        if (call.ResultType is not null)
            slotTypes.Insert(0, call.ResultType);

        return deconstruction
            .Elements.Select(
                (element, slot) =>
                    (element.Name, Type: element.Type ?? slotTypes.ElementAtOrDefault(slot))
            )
            .Where(local => local.Name is not null)
            .Select(local => new IrVariableDeclaration(local.Name!, local.Type, null));
    }

    /// <summary>
    /// <paramref name="hoisted"/> plus every other local of a deconstruction or
    /// <c>out</c> call that declares a hoisted one: the statement then stores
    /// into all of them, so none may stay declared in its section.
    /// </summary>
    private static HashSet<string> WithDeconstructionSiblings(
        HashSet<string> hoisted,
        IrSwitchStatement sw
    )
    {
        var names = new HashSet<string>(hoisted);

        var siblings = sw
            .Cases.SelectMany(section => section.Body)
            .OfType<IrTupleDeconstruction>()
            .Select(DeclarationsOf)
            .Select(declarations => declarations.Select(declaration => declaration.Name).ToList())
            .Where(locals => locals.Any(hoisted.Contains));

        foreach (var locals in siblings)
            names.UnionWith(locals);

        return names;
    }

    /// <summary>
    /// <paramref name="hoisted"/> plus every constant a hoisted constant's
    /// initializer reads, transitively (#391): a hoisted constant keeps its
    /// initializer ahead of the switch, where a constant still declared in its
    /// section is out of scope. C# declares a local constant before its first
    /// use, so one pass in reverse source order reaches every dependency.
    /// </summary>
    private static HashSet<string> WithConstantDependencies(
        HashSet<string> hoisted,
        IrSwitchStatement sw
    )
    {
        var names = new HashSet<string>(hoisted);
        var constants = SectionDeclarations(sw).Where(declaration => declaration.IsConst).ToList();

        foreach (var constant in Enumerable.Reverse(constants))
        {
            if (IsReadByHoistedConstant(constant.Name, constants, names))
                names.Add(constant.Name);
        }

        return names;
    }

    private static bool IsReadByHoistedConstant(
        string name,
        IReadOnlyList<IrVariableDeclaration> constants,
        HashSet<string> hoisted
    ) =>
        constants.Any(constant =>
            hoisted.Contains(constant.Name)
            && constant.Initializer is { } initializer
            && IrReferencedNames.AnyIn(initializer, [name])
        );

    private static bool IsUsedInAnotherSection(
        string name,
        IrSwitchCase owner,
        IrSwitchStatement sw
    ) =>
        sw
            .Cases.Where(section => !ReferenceEquals(section, owner))
            .Any(section =>
                IrReferencedNames.AnyIn(section.Body, [name]) || IsReadByLabels(section, name)
            );

    /// <summary>
    /// True when a label of <paramref name="section"/> reads <paramref name="name"/>.
    /// C# tests the labels before the body of any later section runs, so a local that
    /// another section declares is hoisted for the label to see it.
    /// </summary>
    private static bool IsReadByLabels(IrSwitchCase section, string name) =>
        section
            .Labels.SelectMany(IrNodeChildren.ExpressionsOf)
            .Any(expression => IrReferencedNames.AnyIn(expression, [name]));

    private static IrSwitchCase AssignHoisted(IrSwitchCase section, HashSet<string> names) =>
        section with
        {
            Body =
            [
                .. section.Body.SelectMany(statement =>
                    RewriteHoistedDeclaration(statement, names)
                ),
            ],
        };

    private static IEnumerable<IrStatement> RewriteHoistedDeclaration(
        IrStatement statement,
        HashSet<string> names
    )
    {
        if (statement is IrTupleDeconstruction { IsAssignment: false } deconstruction)
            return [StoringParts(deconstruction, names)];

        if (statement is not IrVariableDeclaration declaration || !names.Contains(declaration.Name))
            return [statement];

        // Nothing left to assign: an uninitialized local, or a const already
        // declared ahead with its value.
        if (declaration.Initializer is null || declaration.IsConst)
            return [];

        return
        [
            new IrExpressionStatement(
                new IrBinaryExpression(
                    new IrIdentifier(declaration.Name),
                    IrBinaryOp.Assign,
                    declaration.Initializer
                )
            ),
        ];
    }

    /// <summary>
    /// The deconstruction storing into its locals, declared ahead of the
    /// switch, when any of them is hoisted (all of them are, see
    /// <see cref="WithDeconstructionSiblings"/>); the declaration itself
    /// otherwise.
    /// </summary>
    private static IrTupleDeconstruction StoringParts(
        IrTupleDeconstruction deconstruction,
        HashSet<string> names
    ) =>
        deconstruction.BoundNames.Any(names.Contains)
            ? deconstruction with
            {
                IsAssignment = true,
            }
            : deconstruction;

    /// <summary>
    /// A constant keeps its initializer, since C# needs no assignment to run
    /// before another section reads it. Any other local is declared
    /// uninitialized, with the type the compiler inferred for a <c>var</c>.
    /// </summary>
    private static IrVariableDeclaration BeforeSwitch(IrVariableDeclaration declaration) =>
        declaration.IsConst ? declaration : Uninitialized(declaration);

    private static IrVariableDeclaration Uninitialized(IrVariableDeclaration declaration) =>
        declaration with
        {
            Type = declaration.Type ?? declaration.InferredType,
            Initializer = null,
            IsConst = false,
        };
}
