using Metano.Compiler.IR;
using Metano.Compiler.TypeScript.AST;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// The member a class declares under a root fast-path name of an interface it
/// implements more than once (spec 013 DECIDED-30, FR-036):
/// <c>C : IConv&lt;int&gt;, IConv&lt;string&gt;</c> needs <c>convX</c> for both
/// <c>Conv(int x)</c> and <c>Conv(string x)</c>, so <c>convX</c> is a runtime
/// dispatcher over the class's implementations, with one signature per
/// construction. Each branch holds its implementation's body (NFR-003): no
/// per-implementation fast path is emitted. The exceptions are the bodies a
/// branch cannot hold, which live in private members the branch returns: an
/// iterator, since a branch cannot hold its <c>yield</c> (#808), and an
/// <c>async</c> body beside a construction that answers no promise, since the
/// dispatcher cannot be <c>async</c> then (#625). A construction implemented
/// outside the dispatcher, by an inherited method or an override of a base
/// method (<see cref="IrConstructedRoot.Forwards"/>, #594), gets a branch that
/// calls that method by its own name. A class whose base already
/// declares the name overrides it and forwards the constructions it does not
/// implement to <c>super</c>.
/// </summary>
internal static class IrToTsConstructedRootDispatcherBridge
{
    /// <param name="name">The root's fast-path name, as its interface declares it.</param>
    /// <param name="root">The root and its constructions in the class.</param>
    /// <param name="implementations">The class's methods anchored on the root.</param>
    /// <param name="classTypeParameters">The class's type parameters, which a
    /// parameter's type check resolves against.</param>
    /// <returns>The private member of each implementation whose body no branch
    /// can hold (<see cref="TsHoistedBodyMember"/>), then the dispatcher.</returns>
    public static IReadOnlyList<TsMethodMember> BuildMembers(
        string name,
        IrConstructedRoot root,
        IReadOnlyList<IrMethodDeclaration> implementations,
        IReadOnlyList<IrTypeParameter> classTypeParameters,
        IrToTsBridgeContext context
    )
    {
        var typeOverrides = context.TypeOverrides;
        var classScope = new TypeCheckScope(classTypeParameters, typeOverrides)
        {
            RuntimeTypes = context.RuntimeTypes,
            DescriptorScope = context.TypeParameters,
        }.WithDelegateAritiesOf(implementations.Select(method => method.Parameters));

        var isAsync = IrToTsOverloadDispatcherBridge.DispatchesAsAsync(
            root.Constructions.Concat(implementations)
                .Select(method => (method.Semantics, method.ReturnType))
        );

        var memberNames = MemberNamesOf(name, implementations, isAsync, context);

        var branches = implementations
            .Select(method => new RootBranch(method, () =>
                BuildImplementationBranch(method, memberNames, classScope, context)
            ))
            .Concat(ForwardBranchesOf(root, classScope));

        var sorted = OverloadDispatchOrder.Sort(branches, branch => branch.Signature.Parameters);

        var body = sorted
            .Select(branch => (TsStatement)branch.Build())
            .Append(
                root.IsInherited
                    ? IrToTsOverloadDispatcherBridge.ForwardToBase(name, root.Constructions)
                    : IrToTsOverloadDispatcherBridge.NoMatchingOverload(name)
            )
            .ToList();

        var dispatcher = new TsMethodMember(
            name,
            IrToTsOverloadDispatcherBridge.DispatcherParameters(),
            IrToTsOverloadDispatcherBridge.ResolveCommonReturnType(
                [.. root.Constructions, .. implementations],
                isAsync,
                typeOverrides
            ),
            body,
            Async: isAsync,
            Overloads: root.Constructions.Select(construction =>
                    SignatureOf(construction, typeOverrides)
                )
                .ToList(),
            Override: root.IsInherited
        );

        return
        [
            .. memberNames.Select(entry => BuildBodyMember(entry.Key, entry.Value, context)),
            dispatcher,
        ];
    }

    /// <summary>
    /// The branch of one implementation: a call into its private member when it
    /// has one, else its inlined body.
    /// </summary>
    private static TsIfStatement BuildImplementationBranch(
        IrMethodDeclaration method,
        IReadOnlyDictionary<IrMethodDeclaration, string> memberNames,
        TypeCheckScope classScope,
        IrToTsBridgeContext context
    ) =>
        memberNames.TryGetValue(method, out var memberName)
            ? IrToTsOverloadDispatcherBridge.BuildDelegatingBranch(
                method,
                memberName,
                new TsIdentifier("this"),
                classScope
            )
            : BuildBranch(method, classScope, context);

    /// <summary>
    /// The private member name of each implementation whose body a branch of the
    /// dispatcher cannot hold (<see cref="CannotInlineIntoBranch"/>). Keyed by
    /// instance: two implementations may be equal as records.
    /// </summary>
    private static OrderedDictionary<IrMethodDeclaration, string> MemberNamesOf(
        string dispatcherName,
        IReadOnlyList<IrMethodDeclaration> implementations,
        bool isDispatcherAsync,
        IrToTsBridgeContext context
    ) =>
        new(
            implementations
                .Where(method => CannotInlineIntoBranch(method, isDispatcherAsync))
                .Select(
                    (method, ordinal) =>
                        KeyValuePair.Create(
                            method,
                            MemberNameOf(dispatcherName, method, ordinal, context)
                        )
                ),
            ReferenceEqualityComparer.Instance
        );

    /// <summary>
    /// Every iterator, and every <c>async</c> method when the dispatcher is not
    /// <c>async</c>.
    /// </summary>
    private static bool CannotInlineIntoBranch(
        IrMethodDeclaration method,
        bool isDispatcherAsync
    ) =>
        method.Semantics.IsGenerator || (!isDispatcherAsync && method.Semantics.IsAsyncNonIterator);

    private static string MemberNameOf(
        string dispatcherName,
        IrMethodDeclaration method,
        int ordinal,
        IrToTsBridgeContext context
    ) =>
        method.Semantics.IsGenerator
            ? TsHoistedBodyMember.IteratorNameOf(dispatcherName, context.InheritanceDepth, ordinal)
            : TsHoistedBodyMember.AsyncBodyNameOf(
                dispatcherName,
                context.InheritanceDepth,
                ordinal
            );

    private static TsMethodMember BuildBodyMember(
        IrMethodDeclaration method,
        string name,
        IrToTsBridgeContext context
    ) =>
        TsHoistedBodyMember.Build(
            name,
            IrToTsOverloadDispatcherBridge.FastPathParameters(method, context),
            IrToTsTypeMapper.Map(method.ReturnType, context.TypeOverrides),
            IrToTsStatementBridge.MapBody(method.Body ?? [], context),
            isStatic: false,
            method.Semantics,
            IrToTsOverloadDispatcherBridge.MapTypeParameters(method.TypeParameters)
        );

    /// <summary>
    /// One branch per construction implemented outside the dispatcher: it
    /// tests the construction's parameters and calls the implementation
    /// (<c>return this.convInt32(args[0] as number);</c>).
    /// </summary>
    private static IEnumerable<RootBranch> ForwardBranchesOf(
        IrConstructedRoot root,
        TypeCheckScope classScope
    ) =>
        root
            .Constructions.Zip(root.Forwards)
            .Select(pair =>
                pair.Second is { } implementation
                && TsOverloadCallSites.ImplementationNameOf(implementation) is { } target
                    ? new RootBranch(pair.First, () =>
                        IrToTsOverloadDispatcherBridge.BuildDelegatingBranch(
                            pair.First,
                            target,
                            new TsIdentifier("this"),
                            classScope
                        )
                    )
                    : null
            )
            .OfType<RootBranch>();

    private static TsMethodOverload SignatureOf(
        IrMethodDeclaration construction,
        IrToTsTypeOverrides? typeOverrides
    ) =>
        new(
            IrToTsOverloadDispatcherBridge.SignatureParameters(construction, typeOverrides),
            IrToTsTypeMapper.Map(construction.ReturnType, typeOverrides),
            IrToTsOverloadDispatcherBridge.MapTypeParameters(construction.TypeParameters)
        );

    /// <summary>
    /// <c>if (guard) { const x = args[0] as number; …body…; }</c>, ending in
    /// <c>return;</c> for a <c>void</c> implementation, so a later branch
    /// never runs on the same call.
    /// </summary>
    private static TsIfStatement BuildBranch(
        IrMethodDeclaration method,
        TypeCheckScope classScope,
        IrToTsBridgeContext context
    )
    {
        var arguments = new OverloadArgumentShape(method.Parameters);

        var scope = classScope.Within(method);

        var statements = method
            .Parameters.Select(
                (parameter, index) =>
                    (TsStatement)
                        new TsVariableDeclaration(
                            IrToTsNamingPolicy.ToParameterName(parameter.Name),
                            new TsCastExpression(
                                BindArgument(arguments, parameter, index, context),
                                // Same shape as the shared dispatcher argument casts; #547
                                // covers this site and the BCL-constrained import gap.
                                IrToTsTypeMapper.MapParameterType(parameter, context.TypeOverrides)
                            )
                        )
            )
            .Concat(IrToTsStatementBridge.MapBody(method.Body ?? [], context))
            .ToList();

        if (method.ReturnType is IrPrimitiveTypeRef { Primitive: IrPrimitive.Void })
            statements.Add(new TsReturnStatement());

        return new TsIfStatement(arguments.Guard(scope), statements);
    }

    /// <summary>
    /// The value bound to the parameter at <paramref name="index"/>, or its C#
    /// default when the call omitted it.
    /// </summary>
    private static TsExpression BindArgument(
        OverloadArgumentShape arguments,
        IrParameter parameter,
        int index,
        IrToTsBridgeContext context
    )
    {
        var argument = arguments.ValueOf(index);

        if (parameter.DefaultValue is not { } defaultValue)
            return argument;

        return new TsConditionalExpression(
            OverloadArgumentShape.IsOmitted(argument),
            IrToTsExpressionBridge.Map(defaultValue, context),
            argument
        );
    }

    /// <summary>
    /// A branch of the dispatcher: the parameters it tests, which order it
    /// among the others, and how to build it.
    /// </summary>
    private sealed record RootBranch(IrMethodDeclaration Signature, Func<TsIfStatement> Build);
}
