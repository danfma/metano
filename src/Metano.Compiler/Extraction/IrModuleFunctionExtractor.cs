using Metano.Compiler.Diagnostics;
using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Extraction;

/// <summary>
/// Extracts <see cref="IrModuleFunction"/>s from a C# static class. Covers
/// <c>[ExportedAsModule]</c> classes (each ordinary public method becomes a
/// module-level function), classic <c>this T</c> extension methods (Roslyn
/// already exposes the receiver as the first parameter), classic-style
/// extension properties (folded into a getter-shaped function), and C# 14
/// <c>extension(R r) { ... }</c> blocks (each member inside becomes a
/// function with the receiver in the leading position).
/// <c>[ModuleEntryPoint]</c> bodies are not emitted here — the caller
/// unwraps them as top-level statements.
/// </summary>
public static class IrModuleFunctionExtractor
{
    /// <summary>
    /// Returns the module-level functions that should be emitted for
    /// <paramref name="type"/>, or an empty list if the class contributes nothing
    /// to the module form. Filtering of the containing class (e.g., checking
    /// <c>[ExportedAsModule]</c>) is the caller's responsibility; this extractor
    /// only walks the members it is given.
    /// </summary>
    public static IReadOnlyList<IrModuleFunction> Extract(
        INamedTypeSymbol type,
        IrExtractionContext? context = null
    )
    {
        context ??= IrExtractionContext.Empty;
        var originResolver = context.OriginResolver;
        var compilation = context.Compilation;
        var target = context.Target;

        var functions = new List<IrModuleFunction>();
        foreach (var member in type.GetMembers())
        {
            if (SymbolHelper.HasIgnore(member, target))
                continue;

            // Plain static methods (and classic `this T` extensions, which
            // Roslyn exposes the same way) — the one exported-module-function
            // predicate the claim pass and the export registry share decides
            // what this branch emits, so every consumer walks the same set.
            if (member is IMethodSymbol method && method.IsEmittedModuleFunction(target))
            {
                functions.Add(ConvertMethod(method, context));
                continue;
            }

            // Classic-style extension properties surface as IPropertySymbol
            // with a parameter list (the receiver). Fold each into a
            // getter-shaped module function — the first parameter is the
            // receiver, the body comes from the property's getter.
            if (
                member is IPropertySymbol prop
                && prop.Parameters.Length > 0
                && prop.DeclaredAccessibility == Accessibility.Public
                && !prop.IsImplicitlyDeclared
                && compilation is not null
            )
            {
                var propFn = ConvertClassicExtensionProperty(prop, context);
                if (propFn is not null)
                    functions.Add(propFn);
            }
        }

        // C# 14 `extension(R receiver) { ... }` blocks — Roslyn doesn't fold
        // their members into the containing type's member list the way classic
        // `this T` extensions do, so we walk the syntax directly. Each method
        // inside a block becomes an IrModuleFunction with the receiver as its
        // first parameter; extension properties collapse to getter-shaped
        // functions with only the receiver in the parameter list.
        if (compilation is not null)
        {
            foreach (var syntaxRef in type.DeclaringSyntaxReferences)
            {
                foreach (var node in syntaxRef.GetSyntax().DescendantNodes())
                {
                    if (node.Kind().ToString() != "ExtensionBlockDeclaration")
                        continue;

                    ExtractFromExtensionBlock(node, context, functions);
                }
            }
        }

        return functions;
    }

    /// <summary>
    /// The module function one emitted static method (<see
    /// cref="SymbolHelper.IsEmittedModuleFunction"/>) becomes — the function
    /// <see cref="Extract"/> produces for that member. A caller that needs
    /// each function beside the member it came from extracts member by
    /// member instead of joining two lists by position. A method the
    /// context's target does not emit as a module function is a caller bug
    /// and throws <see cref="ArgumentException"/>.
    /// </summary>
    public static IrModuleFunction ExtractFunction(
        IMethodSymbol method,
        IrExtractionContext? context = null
    )
    {
        var extraction = context ?? IrExtractionContext.Empty;

        if (!method.IsEmittedModuleFunction(extraction.Target))
        {
            throw new ArgumentException(
                $"'{method.Name}' is not an emitted module function.",
                nameof(method)
            );
        }

        return ConvertMethod(method, extraction);
    }

    /// <summary>
    /// Classic-style extension property — <c>public static T Foo(this X x) {…}</c>
    /// surfaces on Roslyn as an <see cref="IPropertySymbol"/> with the receiver
    /// in <see cref="IPropertySymbol.Parameters"/>. Emit it as a getter-shaped
    /// function: receiver + any extra parameters up front, body pulled from
    /// the property's get accessor.
    /// </summary>
    private static IrModuleFunction? ConvertClassicExtensionProperty(
        IPropertySymbol prop,
        IrExtractionContext context
    )
    {
        var originResolver = context.OriginResolver;
        var getter = prop.GetMethod;

        if (getter is null)
            return null;

        var syntax = getter.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax();

        if (syntax is null)
            return null;

        var model = context.Compilation!.GetSemanticModel(syntax.SyntaxTree);
        var extractor = new IrStatementExtractor(model, context);

        IReadOnlyList<IrStatement>? body = syntax switch
        {
            AccessorDeclarationSyntax a => extractor
                .ExtractBody(a.Body, a.ExpressionBody, false)
                .Statements,
            ArrowExpressionClauseSyntax arrow => new[]
            {
                (IrStatement)
                    new IrReturnStatement(
                        new IrExpressionExtractor(model, context).Extract(arrow.Expression)
                    ),
            },
            _ => null,
        };

        var parameters = prop
            .Parameters.Select(p => new IrParameter(
                p.Name,
                IrTypeRefMapper.Map(p.Type, originResolver),
                IsConstant: p.HasConstant()
            ))
            .ToList();

        return new IrModuleFunction(
            Name: IrExtensionConventions.GetterName(prop, context.Target),
            Parameters: parameters,
            ReturnType: IrTypeRefMapper.Map(prop.Type, originResolver),
            Body: body,
            Semantics: GetterSemanticsOf(syntax),
            TypeParameters: null,
            Attributes: IrAttributeExtractor.Extract(prop)
        );
    }

    private static void ExtractFromExtensionBlock(
        SyntaxNode extensionBlock,
        IrExtractionContext context,
        List<IrModuleFunction> acc
    )
    {
        var paramListProp = extensionBlock.GetType().GetProperty("ParameterList");
        var membersProp = extensionBlock.GetType().GetProperty("Members");

        if (paramListProp?.GetValue(extensionBlock) is not ParameterListSyntax paramList)
            return;

        if (
            membersProp?.GetValue(extensionBlock) is not SyntaxList<MemberDeclarationSyntax> members
        )
            return;

        if (paramList.Parameters.Count == 0)
            return;

        var receiverSyntax = paramList.Parameters[0];
        var model = context.Compilation!.GetSemanticModel(extensionBlock.SyntaxTree);
        var receiverTypeSymbol = receiverSyntax.Type is null
            ? null
            : model.GetTypeInfo(receiverSyntax.Type).Type;

        if (receiverTypeSymbol is null)
            return;

        var receiver = new IrParameter(
            receiverSyntax.Identifier.ValueText,
            IrTypeRefMapper.Map(receiverTypeSymbol, context.OriginResolver)
        );

        foreach (var member in members)
        {
            switch (member)
            {
                case MethodDeclarationSyntax methodSyntax:
                    var methodSymbol = model.GetDeclaredSymbol(methodSyntax) as IMethodSymbol;
                    if (methodSymbol is null)
                        continue;
                    if (methodSymbol.DeclaredAccessibility != Accessibility.Public)
                        continue;

                    // Static extension members ignore the receiver entirely —
                    // emit them as plain module functions so call sites can
                    // dispatch via `Type.Member(args)` without a phantom
                    // first argument.
                    if (methodSymbol.IsStatic)
                    {
                        acc.Add(ConvertStaticExtensionMethod(methodSymbol, context));
                    }
                    else
                    {
                        acc.Add(ConvertExtensionMethod(methodSymbol, receiver, context));
                    }
                    break;

                case PropertyDeclarationSyntax propSyntax:
                    var propSymbol = model.GetDeclaredSymbol(propSyntax) as IPropertySymbol;
                    if (propSymbol is null)
                        continue;
                    if (propSymbol.DeclaredAccessibility != Accessibility.Public)
                        continue;

                    if (propSymbol.IsStatic)
                    {
                        var staticGetterFn = ConvertStaticExtensionProperty(
                            propSymbol,
                            propSyntax,
                            model,
                            context
                        );

                        if (staticGetterFn is not null)
                            acc.Add(staticGetterFn);

                        var staticSetterFn = ConvertStaticExtensionPropertySetter(
                            propSymbol,
                            propSyntax,
                            model,
                            context
                        );

                        if (staticSetterFn is not null)
                            acc.Add(staticSetterFn);

                        break;
                    }

                    var propFn = ConvertExtensionProperty(
                        propSymbol,
                        propSyntax,
                        receiver,
                        model,
                        context
                    );

                    if (propFn is not null)
                        acc.Add(propFn);

                    var setterFn = ConvertExtensionPropertySetter(
                        propSymbol,
                        propSyntax,
                        receiver,
                        model,
                        context
                    );

                    if (setterFn is not null)
                        acc.Add(setterFn);

                    break;

                case OperatorDeclarationSyntax
                or ConversionOperatorDeclarationSyntax:
                    if (ExtensionOperatorOf(member, model, context) is { } operatorFn)
                        acc.Add(operatorFn);

                    break;

                case IndexerDeclarationSyntax indexerSyntax:
                    var indexerSymbol = model.GetDeclaredSymbol(indexerSyntax) as IPropertySymbol;
                    if (indexerSymbol is null)
                        continue;
                    if (indexerSymbol.DeclaredAccessibility != Accessibility.Public)
                        continue;

                    ReportUnnamedSiblingIndexer(indexerSymbol, context);

                    var indexerGetter = ConvertExtensionIndexerGetter(
                        indexerSymbol,
                        indexerSyntax,
                        receiver,
                        model,
                        context
                    );
                    if (indexerGetter is not null)
                        acc.Add(indexerGetter);
                    var indexerSetter = ConvertExtensionIndexerSetter(
                        indexerSymbol,
                        indexerSyntax,
                        receiver,
                        model,
                        context
                    );
                    if (indexerSetter is not null)
                        acc.Add(indexerSetter);
                    break;
            }
        }
    }

    /// <summary>
    /// Reports <c>MS0001</c> at an extension indexer that shares its metadata
    /// name with another indexer of its extension class (<c>this[int]</c>
    /// beside <c>this[string]</c>) without a <c>[Name]</c>: the helpers of
    /// both would be one module function (<c>item$get</c>). A <c>[Name]</c> on
    /// each pins its suffix (<see cref="IrExtensionConventions.PinnedIndexerSuffix"/>).
    /// </summary>
    private static void ReportUnnamedSiblingIndexer(
        IPropertySymbol indexer,
        IrExtractionContext context
    )
    {
        if (
            !IrExtensionConventions.SiblingIndexersOf(indexer).Any()
            || IrExtensionConventions.PinnedIndexerSuffix(indexer, context.Target) is not null
        )
            return;

        ExtractionDiagnostics.Report(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Warning,
                DiagnosticCodes.UnsupportedFeature,
                $"The extension indexer '{indexer.ToDisplayString()}' shares its helper name "
                    + "with another indexer of "
                    + $"'{indexer.ContainingType.ContainingType.Name}': add a "
                    + "[Name(\"...\")] to each of them to name their functions (#523).",
                indexer.Locations.FirstOrDefault()
            )
        );
    }

    /// <summary>
    /// The attributes an extension indexer's helper carries: the indexer's,
    /// without the <c>[Name]</c> that only pins its suffix
    /// (<see cref="IrExtensionConventions.PinnedIndexerSuffix"/>), which the
    /// helper's name already holds.
    /// </summary>
    private static IReadOnlyList<IrAttribute>? IndexerHelperAttributes(
        IPropertySymbol indexer,
        IrExtractionContext context
    )
    {
        var attributes = IrAttributeExtractor.Extract(indexer);

        if (
            attributes is null
            || IrExtensionConventions.PinnedIndexerSuffix(indexer, context.Target) is null
        )
            return attributes;

        return attributes.Where(a => a.Name != IrAttribute.NameOverrideAttributeName).ToList();
    }

    /// <summary>
    /// Lowers the get accessor of a C# 14 extension indexer
    /// (<c>extension(Bag b) { public Item this[int i] { get => …; } }</c>)
    /// into <c>item$get(self, index)</c>. The helper's base name comes from
    /// the property symbol's <see cref="IPropertySymbol.Name"/>, which
    /// Roslyn already rewrites to the <c>[IndexerName]</c> override when
    /// present (default <c>"Item"</c>).
    /// </summary>
    private static IrModuleFunction? ConvertExtensionIndexerGetter(
        IPropertySymbol indexer,
        IndexerDeclarationSyntax syntax,
        IrParameter receiver,
        SemanticModel model,
        IrExtractionContext context
    )
    {
        var originResolver = context.OriginResolver;
        var getter = indexer.GetMethod;

        if (getter is null)
            return null;

        var accessor = GetAccessorOf(syntax.AccessorList);
        var body = ExtractGetterBody(syntax.ExpressionBody, accessor, model, context);

        if (body is null)
            return null;

        var parameters = new List<IrParameter> { receiver };
        parameters.AddRange(
            indexer.Parameters.Select(p => new IrParameter(
                p.Name,
                IrTypeRefMapper.Map(p.Type, originResolver),
                IsConstant: p.HasConstant()
            ))
        );

        return new IrModuleFunction(
            Name: IrExtensionConventions.GetterName(indexer, context.Target),
            Parameters: parameters,
            ReturnType: IrTypeRefMapper.Map(indexer.Type, originResolver),
            Body: body,
            Semantics: GetterSemanticsOf(accessor),
            TypeParameters: null,
            Attributes: IndexerHelperAttributes(indexer, context)
        );
    }

    /// <summary>
    /// Lowers the set accessor of a C# 14 extension indexer into
    /// <c>item$set(self, index, value)</c>. Returns <c>null</c> when the
    /// indexer is read-only or the setter has no body (no backing field to
    /// mutate in module form — same constraint that
    /// <see cref="ConvertExtensionPropertySetter"/> applies to extension
    /// properties).
    /// </summary>
    private static IrModuleFunction? ConvertExtensionIndexerSetter(
        IPropertySymbol indexer,
        IndexerDeclarationSyntax syntax,
        IrParameter receiver,
        SemanticModel model,
        IrExtractionContext context
    )
    {
        var originResolver = context.OriginResolver;

        if (indexer.SetMethod is null)
            return null;

        var setterSyntax = syntax.AccessorList?.Accessors.FirstOrDefault(a =>
            a.IsKind(Microsoft.CodeAnalysis.CSharp.SyntaxKind.SetAccessorDeclaration)
        );

        if (setterSyntax is null)
            return null;

        if (setterSyntax.Body is null && setterSyntax.ExpressionBody is null)
            return null;

        var extractor = new IrStatementExtractor(model, context);

        var body = extractor
            .ExtractBody(setterSyntax.Body, setterSyntax.ExpressionBody, isVoid: true)
            .Statements;

        var parameters = new List<IrParameter> { receiver };
        parameters.AddRange(
            indexer.Parameters.Select(p => new IrParameter(
                p.Name,
                IrTypeRefMapper.Map(p.Type, originResolver),
                IsConstant: p.HasConstant()
            ))
        );
        parameters.Add(new IrParameter("value", IrTypeRefMapper.Map(indexer.Type, originResolver)));

        return new IrModuleFunction(
            Name: IrExtensionConventions.SetterName(indexer, context.Target),
            Parameters: parameters,
            ReturnType: new IrPrimitiveTypeRef(IrPrimitive.Void),
            Body: body,
            Semantics: new IrMethodSemantics(IsExtension: true),
            TypeParameters: null,
            Attributes: IndexerHelperAttributes(indexer, context)
        );
    }

    private static IrModuleFunction ConvertExtensionMethod(
        IMethodSymbol method,
        IrParameter receiver,
        IrExtractionContext context
    )
    {
        var originResolver = context.OriginResolver;
        var localNames = LocalBindingDisambiguator.ForMember(method, context);

        var parameters = new List<IrParameter> { receiver };

        parameters.AddRange(
            method.Parameters.Select(p =>
                OutParameterFlow.Annotate(
                    new IrParameter(
                        localNames.NameOf(
                            p,
                            IrParameterNaming.IrNameOf(
                                p,
                                context.Compilation,
                                context.GroupingPolicy
                            )
                        ),
                        IrTypeRefMapper.Map(p.Type, originResolver),
                        HasDefaultValue: p.HasExplicitDefaultValue,
                        DefaultValue: ExtractDefaultValue(p, context),
                        IsParams: p.IsParams,
                        IsConstant: p.HasConstant()
                    ),
                    p,
                    originResolver
                )
            )
        );

        var hasYield = DetectYield(method);
        var returnType = hasYield
            ? IrTypeRefMapper.MapForGeneratorReturn(method.ReturnType, originResolver)
            : IrTypeRefMapper.Map(method.ReturnType, originResolver);

        var semantics = new IrMethodSemantics(
            IsAsync: hasYield ? false : method.IsAsync,
            IsGenerator: hasYield,
            IsExtension: true,
            IsOperator: false,
            OperatorKind: null
        );

        // A generic block (`extension<T>(T[] items)`) declares its type
        // parameters on the block, which the lifted function declares first.
        var typeParameters = IrTypeParameterExtractor.ExtractAll(
            [.. method.ContainingType.TypeParameters, .. method.TypeParameters],
            originResolver
        );

        var body = TryExtractBody(method, context, localNames);
        var claim = DispatchedMethodCalls.ClaimOf(method, context);

        return new IrModuleFunction(
            Name: method.Name,
            Parameters: parameters,
            ReturnType: returnType,
            Body: body,
            Semantics: semantics,
            TypeParameters: typeParameters,
            Attributes: IrAttributeExtractor.Extract(method)
        )
        {
            OverloadRef = claim?.Ref,
            OverloadName = claim?.Name,
            SignatureText = claim?.SignatureText,
            ReifiedTypeParameters = context.ReifiedTypeAnalysis.ReifiedParametersOf(method),
        };
    }

    private static IrModuleFunction? ConvertExtensionProperty(
        IPropertySymbol prop,
        PropertyDeclarationSyntax syntax,
        IrParameter receiver,
        SemanticModel model,
        IrExtractionContext context
    )
    {
        var originResolver = context.OriginResolver;

        var accessor = GetAccessorOf(syntax.AccessorList);
        var body = ExtractGetterBody(syntax.ExpressionBody, accessor, model, context);

        if (body is null)
            return null;

        return new IrModuleFunction(
            Name: IrExtensionConventions.GetterName(prop, context.Target),
            Parameters: [receiver],
            ReturnType: IrTypeRefMapper.Map(prop.Type, originResolver),
            Body: body,
            Semantics: GetterSemanticsOf(accessor),
            TypeParameters: null,
            Attributes: IrAttributeExtractor.Extract(prop)
        );
    }

    /// <summary>
    /// Emits the <c>$set</c> companion for a C# 14 extension-block property
    /// when the source declares a setter. The helper takes the receiver
    /// followed by the new value (the implicit C# <c>value</c> parameter)
    /// so call sites can rewrite <c>receiver.Prop = v</c> to
    /// <c>prop$set(receiver, v)</c>. Auto-properties (no body) are skipped
    /// because the receiver has no backing field to mutate in the
    /// transpiled module form.
    /// </summary>
    private static IrModuleFunction? ConvertExtensionPropertySetter(
        IPropertySymbol prop,
        PropertyDeclarationSyntax syntax,
        IrParameter receiver,
        SemanticModel model,
        IrExtractionContext context
    )
    {
        var originResolver = context.OriginResolver;

        if (prop.SetMethod is null)
            return null;

        var setterSyntax = syntax.AccessorList?.Accessors.FirstOrDefault(a =>
            a.IsKind(Microsoft.CodeAnalysis.CSharp.SyntaxKind.SetAccessorDeclaration)
        );

        if (setterSyntax is null)
            return null;

        // Skip auto-set without a body — there's no backing field to mutate.
        if (setterSyntax.Body is null && setterSyntax.ExpressionBody is null)
            return null;

        var extractor = new IrStatementExtractor(model, context);

        var body = extractor
            .ExtractBody(setterSyntax.Body, setterSyntax.ExpressionBody, isVoid: true)
            .Statements;

        var valueParameter = new IrParameter(
            "value",
            IrTypeRefMapper.Map(prop.Type, originResolver)
        );

        return new IrModuleFunction(
            Name: IrExtensionConventions.SetterName(prop, context.Target),
            Parameters: [receiver, valueParameter],
            ReturnType: new IrPrimitiveTypeRef(IrPrimitive.Void),
            Body: body,
            Semantics: new IrMethodSemantics(IsExtension: true),
            TypeParameters: null,
            Attributes: IrAttributeExtractor.Extract(prop)
        );
    }

    /// <summary>
    /// C# 14 extension blocks may declare <c>static</c> members that bypass
    /// the receiver entirely — factories (<c>public static T Create(…)</c>)
    /// and module-level helpers that read static state. They lower to plain
    /// module functions: no receiver in the parameter list, dispatched at
    /// call sites via <c>Type.Member(args)</c>.
    /// </summary>
    private static IrModuleFunction ConvertStaticExtensionMethod(
        IMethodSymbol method,
        IrExtractionContext context
    )
    {
        var originResolver = context.OriginResolver;
        var localNames = LocalBindingDisambiguator.ForMember(method, context);

        var parameters = method
            .Parameters.Select(p =>
                OutParameterFlow.Annotate(
                    new IrParameter(
                        localNames.NameOf(
                            p,
                            IrParameterNaming.IrNameOf(
                                p,
                                context.Compilation,
                                context.GroupingPolicy
                            )
                        ),
                        IrTypeRefMapper.Map(p.Type, originResolver),
                        HasDefaultValue: p.HasExplicitDefaultValue,
                        DefaultValue: ExtractDefaultValue(p, context),
                        IsParams: p.IsParams,
                        IsConstant: p.HasConstant()
                    ),
                    p,
                    originResolver
                )
            )
            .ToList();

        var hasYield = DetectYield(method);
        var returnType = hasYield
            ? IrTypeRefMapper.MapForGeneratorReturn(method.ReturnType, originResolver)
            : IrTypeRefMapper.Map(method.ReturnType, originResolver);

        var semantics = new IrMethodSemantics(
            IsAsync: hasYield ? false : method.IsAsync,
            IsGenerator: hasYield,
            IsExtension: true,
            IsOperator: false,
            OperatorKind: null
        );

        var typeParameters = IrTypeParameterExtractor.ExtractAll(
            method.TypeParameters,
            originResolver
        );

        var body = TryExtractBody(method, context, localNames);

        return new IrModuleFunction(
            Name: method.Name,
            Parameters: parameters,
            ReturnType: returnType,
            Body: body,
            Semantics: semantics,
            TypeParameters: typeParameters,
            Attributes: IrAttributeExtractor.Extract(method)
        );
    }

    /// <summary>
    /// The module function of an operator declared inside a C# 14
    /// <c>extension</c> block (#761): a static function the target names
    /// after its operator kind and its block's receiver, whose
    /// parameters are the operator's (the block's receiver is one of them
    /// already) and whose type parameters are the block's and the
    /// operator's. An operator <see cref="ExtensionOperators"/> does not lower
    /// reports <c>MS0001</c> here and at each application; an <c>[Ignore]</c>d
    /// one only at each application. A target that
    /// keeps user operators as the source wrote them
    /// (<see cref="IrExtractionContext.KeepsUserOperatorSourceForms"/>) gets
    /// no function.
    /// </summary>
    private static IrModuleFunction? ExtensionOperatorOf(
        MemberDeclarationSyntax syntax,
        SemanticModel model,
        IrExtractionContext context
    )
    {
        if (
            context.KeepsUserOperatorSourceForms
            || model.GetDeclaredSymbol(syntax) is not IMethodSymbol method
            || ExtensionOperators.ContainerOf(method) is not { } container
            || SymbolHelper.HasIgnore(method, context.Target)
        )
            return null;

        if (ExtensionOperators.UnsupportedReasonOf(method, container, context.Target) is { } reason)
        {
            ExtractionDiagnostics.Report(
                new MetanoDiagnostic(
                    MetanoDiagnosticSeverity.Warning,
                    DiagnosticCodes.UnsupportedFeature,
                    $"The extension operator '{method.Name}' of '{container.Name}' is not "
                        + $"emitted: {reason} (#761).",
                    method.Locations.FirstOrDefault()
                )
            );

            return null;
        }

        var function = ConvertStaticExtensionMethod(method, context);

        return function with
        {
            Semantics = function.Semantics with
            {
                IsOperator = true,
                OperatorKind = IrMethodExtractor.OperatorKindOf(method),
            },
            TypeParameters = IrTypeParameterExtractor.ExtractAll(
                [.. method.ContainingType.TypeParameters, .. method.TypeParameters],
                context.OriginResolver
            ),
            OperatorReceiver = IrTypeRefMapper.Map(
                ExtensionOperators.ReceiverOf(method),
                context.OriginResolver,
                context.Target
            ),
        };
    }

    /// <summary>
    /// Lowers a <c>static</c> property declared inside a C# 14
    /// <c>extension(R r)</c> block to a getter-shaped module function with
    /// no receiver parameter. Auto-property getters (no body) are skipped
    /// because the module form has no backing field to read from.
    /// </summary>
    private static IrModuleFunction? ConvertStaticExtensionProperty(
        IPropertySymbol prop,
        PropertyDeclarationSyntax syntax,
        SemanticModel model,
        IrExtractionContext context
    )
    {
        var originResolver = context.OriginResolver;
        var getter = GetAccessorOf(syntax.AccessorList);

        // An auto-property getter has no body: the module form has no
        // backing field to read from.
        if (syntax.ExpressionBody is null && getter is { Body: null, ExpressionBody: null })
            return null;

        var body = ExtractGetterBody(syntax.ExpressionBody, getter, model, context);

        if (body is null)
            return null;

        return new IrModuleFunction(
            Name: IrExtensionConventions.GetterName(prop, context.Target),
            Parameters: [],
            ReturnType: IrTypeRefMapper.Map(prop.Type, originResolver),
            Body: body,
            Semantics: GetterSemanticsOf(getter),
            TypeParameters: null,
            Attributes: IrAttributeExtractor.Extract(prop)
        );
    }

    /// <summary>
    /// Setter companion for a <c>static</c> extension-block property — emits
    /// <c>prop$set(value)</c> with no receiver. Auto-properties are skipped
    /// for the same reason as the instance counterpart: the module form has
    /// no backing storage to mutate.
    /// </summary>
    private static IrModuleFunction? ConvertStaticExtensionPropertySetter(
        IPropertySymbol prop,
        PropertyDeclarationSyntax syntax,
        SemanticModel model,
        IrExtractionContext context
    )
    {
        var originResolver = context.OriginResolver;

        if (prop.SetMethod is null)
            return null;

        var setterSyntax = syntax.AccessorList?.Accessors.FirstOrDefault(a =>
            a.IsKind(Microsoft.CodeAnalysis.CSharp.SyntaxKind.SetAccessorDeclaration)
        );

        if (setterSyntax is null)
            return null;

        if (setterSyntax.Body is null && setterSyntax.ExpressionBody is null)
            return null;

        var extractor = new IrStatementExtractor(model, context);

        var body = extractor
            .ExtractBody(setterSyntax.Body, setterSyntax.ExpressionBody, isVoid: true)
            .Statements;

        var valueParameter = new IrParameter(
            "value",
            IrTypeRefMapper.Map(prop.Type, originResolver)
        );

        return new IrModuleFunction(
            Name: IrExtensionConventions.SetterName(prop, context.Target),
            Parameters: [valueParameter],
            ReturnType: new IrPrimitiveTypeRef(IrPrimitive.Void),
            Body: body,
            Semantics: new IrMethodSemantics(IsExtension: true),
            TypeParameters: null,
            Attributes: IrAttributeExtractor.Extract(prop)
        );
    }

    private static IrModuleFunction ConvertMethod(IMethodSymbol method, IrExtractionContext context)
    {
        var originResolver = context.OriginResolver;
        var localNames = LocalBindingDisambiguator.ForMember(method, context);

        var parameters = method
            .Parameters.Select(p =>
                OutParameterFlow.Annotate(
                    new IrParameter(
                        localNames.NameOf(
                            p,
                            IrParameterNaming.IrNameOf(
                                p,
                                context.Compilation,
                                context.GroupingPolicy
                            )
                        ),
                        IrTypeRefMapper.Map(p.Type, originResolver),
                        HasDefaultValue: p.HasExplicitDefaultValue,
                        DefaultValue: ExtractDefaultValue(p, context),
                        IsParams: p.IsParams,
                        IsConstant: p.HasConstant()
                    ),
                    p,
                    originResolver
                )
            )
            .ToList();

        // `yield` in the body makes this a generator. Return type goes through
        // the generator-aware mapper (so `IEnumerable<T>` lowers to
        // `IrGeneratorTypeRef<T>`) and the async flag is forced off — the TS
        // backend doesn't represent async generators in this path.
        var hasYield = DetectYield(method);
        var returnType = hasYield
            ? IrTypeRefMapper.MapForGeneratorReturn(method.ReturnType, originResolver)
            : IrTypeRefMapper.Map(method.ReturnType, originResolver);

        var semantics = new IrMethodSemantics(
            IsAsync: hasYield ? false : method.IsAsync,
            IsGenerator: hasYield,
            IsExtension: method.IsExtensionMethod,
            IsOperator: false,
            OperatorKind: null
        );

        var typeParameters = IrTypeParameterExtractor.ExtractAll(
            method.TypeParameters,
            originResolver
        );

        var body = context.Compilation is { } compilation
            ? TryExtractBody(method, context, localNames)
            : null;
        var claim = DispatchedMethodCalls.ClaimOf(method, context);

        return new IrModuleFunction(
            Name: method.Name,
            Parameters: parameters,
            ReturnType: returnType,
            Body: body,
            Semantics: semantics,
            TypeParameters: typeParameters,
            Attributes: IrAttributeExtractor.Extract(method)
        )
        {
            OverloadRef = claim?.Ref,
            OverloadName = claim?.Name,
            SignatureText = claim?.SignatureText,
            ReifiedTypeParameters = context.ReifiedTypeAnalysis.ReifiedParametersOf(method),
            Visibility = IrVisibilityMapper.Map(method.DeclaredAccessibility),
        };
    }

    /// <summary>
    /// The semantics of a getter-shaped module function: a get accessor that
    /// yields is an iterator, so its function is a generator, of the property's
    /// declared type.
    /// </summary>
    private static IrMethodSemantics GetterSemanticsOf(SyntaxNode? getterSyntax) =>
        new(IsExtension: true, IsGenerator: IteratorFacts.HasYield(getterSyntax));

    private static bool DetectYield(IMethodSymbol method)
    {
        var syntax =
            method.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax()
            as MethodDeclarationSyntax;

        return IteratorFacts.HasYield(syntax);
    }

    private static IReadOnlyList<IrStatement>? TryExtractBody(
        IMethodSymbol method,
        IrExtractionContext context,
        LocalBindingNames? localNames
    )
    {
        var syntax =
            method.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax()
            as BaseMethodDeclarationSyntax;

        if (syntax is null || (syntax.Body is null && syntax.ExpressionBody is null))
            return null;

        var model = context.Compilation!.GetSemanticModel(syntax.SyntaxTree);
        var extractor = new IrStatementExtractor(model, context, inheritedLocalNames: localNames);

        return extractor
            .ExtractBody(syntax.Body, syntax.ExpressionBody, method.ReturnsVoid)
            .Statements;
    }

    /// <summary>
    /// Parses a parameter's default-value syntax into IR — mirrors the helper
    /// on <see cref="IrMethodExtractor"/> so module-function parameters keep
    /// their defaults on every target that renders them.
    /// </summary>
    private static IrExpression? ExtractDefaultValue(
        IParameterSymbol parameter,
        IrExtractionContext context
    )
    {
        if (!parameter.HasExplicitDefaultValue || context.Compilation is null)
            return null;

        var syntax =
            parameter.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() as ParameterSyntax;
        var defaultExpression = syntax?.Default?.Value;

        if (defaultExpression is null)
            return null;

        var model = context.Compilation.GetSemanticModel(syntax!.SyntaxTree);

        return new IrExpressionExtractor(model, context).Extract(defaultExpression);
    }

    private static AccessorDeclarationSyntax? GetAccessorOf(AccessorListSyntax? accessors) =>
        accessors?.Accessors.FirstOrDefault(a =>
            a.IsKind(Microsoft.CodeAnalysis.CSharp.SyntaxKind.GetAccessorDeclaration)
        );

    /// <summary>
    /// The body of a getter-shaped module function: the declaration's
    /// <c>=&gt; expr</c> arrow, else its get accessor's body; null when it
    /// has neither.
    /// </summary>
    private static IReadOnlyList<IrStatement>? ExtractGetterBody(
        ArrowExpressionClauseSyntax? arrow,
        AccessorDeclarationSyntax? getter,
        SemanticModel model,
        IrExtractionContext context
    )
    {
        var extractor = new IrStatementExtractor(model, context);

        return (arrow, getter) switch
        {
            ({ } expression, _) => extractor.ExtractBody(null, expression).Statements,
            (null, { } accessor) => extractor
                .ExtractBody(accessor.Body, accessor.ExpressionBody)
                .Statements,
            _ => null,
        };
    }
}
