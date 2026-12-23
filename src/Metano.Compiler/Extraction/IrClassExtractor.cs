using Metano.Compiler.Frontend.Roslyn;
using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.Extraction;

/// <summary>
/// Extracts an <see cref="IrClassDeclaration"/> from a Roslyn class/struct/record symbol.
/// <para>
/// <b>Scope:</b> Emits the type header (name, visibility, semantics, base type, interfaces,
/// type parameters, attributes), member signatures (fields, properties, methods, events
/// with semantic flags), and constructor shapes (primary + overloads with parameter
/// promotion flags). Method bodies, property getter/setter bodies, initializer
/// expressions, and constructor bodies are left null and filled in when expression
/// extraction is available. Nested types are <em>not</em> extracted here; each
/// language target collects runtime requirements for the nested companion variants
/// it emits (the TypeScript target does so in <c>TypeTransformer.ScanIrRuntimeRequirements</c>).
/// </para>
/// </summary>
public static class IrClassExtractor
{
    public static IrClassDeclaration Extract(
        INamedTypeSymbol type,
        IrExtractionContext? context = null
    )
    {
        context ??= IrExtractionContext.Empty;
        var originResolver = context.OriginResolver;
        var compilation = context.Compilation;
        var target = context.Target;

        var semantics = ExtractSemantics(type, context);

        ValueEqualityShapeReporter.Report(type, semantics.ValueEquality, context.GroupingPolicy);
        UndispatchedOverrideShapeReporter.Report(type, context.GroupingPolicy);

        var baseType =
            type.BaseType is not null && IsMeaningfulBase(type.BaseType)
                ? IrTypeRefMapper.Map(type.BaseType, originResolver, target)
                : null;

        var emittedInterfaces = SymbolHelper.EmittedInterfaces(type, target);

        var interfaces =
            emittedInterfaces.Count > 0
                ? emittedInterfaces
                    .Select(i => IrTypeRefMapper.Map(i, originResolver, target))
                    .ToList()
                : null;

        var typeParameters = IrTypeParameterExtractor.ExtractAll(
            type.TypeParameters,
            originResolver,
            target
        );

        // Detect primary-constructor parameters captured implicitly by
        // member bodies. Walk the type's method/property syntax once
        // BEFORE extracting members: the captured-param map drives an
        // identifier-rewrite inside `IrExpressionExtractor` so member
        // bodies see `this._field` instead of an out-of-scope param
        // binding. The map and its synthesized fields are scoped to
        // this type's extraction via an `AsyncLocal`.
        var deferInitializers = PrimaryConstructorInitializerDeferral.AppliesTo(type);

        // The promotion decision is made once and shared by the capture scan
        // and the constructor extraction, so the constructor folds exactly
        // the parameters whose reads the scan redirects to the property.
        var promotion = PrimaryConstructorPromotion.For(type, compilation, target);

        var captureScan = ImplicitCaptureDetector.Scan(
            type,
            compilation,
            originResolver,
            promotion,
            deferInitializers
        );

        OverridablePropertyConstructionReads.Report(type, compilation, target);

        var members = ExtractWithCaptureContext(captureScan, deferInitializers, () =>
            ExtractMembers(type, context)
        );
        members.AddRange(captureScan.SynthesizedFields);

        var constructor = IrConstructorExtractor.Extract(type, context, promotion);

        // Mark constructor parameters that are captured by a field
        // initializer (DI-style: `private readonly IFoo _foo = foo;`). The
        // extractor needs both halves to be available — the field IR for the
        // identifier match, the constructor IR for the parameter slot — so
        // it runs as a post-processing pass after the regular member /
        // constructor extraction completes.
        constructor = AnnotateCapturedParams(constructor, members);

        // Annotate constructor params synthesized by the implicit-capture
        // scan. The detector already paired each param with the right
        // field name; surface that on the IR so the backend's ctor body
        // emitter assigns the field the same way it does for explicit
        // captures.
        constructor = AnnotateImplicitCaptures(constructor, captureScan.CapturedParams);

        // Initializers that read a primary-constructor parameter move into
        // the constructor body, where the parameter is in scope. Runs after
        // both capture annotations: reads of a captured field trigger it.
        if (deferInitializers)
        {
            var deferral = PrimaryConstructorInitializerDeferral.Apply(
                type,
                members,
                constructor,
                target
            );

            members = deferral.Members;
            constructor = deferral.Constructor;
        }

        constructor = WithFinalPrimaryChainTargets(constructor);

        var baseTypeArguments =
            type.BaseType is { IsGenericType: true } bt
            && context.ReifiedTypeAnalysis.CarriesTypeArguments(bt.OriginalDefinition)
                ? bt
                    .TypeArguments.Select(arg => IrTypeRefMapper.Map(arg, originResolver, target))
                    .ToList()
                : null;

        return new IrClassDeclaration(
            type.Name,
            IrVisibilityMapper.Map(type.DeclaredAccessibility),
            semantics,
            BaseType: baseType,
            Interfaces: interfaces,
            Members: members.Count > 0 ? members : null,
            Constructor: constructor,
            NestedTypes: null,
            TypeParameters: typeParameters,
            Attributes: IrAttributeExtractor.Extract(type),
            EqualityMembers: IrRecordEqualityMemberExtractor.Extract(type, originResolver, target)
        )
        {
            ConstructedRoots = MultiplyConstructedInterfaces.RootsOf(type, context),
            StaticInitializer = IrStaticConstructorExtractor.Extract(type, context),
            ReifiedTypeParameters = context.ReifiedTypeAnalysis.ReifiedParametersOf(type),
            CarriesTypeArguments = context.ReifiedTypeAnalysis.CarriesTypeArguments(type),
            ComparesTypeArguments = context.ReifiedTypeAnalysis.CarriesTypeArgumentsInHierarchy(
                type
            ),
            BaseTypeArguments = baseTypeArguments,
            OverridesBaseTypeArguments =
                baseTypeArguments is not null && AncestorGivesTypeArguments(type, context),
            HasParameterlessCtor = context.ReifiedTypeAnalysis.HasParameterlessCtor(type),
            Printing = IrRecordPrintingExtractor.Extract(type, semantics, context),
            ClosedCases = ExtractClosedCases(type, originResolver, target),
            ContainerTypeParameters = IrTypeParameterExtractor.ExtractAll(
                GenericContainers.TypeParametersOf(type),
                originResolver,
                target
            ),
        };
    }

    /// <summary>
    /// Whether a class between <paramref name="type"/> and the root declares base type
    /// arguments of its own, which those of <paramref name="type"/> override.
    /// </summary>
    private static bool AncestorGivesTypeArguments(
        INamedTypeSymbol type,
        IrExtractionContext context
    )
    {
        for (var ancestor = type.BaseType; ancestor is not null; ancestor = ancestor.BaseType)
        {
            if (
                ancestor.BaseType is { IsGenericType: true } grandparent
                && context.ReifiedTypeAnalysis.CarriesTypeArguments(grandparent.OriginalDefinition)
            )
                return true;
        }

        return false;
    }

    /// <summary>
    /// The direct cases of a closed class (spec 010 FR-C5), each written with the
    /// closed class's type parameters when it maps onto them; <c>null</c> for any
    /// other type.
    /// </summary>
    private static IReadOnlyList<IrClosedCase>? ExtractClosedCases(
        INamedTypeSymbol type,
        IrTypeOriginResolver? originResolver,
        Metano.Annotations.TargetLanguage? target
    )
    {
        if (!type.IsClosed)
            return null;

        return ClosedHierarchy
            .CasesOf(type)
            .Cases.Select(closedCase => new IrClosedCase(
                IrTypeRefMapper.Map(closedCase.AsSeenFromClosedType, originResolver, target),
                closedCase.Shape,
                closedCase
                    .FixedTypeArguments.Select(argument =>
                        IrTypeRefMapper.Map(argument, originResolver, target)
                    )
                    .ToList()
            ))
            .ToList();
    }

    private static T ExtractWithCaptureContext<T>(
        ImplicitCaptureDetector.Result captureScan,
        bool initializersRunInConstructor,
        Func<T> extract
    )
    {
        if (!captureScan.HasRewrites)
            return extract();

        var previous = IrExpressionExtractor.PrimaryCtorScope;

        IrExpressionExtractor.PrimaryCtorScope = new PrimaryCtorExtractionScope(
            captureScan.CapturedParams,
            captureScan.AliasedParams,
            initializersRunInConstructor
        );

        try
        {
            return extract();
        }
        finally
        {
            IrExpressionExtractor.PrimaryCtorScope = previous;
        }
    }

    /// <summary>
    /// Points every <c>: this(...)</c> chain that ends in the primary
    /// constructor at the final primary IR. A chain's target is built on its
    /// own, before the capture annotations and the initializer deferral that
    /// only the primary receives; without them, a backend inlining the chain
    /// would skip the captured-field assignments and the moved initializers.
    /// </summary>
    private static IrConstructorDeclaration? WithFinalPrimaryChainTargets(
        IrConstructorDeclaration? constructor
    )
    {
        if (constructor is not { IsPrimary: true, Overloads: { Count: > 0 } overloads })
            return constructor;

        var primary = constructor with { Overloads = null };

        return constructor with
        {
            Overloads = overloads
                .Select(overload =>
                    overload with
                    {
                        ThisChain = Retarget(overload.ThisChain, primary),
                    }
                )
                .ToList(),
        };
    }

    private static IrConstructorChain? Retarget(
        IrConstructorChain? chain,
        IrConstructorDeclaration primary
    ) =>
        chain switch
        {
            null => null,
            { Target.IsPrimary: true } => chain with { Target = primary },
            _ => chain with
            {
                Target = chain.Target with
                {
                    ThisChain = Retarget(chain.Target.ThisChain, primary),
                },
            },
        };

    /// <summary>
    /// Surfaces the implicit-capture map produced by
    /// <see cref="ImplicitCaptureDetector"/> on the constructor IR.
    /// The detector pairs each captured param with the synthesized
    /// backing field's name; mirroring that on
    /// <see cref="IrConstructorParameter.CapturedFieldName"/> lets
    /// the backend emit the <c>this._field = param</c> assignment
    /// using the same code path it uses for explicit captures.
    /// </summary>
    private static IrConstructorDeclaration? AnnotateImplicitCaptures(
        IrConstructorDeclaration? ctor,
        IReadOnlyDictionary<ISymbol, string>? capturedParams
    )
    {
        if (ctor is null || capturedParams is null || capturedParams.Count == 0)
            return ctor;

        var byParamName = capturedParams
            .Keys.OfType<IParameterSymbol>()
            .ToDictionary(p => p.Name, p => capturedParams[p], StringComparer.Ordinal);

        var annotated = ctor
            .Parameters.Select(p =>
                p.CapturedFieldName is null
                && byParamName.TryGetValue(p.Parameter.Name, out var fieldName)
                    ? p with
                    {
                        CapturedFieldName = fieldName,
                    }
                    : p
            )
            .ToList();

        return ctor with
        {
            Parameters = annotated,
        };
    }

    /// <summary>
    /// Walks the type's IR fields looking for a <c>= identifier</c>
    /// initializer that names one of the constructor's parameters; when
    /// found, annotates both halves: the parameter gets the field's name on
    /// <see cref="IrConstructorParameter.CapturedFieldName"/>, and the field
    /// gets <see cref="IrFieldDeclaration.IsCapturedByCtor"/> set to
    /// <c>true</c>. Backends use the pair to emit a
    /// <c>this._foo = foo</c> assignment in the constructor body and to
    /// suppress the field's initializer at the same time so the value is
    /// assigned exactly once.
    /// </summary>
    private static IrConstructorDeclaration? AnnotateCapturedParams(
        IrConstructorDeclaration? ctor,
        List<IrMemberDeclaration> members
    )
    {
        if (ctor is null || ctor.Parameters.Count == 0)
            return ctor;

        // paramName → fieldName + index of the capturing field in `members`,
        // scanning every field whose initializer is a bare identifier that
        // names a ctor parameter.
        Dictionary<string, (string FieldName, int FieldIndex)>? captures = null;
        for (var i = 0; i < members.Count; i++)
        {
            if (members[i] is not IrFieldDeclaration { Initializer: IrIdentifier id } field)
                continue;
            var match = ctor.Parameters.FirstOrDefault(p =>
                string.Equals(p.Parameter.Name, id.Name, StringComparison.OrdinalIgnoreCase)
            );
            if (match is null)
                continue;
            captures ??= new Dictionary<string, (string, int)>(StringComparer.OrdinalIgnoreCase);
            captures[match.Parameter.Name] = (field.Name, i);
        }
        if (captures is null)
            return ctor;

        // Mutate the members list in place so callers downstream see the
        // IsCapturedByCtor flag without us having to thread a new list back
        // to the parent extractor (the list is its own scratch buffer).
        foreach (var (fieldName, fieldIndex) in captures.Values)
            members[fieldIndex] = ((IrFieldDeclaration)members[fieldIndex]) with
            {
                IsCapturedByCtor = true,
            };

        var annotated = ctor
            .Parameters.Select(p =>
                captures.TryGetValue(p.Parameter.Name, out var capture)
                    ? p with
                    {
                        CapturedFieldName = capture.FieldName,
                    }
                    : p
            )
            .ToList();
        return ctor with { Parameters = annotated };
    }

    private static IrTypeSemantics ExtractSemantics(
        INamedTypeSymbol type,
        IrExtractionContext context
    )
    {
        var originResolver = context.OriginResolver;
        var target = context.Target;

        return new(
            IsRecord: type.IsRecord,
            IsValueType: type.IsValueType,
            IsStatic: type.IsStatic,
            IsAbstract: type.IsAbstract && !type.IsStatic,
            IsSealed: type.IsSealed && !type.IsStatic && !type.IsValueType,
            IsPlainObject: SymbolHelper.HasPlainObject(type),
            IsException: IsException(type),
            IsBranded: SymbolHelper.HasBranded(type),
            BrandedUnderlyingType: ExtractBrandedUnderlyingType(type, originResolver),
            IsJsTuple: SymbolHelper.HasJsTuple(type),
            IsJsxComponent: SymbolHelper.IsJsxComponent(type),
            JsxNativeElementTag: SymbolHelper.GetJsxNativeElementTag(type),
            RendersAsJsxElement: SymbolHelper.IsJsxRenderable(type),
            Enumerable: InterfaceContractExtractor.ExtractEnumerable(type, context),
            Enumerator: InterfaceContractExtractor.ExtractEnumerator(type, context),
            InheritsBackingField: BackingFieldDeclarations.AncestorDeclares(
                type,
                context.Compilation,
                target
            ),
            DeclaresToJson: OverrideChains.DeclaresToJson(
                type,
                context.Compilation,
                context.GroupingPolicy
            )
        )
        {
            ValueEquality = ValueEqualityShapes.Of(type, context.GroupingPolicy),
            IsClosed = type.IsClosed,
            Disposable = InterfaceContractExtractor.ExtractDisposable(type, context),
            AsyncEnumerable = InterfaceContractExtractor.ExtractAsyncEnumerable(type, context),
        };
    }

    /// <summary>
    /// Extracts the underlying primitive of an <c>[Branded]</c> struct: the
    /// type of the single wrapped value member resolved by
    /// <see cref="SymbolHelper.GetBrandedValueType"/>. Returns <c>null</c>
    /// when the type isn't a real wrapper, signalling to the consumer that it
    /// should fall through to the regular class/record path.
    /// </summary>
    private static IrTypeRef? ExtractBrandedUnderlyingType(
        INamedTypeSymbol type,
        IrTypeOriginResolver? originResolver
    ) =>
        SymbolHelper.GetBrandedValueType(type) is { } valueType
            ? IrTypeRefMapper.Map(valueType, originResolver)
            : null;

    private static bool IsException(INamedTypeSymbol type)
    {
        var current = type.BaseType;
        while (current is not null)
        {
            if (current.ToDisplayString() == "System.Exception")
                return true;
            current = current.BaseType;
        }
        return false;
    }

    private static bool IsMeaningfulBase(INamedTypeSymbol baseType)
    {
        if (baseType.SpecialType != SpecialType.None)
            return false;
        var name = baseType.ToDisplayString();
        return name != "System.Object" && name != "System.ValueType";
    }

    private static List<IrMemberDeclaration> ExtractMembers(
        INamedTypeSymbol type,
        IrExtractionContext context
    )
    {
        var target = context.Target;

        // Collect methods first, grouped by name, so we can fold sibling
        // overloads onto a single primary IrMethodDeclaration. Backends that
        // don't support overloading (Dart) rely on the Overloads slot to drive
        // a diagnostic; if each sibling shows up as a separate member the
        // warning never fires and the output emits duplicate methods.
        var result = new List<IrMemberDeclaration>();

        foreach (var member in type.GetMembers())
        {
            if (member.IsImplicitlyDeclared)
                continue;

            if (SymbolHelper.HasIgnore(member, target))
                continue;

            if (ExplicitImplementationFates.IsDropped(member, context.GroupingPolicy))
            {
                NarrowedClaimForwarders.ReportUnpublished(member, context.GroupingPolicy);
                continue;
            }

            switch (member)
            {
                case IFieldSymbol field when IrFieldExtractor.TryExtract(field, context) is { } f:
                    InheritedDataMemberHiding.ReportIfHiding(field, target);
                    result.Add(f);
                    break;

                case IPropertySymbol prop:
                    var property = NarrowedClaimForwarders.RepublishInherited(
                        IrPropertyExtractor.Extract(prop, context),
                        prop,
                        context
                    );

                    InheritedDataMemberHiding.ReportIfHiding(prop, target);

                    result.Add(DeclareUnderInterfaceName(property, prop));
                    break;

                case IEventSymbol evt:
                    result.Add(DeclareUnderInterfaceName(ExtractEvent(evt, context), evt));
                    break;
            }
        }

        // Methods fold onto one primary IrMethodDeclaration per group, its
        // siblings in Overloads: backends that don't support overloading
        // (Dart) rely on the Overloads slot to drive a diagnostic.
        foreach (var group in MethodOverloadGroups.Of(type, context.GroupingPolicy))
            result.Add(ExtractGroup(type, group, context));

        // System.Text.Json.SourceGeneration emits partial files whose syntax-tree order
        // can vary between compilations; sort members by kind and ordinal name so every
        // target receives a deterministic declaration list (#576, #689).
        if (SymbolHelper.IsJsonSerializerContext(type))
        {
            result.Sort(
                static (left, right) =>
                {
                    var kindCmp = MemberSortRank(left).CompareTo(MemberSortRank(right));
                    if (kindCmp != 0)
                        return kindCmp;

                    return StringComparer.Ordinal.Compare(left.Name, right.Name);
                }
            );
        }

        return result;
    }

    private static int MemberSortRank(IrMemberDeclaration member) =>
        member switch
        {
            IrFieldDeclaration => 0,
            IrPropertyDeclaration => 1,
            IrEventDeclaration => 2,
            IrMethodDeclaration => 3,
            _ => 4,
        };

    /// <summary>
    /// Extracts one method group. A single method that is its own root is an
    /// ordinary method. A dispatched group is named (spec 013 FR-001, FR-025)
    /// and returned widest overload first, the primary carrying the others and
    /// the overloads of the dispatcher it inherits.
    /// </summary>
    private static IrMethodDeclaration ExtractGroup(
        INamedTypeSymbol type,
        MethodOverloadGroup group,
        IrExtractionContext context
    )
    {
        if (!group.IsDispatched)
            return ExtractMethod(group.DeclaredMembers.First().Symbol, context);

        var named = ExtractNamedOverloads(type, group, context);

        var widestFirst = group
            .Members.OrderByDescending(ParameterCountOf)
            .Select(member => named[member])
            .ToList();

        return widestFirst[0] with
        {
            Overloads = widestFirst.Count > 1 ? widestFirst.Skip(1).ToList() : null,
            HasReservedPlainName = group.RequiresDistinctNames,
            InheritedOverloads = group
                .InheritedOverloads?.Select(overload =>
                    InheritedSignatureOf(type, group.Name, overload, context)
                )
                .ToList(),
        };
    }

    /// <summary>The parameters a member declares (a <c>params</c> one counts once).</summary>
    private static int ParameterCountOf(GroupMember member) =>
        member is DeclaredMember { Symbol: var symbol }
            ? symbol.Parameters.Length
            : member.MaximumArity;

    /// <summary>An overload of an inherited dispatcher as the deriving type lists it.</summary>
    private static IrMethodDeclaration InheritedSignatureOf(
        INamedTypeSymbol type,
        string groupName,
        GroupMember overload,
        IrExtractionContext context
    ) =>
        overload switch
        {
            DeclaredMember declared => DeclareUnderInterfaceName(
                IrMethodExtractor.ExtractForeignSignature(declared.Symbol, context),
                declared.Symbol
            ),
            SynthesizedMember synthesized => IrSynthesizedMemberExtractor.SignatureOf(
                type,
                groupName,
                synthesized.Kind,
                context
            ),
            _ => throw new InvalidOperationException($"Unknown group member {overload}."),
        };

    /// <summary>
    /// Extracts a group's overloads and records, on each, its suffix, its
    /// declaration ordinal and the root it is anchored on; a declared overload
    /// a dispatcher cannot tell from the group's synthesized member is marked
    /// (spec 013 FR-042).
    /// </summary>
    private static IReadOnlyDictionary<GroupMember, IrMethodDeclaration> ExtractNamedOverloads(
        INamedTypeSymbol type,
        MethodOverloadGroup group,
        IrExtractionContext context
    )
    {
        var policy = context.GroupingPolicy;
        var suffixes = MethodOverloadGroups.SuffixesOf(type, group, policy);
        var shadowed = SynthesizedShadowing.ShadowedBy(type, group);

        SynthesizedShadowingReporter.Report(type, group, shadowed, policy);
        SynthesizedGroupMembers.ReportSpelledAlike(type, group, policy);
        var declared = group.DeclaredMembers.ToList();

        var symbolSuffixes = declared.ToDictionary(
            member => member.Symbol,
            member => suffixes[member],
            (IEqualityComparer<IMethodSymbol>)SymbolEqualityComparer.Default
        );

        var named = OverloadGroupNaming.Apply(
            declared
                .Select(member => (member.Symbol, ExtractMethod(member.Symbol, context)))
                .ToList(),
            method => symbolSuffixes[method]
        );

        return group.Members.ToDictionary(
            member => member,
            member =>
                WithPin(
                    DeclarationOf(type, group, member, named, suffixes[member], context),
                    group,
                    member,
                    policy
                ) with
                {
                    DeclarationOrdinal = member.Ordinal,
                    Anchor = AnchorOf(member, context),
                    IsShadowedBySynthesized = IsShadowed(member, shadowed),
                }
        );
    }

    /// <summary>
    /// Records on the declaration's overload name whether a <c>[Name]</c> pins
    /// its suffix (spec 013 FR-005); a synthesized member is never pinned.
    /// </summary>
    private static IrMethodDeclaration WithPin(
        IrMethodDeclaration declaration,
        MethodOverloadGroup group,
        GroupMember member,
        OverloadGroupingPolicy policy
    )
    {
        var isPinned =
            member is DeclaredMember declared
            && MethodOverloadGroups.IsPinned(group, declared, policy);

        if (!isPinned || declaration.OverloadName is not { } name)
            return declaration;

        return declaration with
        {
            OverloadName = name with { IsPinned = true },
        };
    }

    private static bool IsShadowed(GroupMember member, IReadOnlySet<DeclaredMember> shadowed) =>
        member is DeclaredMember declared && shadowed.Contains(declared);

    private static IrMethodDeclaration DeclarationOf(
        INamedTypeSymbol type,
        MethodOverloadGroup group,
        GroupMember member,
        IReadOnlyDictionary<IMethodSymbol, IrMethodDeclaration> named,
        string suffix,
        IrExtractionContext context
    ) =>
        member switch
        {
            DeclaredMember declared => named[declared.Symbol],
            SynthesizedMember synthesized => IrSynthesizedMemberExtractor.Extract(
                type,
                group.Name,
                synthesized,
                suffix,
                context
            ),
            _ => throw new InvalidOperationException($"Unknown group member {member}."),
        };

    private static IrOverloadAnchor? AnchorOf(GroupMember member, IrExtractionContext context)
    {
        if (member.Anchor is not { } anchor)
            return null;

        var policy = context.GroupingPolicy;

        var furtherRoots = anchor
            .FurtherRoots.Select(root => MethodOverloadGroups.RefOf(root, policy))
            .ToList();

        return new IrOverloadAnchor(
            RefOf(anchor.Root, policy),
            anchor.Kind,
            furtherRoots.Count > 0 ? furtherRoots : null,
            ReimplementedRootsOf(anchor, policy)
        );
    }

    private static IrOverloadRef RefOf(AnchorRoot root, OverloadGroupingPolicy policy) =>
        root switch
        {
            DeclaredRoot declared => MethodOverloadGroups.RefOf(declared.Method, policy),
            SynthesizedRoot synthesized => MethodOverloadGroups.SynthesizedRefOf(
                synthesized.Owner,
                synthesized.Kind,
                policy
            )
                ?? throw new InvalidOperationException(
                    $"'{synthesized.Owner.Name}' inserted no synthesized {synthesized.Kind}."
                ),
            _ => throw new InvalidOperationException($"Unknown anchor root {root}."),
        };

    private static IReadOnlyList<IrOverloadRef>? ReimplementedRootsOf(
        MemberAnchor anchor,
        OverloadGroupingPolicy policy
    )
    {
        var roots = (anchor.ReimplementedRoots ?? [])
            .Select(root => MethodOverloadGroups.RefOf(root, policy))
            .ToList();

        return roots.Count > 0 ? roots : null;
    }

    private static IrEventDeclaration ExtractEvent(IEventSymbol evt, IrExtractionContext context) =>
        new(
            evt.Name,
            IrVisibilityMapper.MapMember(evt, context),
            evt.IsStatic,
            IrTypeRefMapper.Map(evt.Type, context.OriginResolver)
        )
        {
            Attributes = IrAttributeExtractor.Extract(evt),
            RepublishesInherited = NarrowedClaimForwarders.RepublishesInherited(evt, context),
        };

    private static IrMethodDeclaration ExtractMethod(
        IMethodSymbol method,
        IrExtractionContext context
    )
    {
        var declaration = IrMethodExtractor.Extract(method, context);

        return DeclareUnderInterfaceName(
            NarrowedClaimForwarders.CallThroughBase(declaration, method, context),
            method
        );
    }

    /// <summary>
    /// The targets have no explicit interface implementations, so an explicit member
    /// (<c>string IPlain.Name</c>) is declared as a public member under the interface
    /// member's name and attributes — exactly what every call site through the
    /// interface type emits. The interface member's attributes replace the explicit
    /// member's on purpose: call sites bind to the interface member, so its
    /// <c>[Name]</c> and <c>[ObjectArgs]</c> decide the declared shape. Any other
    /// member is returned unchanged.
    /// </summary>
    private static T DeclareUnderInterfaceName<T>(T declaration, ISymbol member)
        where T : IrMemberDeclaration
    {
        if (
            ExplicitImplementationLowering.ImplementedInterfaceMember(member) is not { } implemented
        )
            return declaration;

        IrMemberDeclaration renamed = declaration with
        {
            Name = implemented.Name,
            Visibility = IrVisibility.Public,
            Attributes = IrAttributeExtractor.Extract(implemented),
        };

        return (T)renamed;
    }
}
