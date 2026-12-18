using Metano.Annotations;
using Metano.Compiler.Analysis;
using Metano.Compiler.Diagnostics;
using Metano.Compiler.Extraction;
using Metano.Compiler.IR;
using Metano.Compiler.Mappings;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Metano.Compiler.Frontend.Roslyn;

/// <summary>
/// <c>MS0002</c> (#770, #784): a reference from emitted code to a type the
/// output never declares or imports, which would fail to resolve at compile or
/// run time:
/// <list type="bullet">
///   <item>under <c>[assembly: TranspileAssembly]</c>, a type of the same
///   assembly that is still not emitted after
///   <see cref="InternalTypeReachability"/> pulled in every reachable internal
///   type (a <c>file</c>-local type today);</item>
///   <item>in any mode, a non-public type of a referenced Metano package, reached
///   through <c>[InternalsVisibleTo]</c>: the package emits it but never
///   exports it, so a referencing package cannot import it.</item>
/// </list>
/// Fires only where emitted code actually names or references the unemitted
/// type (suppressing inferred locals, unannotated C# locals on TypeScript,
/// instance receivers like <c>x.V</c>, copy-constructor calls whose template
/// omits <c>$T</c>, reference/nullable sized arrays, and <c>null</c>-lowering
/// <c>default(T)</c>). <c>[Ignore]</c> keeps its own <c>MS0013</c>, and
/// <c>[External]</c> / <c>[JsCallable]</c> types are ambient by design.
/// </summary>
internal sealed class UnemittedTypeReferenceRule : ITranspiledReferenceRule
{
    private readonly Compilation _compilation;
    private readonly IAssemblySymbol _assembly;
    private readonly bool _assemblyWideTranspile;
    private readonly TargetLanguage _target;
    private readonly DeclarativeMappingRegistry _mappings;
    private readonly ReifiedTypeAnalysisResult _reifiedTypeAnalysis;
    private readonly IReadOnlySet<IrCollectionKind> _questionedCollectionClasses;
    private readonly List<MetanoDiagnostic> _diagnostics;

    /// <summary>
    /// Where a reference ends: <c>Lib.Codec</c> (the receiver of a static
    /// access) and its last name <c>Codec</c> are one reference, reported once.
    /// </summary>
    private readonly HashSet<(SyntaxTree?, int)> _reportedReferences = [];

    private readonly Dictionary<SyntaxTree, SemanticModel> _semanticModels = [];

    private UnemittedTypeReferenceRule(
        Compilation compilation,
        bool assemblyWideTranspile,
        TargetLanguage target,
        DeclarativeMappingRegistry mappings,
        ReifiedTypeAnalysisResult reifiedTypeAnalysis,
        IReadOnlySet<IrCollectionKind> questionedCollectionClasses,
        List<MetanoDiagnostic> diagnostics
    )
    {
        _compilation = compilation;
        _assembly = compilation.Assembly;
        _assemblyWideTranspile = assemblyWideTranspile;
        _target = target;
        _mappings = mappings;
        _reifiedTypeAnalysis = reifiedTypeAnalysis;
        _questionedCollectionClasses = questionedCollectionClasses;
        _diagnostics = diagnostics;
    }

    public void CheckType(INamedTypeSymbol type, Location location)
    {
        if (
            IsUnemitted(type.OriginalDefinition)
            && SpellsTheType(type, location)
            && _reportedReferences.Add((location.SourceTree, location.SourceSpan.End))
        )
            Report(type, location);
    }

    public void CheckInferredType(INamedTypeSymbol type, Location location) =>
        CheckType(type, location);

    public void CheckMember(ISymbol member, Location location) { }

    /// <summary>
    /// Whether the emitted output actually names or references the unemitted
    /// type at <paramref name="location"/>: a static type receiver, an
    /// emitted generic argument or descriptor, a cast/type test, a
    /// constructor call that prints the type, an unannotated-type declaration
    /// that prints its type (Dart locals, TS <c>let x: T;</c>, <c>null!</c>,
    /// nullable reassigned locals, closed numeric enum assertions, or empty /
    /// widened array literals), or a member signature. Suppresses positions
    /// where the type disappears from output (<c>x.V</c>, unannotated locals,
    /// <c>new List&lt;T&gt;(items)</c>, <c>new T[n]</c>, reference
    /// <c>default(T)</c>).
    /// </summary>
    private bool SpellsTheType(INamedTypeSymbol type, Location location)
    {
        if (location.SourceTree is not { } tree)
            return true;

        var node = tree.GetRoot().FindNode(location.SourceSpan, getInnermostNodeForTie: true);
        var semantic = SemanticModelOf(tree);

        return node switch
        {
            IdentifierNameSyntax { IsVar: true } varNode => VarEmitsType(varNode, semantic),
            NameSyntax name => NameEmitsType(name, type, semantic),
            ImplicitObjectCreationExpressionSyntax creation => ImplicitObjectCreationEmitsType(
                creation,
                type,
                semantic
            ),
            CollectionExpressionSyntax collection => CollectionExpressionEmitsType(
                collection,
                semantic
            ),
            ImplicitArrayCreationExpressionSyntax array => ImplicitArrayCreationEmitsType(
                array,
                semantic
            ),
            LiteralExpressionSyntax literal
                when literal.IsKind(SyntaxKind.DefaultLiteralExpression) =>
                DefaultLiteralNodeEmitsType(literal, semantic),
            InvocationExpressionSyntax invocation => InferredInvocationEmitsType(
                invocation,
                type,
                semantic
            ),
            ExpressionSyntax => false,
            _ => true,
        };
    }

    private SemanticModel SemanticModelOf(SyntaxTree tree)
    {
        if (!_semanticModels.TryGetValue(tree, out var model))
        {
            model = _compilation.GetSemanticModel(tree);
            _semanticModels[tree] = model;
        }

        return model;
    }

    private bool VarEmitsType(IdentifierNameSyntax varNode, SemanticModel semantic) =>
        varNode.Parent switch
        {
            VariableDeclarationSyntax declaration when declaration.Type == varNode =>
                VariableDeclarationEmitsType(declaration, isVar: true, semantic),
            DeclarationExpressionSyntax declarationExpression
                when declarationExpression.Type == varNode => DeclarationExpressionEmitsType(
                declarationExpression,
                isVar: true,
                semantic
            ),
            _ => false,
        };

    private bool NameEmitsType(NameSyntax name, INamedTypeSymbol type, SemanticModel semantic)
    {
        if (semantic.GetSymbolInfo(name).Symbol is not ITypeSymbol)
            return false;

        var rootType = UnwrapTypeSyntax(name, out var outermostTypeArg);

        return rootType.Parent switch
        {
            VariableDeclarationSyntax declaration when declaration.Type == rootType =>
                VariableDeclarationEmitsType(declaration, isVar: false, semantic),
            ForEachStatementSyntax foreachStatement when foreachStatement.Type == rootType =>
                _target is TargetLanguage.Dart,
            DeclarationExpressionSyntax declarationExpression
                when declarationExpression.Type == rootType => DeclarationExpressionEmitsType(
                declarationExpression,
                isVar: false,
                semantic
            ),
            DefaultExpressionSyntax defaultExpression when defaultExpression.Type == rootType =>
                DefaultExpressionEmitsType(defaultExpression, semantic),
            ArrayCreationExpressionSyntax arrayCreation when arrayCreation.Type == rootType =>
                ArrayCreationEmitsType(arrayCreation, semantic),
            ObjectCreationExpressionSyntax objectCreation when objectCreation.Type == rootType =>
                ObjectCreationEmitsType(objectCreation, outermostTypeArg, semantic),
            InvocationExpressionSyntax invocation
                when outermostTypeArg is { GenericName: var methodSyntax, Index: var argIndex }
                    && invocation.Expression == methodSyntax => InvocationTypeArgumentEmitsType(
                invocation,
                methodSyntax,
                argIndex,
                semantic
            ),
            MemberAccessExpressionSyntax access
                when outermostTypeArg is { GenericName: var methodSyntax, Index: var argIndex }
                    && access.Name == methodSyntax
                    && access.Parent is InvocationExpressionSyntax invocation
                    && invocation.Expression == access => InvocationTypeArgumentEmitsType(
                invocation,
                methodSyntax,
                argIndex,
                semantic
            ),
            MemberAccessExpressionSyntax access
                when outermostTypeArg is { Index: var typeArgIndex }
                    && StaticContainerAccessOf(access, rootType) is { } staticAccess =>
                StaticMemberContainerTypeArgumentsEmitType(
                    staticAccess,
                    type,
                    new HashSet<int> { typeArgIndex },
                    semantic
                ),
            MemberAccessExpressionSyntax access
                when outermostTypeArg is null
                    && StaticContainerAccessOf(access, rootType) is { } staticAccess
                    && semantic.GetSymbolInfo(rootType).Symbol is INamedTypeSymbol containerType
                    && !SymbolEqualityComparer.Default.Equals(
                        containerType.OriginalDefinition,
                        type.OriginalDefinition
                    ) => rootType
                is GenericNameSyntax
                    or QualifiedNameSyntax { Right: GenericNameSyntax }
                ? false
                : StaticMemberContainerTypeArgumentsEmitType(
                    staticAccess,
                    type,
                    TypeArgumentIndicesMatching(containerType.TypeArguments, type),
                    semantic
                ),
            _ => true,
        };
    }

    private bool VariableDeclarationEmitsType(
        VariableDeclarationSyntax declaration,
        bool isVar,
        SemanticModel semantic
    )
    {
        if (
            declaration.Parent
            is not (LocalDeclarationStatementSyntax or ForStatementSyntax or UsingStatementSyntax)
        )
            return true;

        return declaration.Variables.Any(variable =>
            DeclaratorEmitsType(declaration, variable, isVar, semantic)
        );
    }

    private bool DeclaratorEmitsType(
        VariableDeclarationSyntax declaration,
        VariableDeclaratorSyntax variable,
        bool isVar,
        SemanticModel semantic
    )
    {
        if (_target is TargetLanguage.Dart)
            return !isVar;

        var localType = (semantic.GetDeclaredSymbol(variable) as ILocalSymbol)?.Type
            ?? semantic.GetTypeInfo(declaration.Type).Type;

        if (isVar)
        {
            if (variable.Initializer is null || localType is null)
                return false;

            return IsClosedNumericEnum(localType)
                || MaybeNullLocalAssignments.AnyAfterDeclaration(semantic, declaration, variable);
        }

        if (variable.Initializer is null)
            return true;

        var init = UnwrapParentheses(variable.Initializer.Value);

        if (localType is not null && IsClosedNumericEnum(localType))
            return true;

        if (
            localType is not null
            && IsNullableType(localType)
            && (
                IsNullOrNullDefault(init, localType, semantic)
                || (
                    !IsUsingDeclaration(declaration)
                    && IsReassignedLocal(semantic, declaration, variable)
                )
            )
        )
            return true;

        if (
            init is PostfixUnaryExpressionSyntax suppressed
            && suppressed.IsKind(SyntaxKind.SuppressNullableWarningExpression)
            && localType is not null
            && IsNullOrNullDefault(UnwrapParentheses(suppressed.Operand), localType, semantic)
        )
            return true;

        if (localType is not null && DefaultLiteralEmitsType(init, localType))
            return true;

        return LocalInitializerCollectionEmitsType(init, localType, semantic);
    }

    private bool LocalInitializerCollectionEmitsType(
        ExpressionSyntax init,
        ITypeSymbol? localType,
        SemanticModel semantic
    )
    {
        if (init is CollectionExpressionSyntax collection && localType is IArrayTypeSymbol)
        {
            return semantic.GetOperation(collection) is ICollectionExpressionOperation collOp
                && IrExpressionExtractor.TryDeclaredElementType(
                    semantic,
                    NumericLoweringRules.For(_target),
                    collection,
                    collOp.Type,
                    collOp.Elements
                )
                    is not null;
        }

        if (
            init
                is ImplicitArrayCreationExpressionSyntax
                    or ArrayCreationExpressionSyntax { Initializer: not null }
            && localType is IArrayTypeSymbol
        )
        {
            return semantic.GetOperation(init) is IArrayCreationOperation arrayOp
                && IrExpressionExtractor.TryDeclaredElementType(
                    semantic,
                    NumericLoweringRules.For(_target),
                    init,
                    arrayOp.Type,
                    arrayOp.Initializer?.ElementValues ?? []
                )
                    is not null;
        }

        return false;
    }

    private bool CollectionExpressionEmitsType(
        CollectionExpressionSyntax collection,
        SemanticModel semantic
    )
    {
        var targetType = (semantic.GetOperation(collection) as ICollectionExpressionOperation)?.Type
            ?? semantic.GetTypeInfo(collection).ConvertedType;

        if (
            targetType is INamedTypeSymbol named
            && CollectionKindResolver.KindOf(named) is { } kind
        )
        {
            var builtKind = IrCollectionKinds.BuiltImmutableKind(kind);

            if (_target is TargetLanguage.Dart)
            {
                return (IrCollectionKinds.IsSet(builtKind) || IrCollectionKinds.IsKeyed(builtKind))
                    && !IsDirectInitializerOfExplicitLocal(collection, out _, out _);
            }

            if (
                builtKind
                    is IrCollectionKind.List
                        or IrCollectionKind.IList
                        or IrCollectionKind.ICollection
                        or IrCollectionKind.IReadOnlyList
                        or IrCollectionKind.IReadOnlyCollection
                        or IrCollectionKind.ImmutableList
                        or IrCollectionKind.ImmutableArray
                || IrCollectionKinds.IsSet(builtKind)
                || builtKind == IrCollectionKind.ImmutableDictionary
            )
                return true;

            if (IrCollectionKinds.IsKeyed(builtKind))
                return collection.Elements.Count == 0
                    || _questionedCollectionClasses.Contains(builtKind);

            if (_questionedCollectionClasses.Contains(builtKind))
                return true;
        }

        if (
            _target is TargetLanguage.Dart
            || (
                targetType is IArrayTypeSymbol
                && IsInitializerOfExplicitArrayLocal(collection, semantic)
            )
        )
            return false;

        return semantic.GetOperation(collection) is ICollectionExpressionOperation collOp
            && IrExpressionExtractor.TryDeclaredElementType(
                semantic,
                NumericLoweringRules.For(_target),
                collection,
                collOp.Type,
                collOp.Elements
            )
                is not null;
    }

    private bool ImplicitArrayCreationEmitsType(
        ImplicitArrayCreationExpressionSyntax array,
        SemanticModel semantic
    )
    {
        if (_target is TargetLanguage.Dart || IsInitializerOfExplicitArrayLocal(array, semantic))
            return false;

        return semantic.GetOperation(array) is IArrayCreationOperation arrayOp
            && IrExpressionExtractor.TryDeclaredElementType(
                semantic,
                NumericLoweringRules.For(_target),
                array,
                arrayOp.Type,
                arrayOp.Initializer?.ElementValues ?? []
            )
                is not null;
    }

    private bool DefaultLiteralNodeEmitsType(
        LiteralExpressionSyntax literal,
        SemanticModel semantic
    )
    {
        if (IsDirectInitializerOfExplicitLocal(literal, out _, out _))
            return false;

        var type = semantic.GetTypeInfo(literal).Type
            ?? semantic.GetTypeInfo(literal).ConvertedType;

        return type is not null && DefaultValueEmitsType(type);
    }

    private bool DeclarationExpressionEmitsType(
        DeclarationExpressionSyntax declarationExpression,
        bool isVar,
        SemanticModel semantic
    )
    {
        if (declarationExpression.Designation is ParenthesizedVariableDesignationSyntax)
            return false;

        if (declarationExpression.Parent is not ArgumentSyntax argument)
            return !isVar;

        if (argument.Parent is TupleExpressionSyntax)
            return false;

        if (!argument.RefKindKeyword.IsKind(SyntaxKind.OutKeyword))
            return !isVar;

        if (_target is TargetLanguage.Dart)
            return true;

        return !IsBoundAheadOutArgument(argument, semantic);
    }

    private bool DefaultExpressionEmitsType(
        DefaultExpressionSyntax defaultExpression,
        SemanticModel semantic
    )
    {
        var type = semantic.GetTypeInfo(defaultExpression).Type;

        return type is not null && DefaultValueEmitsType(type);
    }

    private bool DefaultLiteralEmitsType(ExpressionSyntax init, ITypeSymbol localType) =>
        init.IsKind(SyntaxKind.DefaultLiteralExpression) && DefaultValueEmitsType(localType);

    private bool DefaultValueEmitsType(ITypeSymbol type)
    {
        if (
            type.IsReferenceType
            || type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T
        )
            return false;

        if (type.IsTupleType)
            return _target is TargetLanguage.TypeScript;

        if (type.TypeKind is TypeKind.Enum)
        {
            return SymbolHelper.HasStringEnum(type) || _target is TargetLanguage.Dart
                ? DefaultValueLiterals.FindEnumMember((INamedTypeSymbol)type, 0) is not null
                : true;
        }

        if (type is INamedTypeSymbol structType && type.IsValueType)
        {
            return IrTypeRefMapper.IsDefaultConstructible(structType, _target)
                || (
                    _target is not TargetLanguage.Dart
                    && IrTypeRefMapper.HasZeroValueFactory(structType, _target)
                );
        }

        return false;
    }

    private bool ArrayCreationEmitsType(
        ArrayCreationExpressionSyntax arrayCreation,
        SemanticModel semantic
    )
    {
        if (arrayCreation.Initializer is not null)
        {
            if (_target is TargetLanguage.Dart)
                return false;

            return semantic.GetOperation(arrayCreation) is not IArrayCreationOperation operation
                || IrExpressionExtractor.TryDeclaredElementType(
                    semantic,
                    NumericLoweringRules.For(_target),
                    arrayCreation,
                    operation.Type,
                    operation.Initializer?.ElementValues ?? []
                )
                    is not null;
        }

        if (
            arrayCreation.Type.RankSpecifiers is not [{ Sizes.Count: 1 }]
            || semantic.GetTypeInfo(arrayCreation).Type
                is not IArrayTypeSymbol { Rank: 1 } arrayType
        )
            return false;

        var elementType = arrayType.ElementType;

        if (
            elementType.IsReferenceType
            || elementType.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T
        )
            return false;

        if (elementType.TypeKind is TypeKind.Enum)
        {
            return !SymbolHelper.HasStringEnum(elementType)
                || DefaultValueLiterals.FindEnumMember((INamedTypeSymbol)elementType, 0)
                    is not null;
        }

        return elementType.IsTupleType;
    }

    private bool ImplicitObjectCreationEmitsType(
        ImplicitObjectCreationExpressionSyntax creation,
        INamedTypeSymbol type,
        SemanticModel semantic
    )
    {
        if (semantic.GetTypeInfo(creation).Type is not INamedTypeSymbol constructed)
            return true;

        var ctor = semantic.GetSymbolInfo(creation).Symbol as IMethodSymbol;

        if (
            SymbolEqualityComparer.Default.Equals(
                constructed.OriginalDefinition,
                type.OriginalDefinition
            )
        )
            return DirectConstructionEmitsType(constructed, ctor);

        var matchingIndices = MatchingTypeArgumentIndicesOf(constructed, type);

        if (matchingIndices.Count == 0)
            return false;

        return matchingIndices.Any(index =>
            ConstructedTypeArgumentEmitsType(creation, constructed, ctor, index)
        );
    }

    private bool ObjectCreationEmitsType(
        ObjectCreationExpressionSyntax objectCreation,
        TypeArgumentTarget? typeArgument,
        SemanticModel semantic
    )
    {
        var constructed = semantic.GetTypeInfo(objectCreation).Type as INamedTypeSymbol;
        var ctor = semantic.GetSymbolInfo(objectCreation).Symbol as IMethodSymbol;

        if (typeArgument is null)
            return constructed is null || DirectConstructionEmitsType(constructed, ctor);

        if (constructed is null)
            return true;

        return ConstructedTypeArgumentEmitsType(
            objectCreation,
            constructed,
            ctor,
            typeArgument.Index
        );
    }

    private bool DirectConstructionEmitsType(INamedTypeSymbol constructed, IMethodSymbol? ctor)
    {
        if (_target is TargetLanguage.Dart)
            return constructed is not { TypeKind: TypeKind.Delegate };

        return !IsNonNamedConstruction(constructed, ctor);
    }

    private bool ConstructedTypeArgumentEmitsType(
        BaseObjectCreationExpressionSyntax creation,
        INamedTypeSymbol constructed,
        IMethodSymbol? ctor,
        int typeArgumentIndex
    )
    {
        if (_target is TargetLanguage.Dart)
            return true;

        if (
            creation.Initializer is { } initializer
            && CollectionInitializerUsesFactory(initializer, constructed, ctor)
        )
            return true;

        var argCount = creation.ArgumentList?.Arguments.Count ?? 0;

        if (ctor is not null && _mappings.TryFindJsConstruction(ctor, argCount, out var mapping))
        {
            if (
                TemplatePlaceholders
                    .TypeArgumentIndicesIn(mapping.JsTemplate!)
                    .Contains(typeArgumentIndex)
            )
                return true;

            return CollectionKindResolver.KindOf(constructed) is { } collectionKind
                && _questionedCollectionClasses.Contains(collectionKind);
        }

        if (IsNonNamedConstruction(constructed, ctor))
            return false;

        if (ctor is not null && IrConstructorExtractor.HasObjectArgsSurface(ctor))
            return true;

        if (
            CollectionKindResolver.KindOf(constructed)
            is IrCollectionKind.HashSet
                or IrCollectionKind.Dictionary
                or IrCollectionKind.SortedSet
                or IrCollectionKind.SortedDictionary
                or IrCollectionKind.SortedList
                or IrCollectionKind.ConcurrentDictionary
                or IrCollectionKind.ImmutableHashSet
                or IrCollectionKind.ImmutableDictionary
        )
            return true;

        return argCount == 0
            || IrConstructorExtractor.IsDispatchedSet(constructed)
            || (ctor is not null && ReifiedSymbols.HasUnreferencedConstructorTypeParameter(ctor))
            || GenericContainers.ContainerArityOf(constructed) > 0
            || _reifiedTypeAnalysis.ReifiedParametersOf(constructed.OriginalDefinition).Count > 0;
    }

    private bool InvocationTypeArgumentEmitsType(
        InvocationExpressionSyntax invocation,
        GenericNameSyntax methodSyntax,
        int typeArgumentIndex,
        SemanticModel semantic
    )
    {
        if (_target is TargetLanguage.Dart)
            return true;

        var method =
            semantic.GetSymbolInfo(invocation).Symbol as IMethodSymbol
            ?? semantic.GetSymbolInfo(methodSyntax).Symbol as IMethodSymbol;

        if (method is null)
            return true;

        if (InteropMethods.KindOf(method) == InteropMethodKind.UnsafeCast)
            return true;

        var originalMethod = method.OriginalDefinition;

        if (
            typeArgumentIndex < originalMethod.TypeParameters.Length
            && _reifiedTypeAnalysis
                .ReifiedParametersOf(originalMethod)
                .Any(parameter =>
                    parameter.Name == originalMethod.TypeParameters[typeArgumentIndex].Name
                )
        )
            return true;

        if (method.GetEmitTemplate() is { } emitTemplate)
            return TemplatePlaceholders
                .TypeArgumentIndicesIn(emitTemplate)
                .Contains(typeArgumentIndex);

        var argCount = invocation.ArgumentList.Arguments.Count;
        var mappedEntries = _mappings.FindJsMethodMappings(method, argCount);

        if (mappedEntries.Count > 0)
        {
            var embedsTypeArg = mappedEntries.Any(entry =>
                entry.HasTemplate
                && TemplatePlaceholders
                    .TypeArgumentIndicesIn(entry.JsTemplate!)
                    .Contains(typeArgumentIndex)
            );

            if (embedsTypeArg)
                return true;

            return ReturnTypeIsQuestionedCollection(method.ReturnType);
        }

        if (IrLinqMapping.TryResolve(method, out var linqOp))
        {
            return method.Name is "OfType" or "Cast"
                || ReturnTypeIsQuestionedCollection(method.ReturnType)
                || LinqOperatorEmitsDefaultValue(linqOp, method, invocation, semantic);
        }

        if (method.ContainingType.GetStableFullName() == "System.Linq.Enumerable")
            return method.Name is "OfType" or "Cast";

        var isForeignOrExternal =
            !SymbolHelper.IsTranspilable(method.ContainingType, _assemblyWideTranspile, _assembly)
            || method.ContainingType.IsAmbient()
            || SymbolHelper.HasIgnore(method.ContainingType, _target);

        if (isForeignOrExternal)
            return false;

        return !PassesNullToNonNullableTypeArgument(invocation, method, semantic);
    }

    private bool InferredInvocationEmitsType(
        InvocationExpressionSyntax invocation,
        INamedTypeSymbol type,
        SemanticModel semantic
    )
    {
        if (_target is TargetLanguage.Dart)
            return false;

        if (semantic.GetSymbolInfo(invocation).Symbol is not IMethodSymbol method)
            return false;

        if (
            _reifiedTypeAnalysis.ReifiedTypeArgumentSymbolsForCall(method) is { } reifiedArgs
            && reifiedArgs.Any(arg => ContainsType(arg, type))
        )
            return true;

        var matchingIndices = TypeArgumentIndicesMatching(method.TypeArguments, type);

        if (
            method.GetEmitTemplate() is { } emitTemplate
            && TemplatePlaceholders
                .TypeArgumentIndicesIn(emitTemplate)
                .Any(matchingIndices.Contains)
        )
            return true;

        var argCount = invocation.ArgumentList.Arguments.Count;
        var mappedEntries = _mappings.FindJsMethodMappings(method, argCount);

        if (mappedEntries.Count > 0)
        {
            var embedsTypeArg = mappedEntries.Any(entry =>
                entry.HasTemplate
                && TemplatePlaceholders
                    .TypeArgumentIndicesIn(entry.JsTemplate!)
                    .Any(matchingIndices.Contains)
            );

            if (embedsTypeArg)
                return true;

            return ReturnTypeIsQuestionedCollection(method.ReturnType);
        }

        if (IrLinqMapping.TryResolve(method, out var linqOp))
        {
            return ReturnTypeIsQuestionedCollection(method.ReturnType)
                || LinqOperatorEmitsDefaultValue(linqOp, method, invocation, semantic, type);
        }

        return false;
    }

    private bool StaticMemberContainerTypeArgumentsEmitType(
        MemberAccessExpressionSyntax access,
        INamedTypeSymbol type,
        IReadOnlySet<int> typeArgIndices,
        SemanticModel semantic
    )
    {
        if (_target is TargetLanguage.Dart)
            return false;

        var symbol = semantic.GetSymbolInfo(access).Symbol;

        if (symbol is IMethodSymbol staticMethod)
        {
            if (
                _reifiedTypeAnalysis.ReifiedTypeArgumentSymbolsForCall(staticMethod)
                    is { } reifiedArgs
                && reifiedArgs.Any(arg => ContainsType(arg, type))
            )
                return true;

            if (
                staticMethod.GetEmitTemplate() is { } emitTemplate
                && TemplatePlaceholders
                    .TypeArgumentIndicesIn(emitTemplate)
                    .Any(typeArgIndices.Contains)
            )
                return true;

            var argCount = access.Parent is InvocationExpressionSyntax invocation
                ? invocation.ArgumentList.Arguments.Count
                : 0;

            return _mappings
                .FindJsMethodMappings(staticMethod, argCount)
                .Any(entry =>
                    entry.HasTemplate
                    && TemplatePlaceholders
                        .TypeArgumentIndicesIn(entry.JsTemplate!)
                        .Any(typeArgIndices.Contains)
                );
        }

        if (symbol is IFieldSymbol field)
        {
            if (
                field.IsStatic
                && field.Name == "Empty"
                && CollectionKindResolver.KindOf(field.ContainingType) is { } kind
                && IrCollectionKinds.IsImmutable(kind)
            )
                return true;

            if (
                field.GetEmitTemplate() is { } fieldTemplate
                && TemplatePlaceholders
                    .TypeArgumentIndicesIn(fieldTemplate)
                    .Any(typeArgIndices.Contains)
            )
                return true;

            return _mappings.TryGetPropertyByFullName(
                    field.ContainingType.GetStableFullName(),
                    field.Name,
                    out var fieldMapping
                )
                && fieldMapping.HasTemplate
                && fieldMapping.HasJsMapping
                && TemplatePlaceholders
                    .TypeArgumentIndicesIn(fieldMapping.JsTemplate!)
                    .Any(typeArgIndices.Contains);
        }

        if (symbol is IPropertySymbol property)
        {
            var emitTemplate = property.GetEmitTemplate() ?? property.GetMethod?.GetEmitTemplate();

            if (
                emitTemplate is not null
                && TemplatePlaceholders
                    .TypeArgumentIndicesIn(emitTemplate)
                    .Any(typeArgIndices.Contains)
            )
                return true;

            return _mappings.TryGetPropertyByFullName(
                    property.ContainingType.GetStableFullName(),
                    property.Name,
                    out var propMapping
                )
                && propMapping.HasTemplate
                && propMapping.HasJsMapping
                && TemplatePlaceholders
                    .TypeArgumentIndicesIn(propMapping.JsTemplate!)
                    .Any(typeArgIndices.Contains);
        }

        return false;
    }

    private bool LinqOperatorEmitsDefaultValue(
        IrLinqOperator linqOp,
        IMethodSymbol method,
        InvocationExpressionSyntax invocation,
        SemanticModel semantic,
        INamedTypeSymbol? targetType = null
    )
    {
        if (
            linqOp
                is not (
                    IrLinqOperator.FirstOrDefault
                    or IrLinqOperator.LastOrDefault
                    or IrLinqOperator.SingleOrDefault
                    or IrLinqOperator.ElementAtOrDefault
                    or IrLinqOperator.DefaultIfEmpty
                )
            || method.TypeArguments.Length == 0
        )
            return false;

        var elementType = method.TypeArguments[0];

        if (targetType is not null && !ContainsType(elementType, targetType))
            return false;

        return !HasExplicitNonDefaultFallback(invocation, semantic)
            && DefaultValueEmitsType(elementType);
    }

    private bool ReturnTypeIsQuestionedCollection(ITypeSymbol returnType) =>
        returnType is INamedTypeSymbol named
        && CollectionKindResolver.KindOf(named) is { } kind
        && _questionedCollectionClasses.Contains(IrCollectionKinds.BuiltImmutableKind(kind));

    private bool IsUnemitted(INamedTypeSymbol type)
    {
        var isUserType =
            type is { IsImplicitlyDeclared: false, IsAnonymousType: false }
            && !string.IsNullOrEmpty(type.Name)
            && !SymbolHelper.HasIgnore(type, _target)
            && !type.IsAmbient()
            && !SymbolHelper.HasJsCallable(type);

        if (!isUserType)
            return false;

        return SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, _assembly)
            ? IsUnemittedOwnType(type)
            : IsUnexportedPackageType(type);
    }

    private bool IsUnemittedOwnType(INamedTypeSymbol type) =>
        _assemblyWideTranspile
        && type.Locations.Any(location => location.IsInSource)
        && !SymbolHelper.IsTranspilable(type, assemblyWideTranspile: true, _assembly);

    private void Report(INamedTypeSymbol type, Location location) =>
        _diagnostics.Add(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Warning,
                DiagnosticCodes.UnresolvedType,
                $"Transpiled code references '{type.Name}', which the output never declares "
                    + "or imports (a file-local type, or an internal type of another package). "
                    + "Make the type transpilable and public, or remove the reference.",
                location
            )
        );

    public static UnemittedTypeReferenceRule For(
        Compilation compilation,
        bool assemblyWideTranspile,
        TargetLanguage target,
        DeclarativeMappingRegistry mappings,
        ReifiedTypeAnalysisResult reifiedTypeAnalysis,
        IReadOnlyList<IrRuntimeQuestion> runtimeQuestions,
        List<MetanoDiagnostic> diagnostics
    )
    {
        var questionedNames = runtimeQuestions
            .Where(question =>
                question.Kind
                    is IrRuntimeQuestionKind.Test
                        or IrRuntimeQuestionKind.As
                        or IrRuntimeQuestionKind.GetType
                        or IrRuntimeQuestionKind.TypeOf
            )
            .Select(question => question.Type.CollectionDefinitionName)
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);

        return new(
            compilation,
            assemblyWideTranspile,
            target,
            mappings,
            reifiedTypeAnalysis,
            IrCollectionKinds.QuestionedClassesOf(questionedNames),
            diagnostics
        );
    }

    private static TypeSyntax UnwrapTypeSyntax(
        NameSyntax name,
        out TypeArgumentTarget? outermostTypeArg
    )
    {
        TypeSyntax current = name;
        outermostTypeArg = null;

        while (true)
        {
            switch (current.Parent)
            {
                case QualifiedNameSyntax qualified:
                    current = qualified;
                    continue;
                case AliasQualifiedNameSyntax alias when alias.Name == current:
                    current = alias;
                    continue;
                case NullableTypeSyntax nullable:
                    current = nullable;
                    continue;
                case ArrayTypeSyntax array:
                    current = array;
                    continue;
                case PointerTypeSyntax pointer:
                    current = pointer;
                    continue;
                case TupleTypeSyntax tuple:
                    current = tuple;
                    continue;
                case TupleElementSyntax element when element.Parent is TupleTypeSyntax tuple:
                    current = tuple;
                    continue;
                case TypeArgumentListSyntax typeArgs
                    when typeArgs.Parent is GenericNameSyntax genericName:
                    outermostTypeArg = new(genericName, typeArgs.Arguments.IndexOf(current));
                    current = genericName;
                    continue;
                default:
                    return current;
            }
        }
    }

    private static ExpressionSyntax UnwrapParentheses(ExpressionSyntax expression)
    {
        var current = expression;

        while (current is ParenthesizedExpressionSyntax parenthesized)
            current = parenthesized.Expression;

        return current;
    }

    private static bool IsNullableType(ITypeSymbol type) =>
        type.NullableAnnotation == NullableAnnotation.Annotated
        || type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;

    private static bool IsNullOrNullDefault(
        ExpressionSyntax expression,
        ITypeSymbol localType,
        SemanticModel semantic
    )
    {
        if (expression.IsKind(SyntaxKind.NullLiteralExpression))
            return true;

        if (
            expression.IsKind(SyntaxKind.DefaultLiteralExpression)
            && (
                localType.IsReferenceType
                || localType.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T
            )
        )
            return true;

        if (
            expression is DefaultExpressionSyntax defaultExpr
            && semantic.GetTypeInfo(defaultExpr).Type is { } targetType
            && (
                targetType.IsReferenceType
                || targetType.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T
            )
        )
            return true;

        return false;
    }

    private static bool IsClosedNumericEnum(ITypeSymbol type)
    {
        var underlying =
            type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T
            && type is INamedTypeSymbol { TypeArguments: [var inner] }
                ? inner
                : type;

        return underlying.TypeKind is TypeKind.Enum
            && !SymbolHelper.HasStringEnum(underlying)
            && !SymbolHelper.HasFlags(underlying);
    }

    private static bool IsUsingDeclaration(VariableDeclarationSyntax declaration) =>
        declaration.Parent is UsingStatementSyntax
        || (
            declaration.Parent is LocalDeclarationStatementSyntax local
            && !local.UsingKeyword.IsKind(SyntaxKind.None)
        );

    private static bool IsReassignedLocal(
        SemanticModel semantic,
        VariableDeclarationSyntax declaration,
        VariableDeclaratorSyntax variable
    )
    {
        if (semantic.GetDeclaredSymbol(variable) is not ILocalSymbol local)
            return false;

        var scope = declaration.Parent is ForStatementSyntax or UsingStatementSyntax
            ? declaration.Parent
            : declaration.Parent?.Parent ?? declaration;

        foreach (var descendant in scope.DescendantNodes())
        {
            switch (descendant)
            {
                case AssignmentExpressionSyntax assignment
                    when WritesLocalSymbol(semantic, assignment.Left, local):
                    return true;
                case PrefixUnaryExpressionSyntax prefix
                    when prefix.Kind()
                        is SyntaxKind.PreIncrementExpression
                            or SyntaxKind.PreDecrementExpression
                        && SymbolEqualityComparer.Default.Equals(
                            semantic.GetSymbolInfo(prefix.Operand).Symbol,
                            local
                        ):
                    return true;
                case PostfixUnaryExpressionSyntax postfix
                    when postfix.Kind()
                        is SyntaxKind.PostIncrementExpression
                            or SyntaxKind.PostDecrementExpression
                        && SymbolEqualityComparer.Default.Equals(
                            semantic.GetSymbolInfo(postfix.Operand).Symbol,
                            local
                        ):
                    return true;
                case ArgumentSyntax argument
                    when argument.RefKindKeyword.Kind()
                        is SyntaxKind.OutKeyword
                            or SyntaxKind.RefKeyword
                        && SymbolEqualityComparer.Default.Equals(
                            semantic.GetSymbolInfo(argument.Expression).Symbol,
                            local
                        ):
                    return true;
            }
        }

        return false;
    }

    private static IReadOnlyList<int> MatchingTypeArgumentIndicesOf(
        INamedTypeSymbol constructed,
        INamedTypeSymbol targetType
    )
    {
        List<int> indices = [];

        for (var i = 0; i < constructed.TypeArguments.Length; i++)
        {
            if (ContainsType(constructed.TypeArguments[i], targetType))
                indices.Add(i);
        }

        return indices;
    }

    private static bool ContainsType(ITypeSymbol candidate, INamedTypeSymbol targetType) =>
        candidate switch
        {
            IArrayTypeSymbol array => ContainsType(array.ElementType, targetType),
            INamedTypeSymbol named => SymbolEqualityComparer.Default.Equals(
                named.OriginalDefinition,
                targetType.OriginalDefinition
            ) || named.TypeArguments.Any(argument => ContainsType(argument, targetType)),
            _ => false,
        };

    private static bool WritesLocalSymbol(
        SemanticModel semantic,
        ExpressionSyntax target,
        ILocalSymbol local
    )
    {
        if (SymbolEqualityComparer.Default.Equals(semantic.GetSymbolInfo(target).Symbol, local))
            return true;

        return target is TupleExpressionSyntax tuple
            && tuple.Arguments.Any(argument =>
                WritesLocalSymbol(semantic, argument.Expression, local)
            );
    }

    private static MemberAccessExpressionSyntax? StaticContainerAccessOf(
        MemberAccessExpressionSyntax access,
        TypeSyntax rootType
    )
    {
        if (access.Expression == rootType)
            return access;

        return
            access.Name == rootType
            && access.Parent is MemberAccessExpressionSyntax outerAccess
            && outerAccess.Expression == access
            ? outerAccess
            : null;
    }

    private static bool IsBoundAheadOutArgument(ArgumentSyntax argument, SemanticModel semantic)
    {
        if (
            argument.Parent
                is not ArgumentListSyntax { Parent: ExpressionSyntax invocationOrCreation }
            || invocationOrCreation
                is not (InvocationExpressionSyntax or BaseObjectCreationExpressionSyntax)
        )
            return false;

        if (TrySplitAtSingleGuardedCall(invocationOrCreation, argument))
            return true;

        if (!IsDirectStatementHeadExpression(invocationOrCreation, semantic, out var topExpression))
            return false;

        return topExpression.Parent
            is ExpressionStatementSyntax
                or EqualsValueClauseSyntax
                {
                    Parent: VariableDeclaratorSyntax
                    {
                        Parent: VariableDeclarationSyntax
                        {
                            Variables.Count: 1,
                            Parent: LocalDeclarationStatementSyntax
                        }
                    }
                }
                or ReturnStatementSyntax
                or ThrowStatementSyntax
                or IfStatementSyntax
                or WhileStatementSyntax
                or SwitchStatementSyntax
                or ForEachStatementSyntax;
    }

    private static bool IsDirectStatementHeadExpression(
        ExpressionSyntax call,
        SemanticModel semantic,
        out ExpressionSyntax topExpression
    )
    {
        var current = call;

        while (current.Parent is ExpressionSyntax parent)
        {
            switch (parent)
            {
                case ParenthesizedExpressionSyntax or CastExpressionSyntax:
                    current = parent;
                    continue;
                case PrefixUnaryExpressionSyntax prefix
                    when prefix.Kind()
                        is not (
                            SyntaxKind.PreIncrementExpression
                            or SyntaxKind.PreDecrementExpression
                        ):
                    current = parent;
                    continue;
                case PostfixUnaryExpressionSyntax postfix
                    when postfix.IsKind(SyntaxKind.SuppressNullableWarningExpression):
                    current = parent;
                    continue;
                case BinaryExpressionSyntax binary
                    when binary.Kind()
                        is SyntaxKind.LogicalAndExpression
                            or SyntaxKind.LogicalOrExpression
                            or SyntaxKind.CoalesceExpression:
                    if (binary.Right == current)
                    {
                        topExpression = current;
                        return false;
                    }

                    current = binary;
                    continue;
                case BinaryExpressionSyntax binary when !IsAssignmentExpression(binary):
                    if (binary.Right == current && !IsStrictlyPureExpression(binary.Left, semantic))
                    {
                        topExpression = current;
                        return false;
                    }

                    current = binary;
                    continue;
                case ConditionalExpressionSyntax conditional when conditional.Condition == current:
                    current = conditional;
                    continue;
                default:
                    topExpression = current;
                    return false;
            }
        }

        topExpression = current;
        return true;
    }

    private static bool TrySplitAtSingleGuardedCall(ExpressionSyntax call, ArgumentSyntax argument)
    {
        var conjunct =
            call.Parent is PrefixUnaryExpressionSyntax negation
            && negation.IsKind(SyntaxKind.LogicalNotExpression)
                ? (ExpressionSyntax)negation
                : call;

        if (conjunct.Parent is not BinaryExpressionSyntax currentAnd)
            return false;

        if (!currentAnd.IsKind(SyntaxKind.LogicalAndExpression) || currentAnd.Right != conjunct)
            return false;

        var topAnd = currentAnd;

        while (topAnd.Parent is BinaryExpressionSyntax outerAnd)
        {
            if (!outerAnd.IsKind(SyntaxKind.LogicalAndExpression))
                return false;

            topAnd = outerAnd;
        }

        if (topAnd.Parent is not IfStatementSyntax { Else: null } ifStatement)
            return false;

        if (ifStatement.Condition != topAnd)
            return false;

        if (HasPrecedingExpressionVariables(currentAnd, conjunct))
            return false;

        return !ReadsDeclaredOutLocalAfter(ifStatement, argument);
    }

    private static bool HasPrecedingExpressionVariables(
        BinaryExpressionSyntax enclosingAnd,
        ExpressionSyntax guardedConjunct
    )
    {
        var conjuncts = CollectAndConjuncts(enclosingAnd);

        foreach (var conjunct in conjuncts)
        {
            if (conjunct == guardedConjunct)
                return false;

            if (ContainsExpressionVariable(conjunct))
                return true;
        }

        return false;
    }

    private static List<ExpressionSyntax> CollectAndConjuncts(ExpressionSyntax expression)
    {
        if (
            expression is BinaryExpressionSyntax binary
            && binary.IsKind(SyntaxKind.LogicalAndExpression)
        )
        {
            var items = CollectAndConjuncts(binary.Left);
            items.Add(binary.Right);
            return items;
        }

        return [expression];
    }

    private static bool ContainsExpressionVariable(SyntaxNode node) =>
        node.DescendantNodesAndSelf(n => n is not AnonymousFunctionExpressionSyntax)
            .Any(child =>
                child
                    is ArgumentSyntax { RefKindKeyword.RawKind: (int)SyntaxKind.OutKeyword }
                        or DeclarationPatternSyntax
                        or RecursivePatternSyntax { Designation: not null }
                        or VarPatternSyntax
            );

    private static bool IsAssignmentExpression(BinaryExpressionSyntax binary) =>
        binary.Kind()
            is SyntaxKind.SimpleAssignmentExpression
                or SyntaxKind.AddAssignmentExpression
                or SyntaxKind.SubtractAssignmentExpression
                or SyntaxKind.MultiplyAssignmentExpression
                or SyntaxKind.DivideAssignmentExpression
                or SyntaxKind.ModuloAssignmentExpression
                or SyntaxKind.AndAssignmentExpression
                or SyntaxKind.ExclusiveOrAssignmentExpression
                or SyntaxKind.OrAssignmentExpression
                or SyntaxKind.LeftShiftAssignmentExpression
                or SyntaxKind.RightShiftAssignmentExpression
                or SyntaxKind.UnsignedRightShiftAssignmentExpression
                or SyntaxKind.CoalesceAssignmentExpression;

    private static bool IsStrictlyPureExpression(
        ExpressionSyntax expression,
        SemanticModel semantic
    ) =>
        expression switch
        {
            LiteralExpressionSyntax => true,
            ThisExpressionSyntax => true,
            IdentifierNameSyntax identifier => semantic.GetSymbolInfo(identifier).Symbol
                is ILocalSymbol
                    or IParameterSymbol,
            ParenthesizedExpressionSyntax parenthesized => IsStrictlyPureExpression(
                parenthesized.Expression,
                semantic
            ),
            CastExpressionSyntax cast => IsStrictlyPureExpression(cast.Expression, semantic),
            PrefixUnaryExpressionSyntax prefix
                when prefix.Kind()
                    is not (
                        SyntaxKind.PreIncrementExpression
                        or SyntaxKind.PreDecrementExpression
                    ) => IsStrictlyPureExpression(prefix.Operand, semantic),
            PostfixUnaryExpressionSyntax postfix
                when postfix.IsKind(SyntaxKind.SuppressNullableWarningExpression) =>
                IsStrictlyPureExpression(postfix.Operand, semantic),
            BinaryExpressionSyntax binary
                when !IsAssignmentExpression(binary)
                    && binary.Kind()
                        is not (
                            SyntaxKind.LogicalAndExpression
                            or SyntaxKind.LogicalOrExpression
                            or SyntaxKind.CoalesceExpression
                        ) => IsStrictlyPureExpression(binary.Left, semantic)
                && IsStrictlyPureExpression(binary.Right, semantic),
            _ => false,
        };

    private static bool ReadsDeclaredOutLocalAfter(SyntaxNode ifStatement, ArgumentSyntax argument)
    {
        if (
            argument.Expression
                is not DeclarationExpressionSyntax
                {
                    Designation: SingleVariableDesignationSyntax designation
                }
            || ifStatement.Parent is not BlockSyntax block
        )
            return true;

        var name = designation.Identifier.ValueText;
        var index = block.Statements.IndexOf((StatementSyntax)ifStatement);

        if (index < 0)
            return true;

        for (var i = index + 1; i < block.Statements.Count; i++)
        {
            if (
                block
                    .Statements[i]
                    .DescendantNodes()
                    .OfType<IdentifierNameSyntax>()
                    .Any(identifier => identifier.Identifier.ValueText == name)
            )
                return true;
        }

        return false;
    }

    private static bool CollectionInitializerUsesFactory(
        InitializerExpressionSyntax initializer,
        INamedTypeSymbol constructed,
        IMethodSymbol? ctor
    )
    {
        if (initializer.IsKind(SyntaxKind.ObjectInitializerExpression))
            return false;

        if (
            CollectionKindResolver.KindOf(constructed)
            is not (
                IrCollectionKind.List
                or IrCollectionKind.HashSet
                or IrCollectionKind.Dictionary
                or IrCollectionKind.SortedSet
                or IrCollectionKind.SortedDictionary
                or IrCollectionKind.SortedList
                or IrCollectionKind.ConcurrentDictionary
            )
        )
            return false;

        return ctor?.Parameters
            is null
                or []
                or [{ Type: INamedTypeSymbol { Name: "IEqualityComparer" or "IComparer" } }];
    }

    private static bool IsDirectInitializerOfExplicitLocal(
        ExpressionSyntax expression,
        out VariableDeclarationSyntax? declaration,
        out VariableDeclaratorSyntax? declarator
    )
    {
        if (
            expression.Parent is EqualsValueClauseSyntax
            {
                Parent: VariableDeclaratorSyntax
                {
                    Parent: VariableDeclarationSyntax
                    {
                        Type.IsVar: false,
                        Parent: LocalDeclarationStatementSyntax
                            or ForStatementSyntax
                            or UsingStatementSyntax
                    } decl
                } varDeclarator
            }
        )
        {
            declaration = decl;
            declarator = varDeclarator;
            return true;
        }

        declaration = null;
        declarator = null;
        return false;
    }

    private static bool IsInitializerOfExplicitArrayLocal(
        ExpressionSyntax expression,
        SemanticModel semantic
    )
    {
        if (
            !IsDirectInitializerOfExplicitLocal(expression, out var declaration, out var declarator)
        )
            return false;

        var localType = (semantic.GetDeclaredSymbol(declarator!) as ILocalSymbol)?.Type
            ?? semantic.GetTypeInfo(declaration!.Type).Type;

        return localType is IArrayTypeSymbol;
    }

    private static bool HasExplicitNonDefaultFallback(
        InvocationExpressionSyntax invocation,
        SemanticModel semantic
    )
    {
        if (semantic.GetOperation(invocation) is not IInvocationOperation invOp)
            return false;

        var defaultArg = invOp.Arguments.FirstOrDefault(arg =>
            arg.Parameter?.Name == "defaultValue"
        );

        if (defaultArg is null || defaultArg.IsImplicit)
            return false;

        if (defaultArg.Value.Syntax is not ExpressionSyntax syntax)
            return false;

        var unwrapped = UnwrapParentheses(syntax);

        if (
            unwrapped is PostfixUnaryExpressionSyntax suppressed
            && suppressed.IsKind(SyntaxKind.SuppressNullableWarningExpression)
        )
            unwrapped = UnwrapParentheses(suppressed.Operand);

        return !unwrapped.IsKind(SyntaxKind.DefaultLiteralExpression);
    }

    private static HashSet<int> TypeArgumentIndicesMatching(
        IReadOnlyList<ITypeSymbol> typeArguments,
        INamedTypeSymbol targetType
    )
    {
        HashSet<int> indices = [];

        for (var i = 0; i < typeArguments.Count; i++)
        {
            if (ContainsType(typeArguments[i], targetType))
                indices.Add(i);
        }

        return indices;
    }

    private static bool IsNonNamedConstruction(INamedTypeSymbol constructed, IMethodSymbol? ctor) =>
        constructed.TypeKind == TypeKind.Delegate
        || (
            SymbolHelper.HasPlainObject(constructed)
            && (ctor is null || !IrConstructorExtractor.HasObjectArgsSurface(ctor))
        )
        || SymbolHelper.HasJsTuple(constructed);

    private static bool PassesNullToNonNullableTypeArgument(
        InvocationExpressionSyntax invocation,
        IMethodSymbol method,
        SemanticModel semantic
    )
    {
        var passesNull = invocation.ArgumentList.Arguments.Any(arg =>
            semantic.GetConstantValue(arg.Expression) is { HasValue: true, Value: null }
            || arg.Expression.IsKind(SyntaxKind.NullLiteralExpression)
        );

        if (!passesNull)
            return false;

        return method.TypeArguments.Any(arg => !IsNullableType(arg));
    }

    /// <summary>
    /// A type of a referenced Metano package that is not public (itself or a container):
    /// the package keeps it out of its barrels and exports, so it cannot be imported.
    /// </summary>
    private static bool IsUnexportedPackageType(INamedTypeSymbol type) =>
        type.ContainingAssembly is { } package
        && (package.HasTranspileAssembly() || SymbolHelper.HasTranspile(type))
        && !IsEffectivelyPublic(type);

    private static bool IsEffectivelyPublic(INamedTypeSymbol type)
    {
        for (
            INamedTypeSymbol? current = type;
            current is not null;
            current = current.ContainingType
        )
        {
            if (current.DeclaredAccessibility != Accessibility.Public)
                return false;
        }

        return true;
    }

    private sealed record TypeArgumentTarget(GenericNameSyntax GenericName, int Index);
}
