using Metano.Annotations;
using Metano.Compiler.Analysis;
using Metano.Compiler.Diagnostics;
using Metano.Compiler.IR;
using Metano.Compiler.Mappings;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Metano.Compiler.Frontend.Roslyn;

/// <summary>
/// Walks every type and member reference that a transpilable type's emitted code
/// makes for the running target, and hands each one to the reference rules:
/// <see cref="IgnoredReferenceRule"/> (<c>MS0013</c>: the <c>[Ignore]</c> attribute
/// means ".NET-only", so any reference to such a type from a transpilable type's
/// signature OR body is an error) and <see cref="TargetSpecificReferenceRule"/>
/// (<c>MS0051</c>: an interop API of another target language) and
/// <see cref="UnsupportedUnionRule"/> (<c>MS0038</c>: a C# 15 union type, wherever it
/// is declared). Signatures (params,
/// return, fields, props, events, base, generic constraints) are checked from their
/// symbols. The code each member contributes
/// (bodies, field/property/event initializers, parameter defaults,
/// constructor-initializer arguments) is walked name by name, so a type or member
/// spelled anywhere in it raises (#277). Only emitted code is walked, so static
/// constructors, explicit interface implementations and custom event accessors are
/// not scanned — the IR does not emit their bodies. A containing type or member that
/// is itself <c>[Ignore]</c> for the target is not walked, so neither rule fires
/// inside it, and the scan is target-aware: a
/// <c>[Ignore(TargetLanguage.Dart)]</c> type does not light up under a TypeScript
/// run.
/// <para>
/// Exempt cases (#247), since nothing from them reaches the output:
/// <list type="bullet">
///   <item>source-generator output (<see cref="GeneratedSourceTrees"/>);</item>
///   <item>an interface ignored for the active target listed in a base list — the
///   class/interface extractors erase it (see
///   <see cref="SymbolHelper.EmittedInterfaces"/>);</item>
///   <item>attribute applications, which are never emitted — except the ones the
///   compiler reads to produce output (<see cref="EmittingAttributeNames"/>);</item>
///   <item><c>nameof</c> arguments, which fold to a string constant (#277).</item>
/// </list>
/// </para>
/// </summary>
internal sealed class TranspiledReferenceWalker
{
    /// <summary>
    /// Attributes whose <c>typeof</c> arguments reach the generated code, so they stay
    /// policed: <c>[JsonSerializable(typeof(T))]</c> makes the JSON-context transformer
    /// emit a type spec for <c>T</c>.
    /// </summary>
    private static readonly IReadOnlySet<string> EmittingAttributeNames = new HashSet<string>(
        StringComparer.Ordinal
    )
    {
        "System.Text.Json.Serialization.JsonSerializableAttribute",
    };

    private readonly Compilation _compilation;
    private readonly TargetLanguage? _target;
    private readonly GeneratedSourceTrees _generatedSources;
    private readonly IReadOnlyList<ITranspiledReferenceRule> _rules;
    private readonly bool _computesReachability;

    private TranspiledReferenceWalker(
        Compilation compilation,
        TargetLanguage? target,
        GeneratedSourceTrees generatedSources,
        IReadOnlyList<ITranspiledReferenceRule> rules,
        bool computesReachability = false
    )
    {
        _compilation = compilation;
        _target = target;
        _generatedSources = generatedSources;
        _rules = rules;
        _computesReachability = computesReachability;
    }

    /// <summary>
    /// A walker for <see cref="InternalTypeReachability"/>: it skips only what no target
    /// emits (an untargeted <c>[Ignore]</c>), descends into every nested type, and hands
    /// each reference to <paramref name="rule"/>. Nothing on this walk may ask whether a
    /// type is transpiled with reached types included (<c>IsTranspilable</c>,
    /// <see cref="InternalTypeReachability.IsReached"/>): the reachability is being
    /// computed, and the question would re-enter it (it throws).
    /// </summary>
    public static TranspiledReferenceWalker ForReachability(
        Compilation compilation,
        ITranspiledReferenceRule rule
    ) =>
        new(
            compilation,
            target: null,
            GeneratedSourceTrees.ByConvention(),
            [rule],
            computesReachability: true
        );

    /// <summary>Walks the references <paramref name="type"/>'s emitted code makes.</summary>
    public void Walk(INamedTypeSymbol type) => ScanType(type);

    public static void Validate(
        Compilation compilation,
        bool assemblyWideTranspile,
        TargetLanguage target,
        GeneratedSourceTrees generatedSources,
        UnsupportedUnionRule unionRule,
        DeclarativeMappingRegistry mappings,
        ReifiedTypeAnalysisResult reifiedTypeAnalysis,
        IReadOnlyList<IrRuntimeQuestion> runtimeQuestions,
        List<MetanoDiagnostic> diagnostics
    )
    {
        var validator = new TranspiledReferenceWalker(
            compilation,
            target,
            generatedSources,
            [
                new IgnoredReferenceRule(target, diagnostics),
                new TargetSpecificReferenceRule(target, diagnostics),
                unionRule,
                UnemittedTypeReferenceRule.For(
                    compilation,
                    assemblyWideTranspile,
                    target,
                    mappings,
                    reifiedTypeAnalysis,
                    runtimeQuestions,
                    diagnostics
                ),
            ]
        );

        CSharpSourceFrontend.CollectTopLevelTypes(compilation.Assembly.GlobalNamespace, type =>
        {
            if (validator.IsPolicedType(type, assemblyWideTranspile))
                validator.ScanType(type);
        });
    }

    /// <summary>
    /// A transpilable, user-authored type that is not itself ignored for the target.
    /// </summary>
    private bool IsPolicedType(INamedTypeSymbol type, bool assemblyWideTranspile) =>
        SymbolHelper.IsTranspilable(type, assemblyWideTranspile, _compilation.Assembly)
        && !SymbolHelper.HasIgnore(type, _target)
        && !_generatedSources.DeclaresOnlyGeneratedCode(type);

    private bool IsScannedNestedType(INamedTypeSymbol nested) =>
        _computesReachability
            ? !SymbolHelper.HasIgnore(nested, _target)
            : IsPolicedType(nested, assemblyWideTranspile: false);

    /// <summary>
    /// Members marked <c>[Ignore]</c> are not emitted, so references from their
    /// signature or body never reach the target; members a source generator added
    /// to a partial type are not user-authored. Neither is policed.
    /// </summary>
    private bool IsPolicedMember(ISymbol member) =>
        !SymbolHelper.HasIgnore(member, _target)
        && !_generatedSources.DeclaresOnlyGeneratedCode(member);

    private void ScanType(INamedTypeSymbol type)
    {
        var typeLocation = type.Locations.FirstOrDefault();

        if (type.BaseType is { } baseType)
            CheckType(baseType, typeLocation);

        foreach (var iface in SymbolHelper.EmittedInterfaces(type, _target))
            CheckType(iface, typeLocation);

        CheckConstraints(type.TypeParameters);
        ScanEmittingAttributes(type);

        if (type.DelegateInvokeMethod is { } signature)
            CheckSignature(signature);

        foreach (var member in type.GetMembers().Where(IsPolicedMember))
            ScanMember(member);

        foreach (var nested in type.GetTypeMembers())
        {
            if (nested.IsExtension)
                ScanExtensionBlock(nested);
            else if (IsScannedNestedType(nested))
                ScanType(nested);
        }
    }

    /// <summary>
    /// A C# 14 <c>extension</c> block is no type of the output: its members are
    /// functions of the module of the class that declares it, so they are walked
    /// whenever that class is. Those functions declare the block's type
    /// parameters, and the instance ones take its receiver, so both are checked
    /// only when such a function is emitted.
    /// </summary>
    private void ScanExtensionBlock(INamedTypeSymbol block)
    {
        var emitted = block.GetMembers().Where(IsPolicedBlockMember).ToList();

        if (emitted.Count == 0)
            return;

        CheckConstraints(block.TypeParameters);

        if (block.ExtensionParameter is { } receiver && emitted.Any(member => !member.IsStatic))
            CheckType(receiver.Type, receiver.Locations.FirstOrDefault());

        foreach (var member in emitted)
            ScanMember(member);
    }

    /// <summary>A user-authored member of an extension block that reaches the output.</summary>
    private bool IsPolicedBlockMember(ISymbol member) =>
        ReachesOutput(member) && !_generatedSources.DeclaresOnlyGeneratedCode(member);

    /// <summary>
    /// <see cref="SymbolHelper.IsLoweredExtensionBlockMember"/>, except on the
    /// reachability walk, which cannot ask it and takes every emitted member, so
    /// it may reach a type only an operator that is not lowered uses.
    /// </summary>
    private bool ReachesOutput(ISymbol member) =>
        _computesReachability
            ? member.IsEmittedExtensionBlockMember(_target)
            : member.IsLoweredExtensionBlockMember(_target);

    private void CheckConstraints(IEnumerable<ITypeParameterSymbol> typeParameters)
    {
        foreach (var typeParameter in typeParameters)
        foreach (var constraint in typeParameter.ConstraintTypes)
            CheckType(constraint, typeParameter.Locations.FirstOrDefault());
    }

    private void ScanEmittingAttributes(INamedTypeSymbol type)
    {
        foreach (var attribute in type.GetAttributes().Where(IsEmittingAttribute))
        {
            // This walk only inspects attributes on the current compilation's own source types.
            var application = attribute.ApplicationSyntaxReference;

            if (application is null || _generatedSources.Contains(application.SyntaxTree))
                continue;

            var location = application.GetSyntax().GetLocation();

            foreach (var argument in attribute.ConstructorArguments)
            {
                if (argument is { Kind: TypedConstantKind.Type, Value: ITypeSymbol referenced })
                    CheckType(referenced, location);
            }
        }
    }

    private static bool IsEmittingAttribute(AttributeData attribute) =>
        attribute.AttributeClass is { } attributeClass
        && EmittingAttributeNames.Contains(attributeClass.ToDisplayString());

    private void ScanMember(ISymbol member)
    {
        switch (member)
        {
            case IFieldSymbol field when !field.IsImplicitlyDeclared:
                CheckType(field.Type, field.Locations.FirstOrDefault());
                ScanCode(field, MemberContributedCode.Initializers);
                break;
            case IPropertySymbol property when !property.IsImplicitlyDeclared:
                ScanProperty(property);
                break;
            case IEventSymbol @event when !@event.IsImplicitlyDeclared:
                CheckType(@event.Type, @event.Locations.FirstOrDefault());
                ScanCode(@event, MemberContributedCode.Initializers);
                break;
            case IMethodSymbol
            {
                MethodKind: MethodKind.PropertyGet or MethodKind.PropertySet
            } accessor when !accessor.IsImplicitlyDeclared:
                // The signature belongs to the property (see ScanProperty).
                ScanCode(accessor, MemberContributedCode.Executable);

                break;
            case IMethodSymbol method when IsScannedMethod(method):
                ScanMethod(method);
                break;
        }
    }

    /// <summary>
    /// The property owns the signature its accessors share (type and indexer
    /// parameters), so it is checked once here and the accessors only scan their
    /// bodies — otherwise each reference would report at both locations.
    /// </summary>
    private void ScanProperty(IPropertySymbol property)
    {
        CheckType(property.Type, property.Locations.FirstOrDefault());
        CheckParameters(property.Parameters);
        ScanCode(property, MemberContributedCode.Initializers);
    }

    private static bool IsScannedMethod(IMethodSymbol method) =>
        !method.IsImplicitlyDeclared
        && method.MethodKind
            is MethodKind.Ordinary
                or MethodKind.Constructor
                or MethodKind.UserDefinedOperator
                or MethodKind.Conversion;

    private void ScanMethod(IMethodSymbol method)
    {
        CheckSignature(method);
        ScanCode(method, MemberContributedCode.Executable);
    }

    private void CheckSignature(IMethodSymbol method)
    {
        CheckType(method.ReturnType, method.Locations.FirstOrDefault());
        CheckParameters(method.Parameters);
        CheckConstraints(method.TypeParameters);
    }

    private void CheckParameters(IEnumerable<IParameterSymbol> parameters)
    {
        foreach (var parameter in parameters)
            CheckType(parameter.Type, parameter.Locations.FirstOrDefault());
    }

    /// <summary>
    /// Walks the code a member contributes to the output — bodies, initializers,
    /// default values, constructor-initializer arguments — but not its signature
    /// syntax, which <see cref="ScanMember"/> checks from the symbols (walking it would
    /// double-report, and would police the explicit-interface specifiers and base
    /// lists that #247 exempts).
    /// </summary>
    private void ScanCode(ISymbol member, Func<SyntaxNode, IEnumerable<SyntaxNode?>> codeOf)
    {
        foreach (var reference in member.DeclaringSyntaxReferences)
        {
            if (_generatedSources.Contains(reference.SyntaxTree))
                continue;

            var declaration = reference.GetSyntax();
            var semantic = _compilation.GetSemanticModel(declaration.SyntaxTree);

            foreach (var code in codeOf(declaration).OfType<SyntaxNode>())
                ScanSyntax(code, semantic);
        }
    }

    /// <summary>
    /// The walk does not descend into what never reaches the output: attribute
    /// applications (on locals, lambdas, local functions or their parameters;
    /// type-level attributes that do reach the output are policed by
    /// <see cref="ScanEmittingAttributes"/>) and <c>nameof</c> arguments, which
    /// fold to a string constant.
    /// </summary>
    private void ScanSyntax(SyntaxNode code, SemanticModel semantic)
    {
        foreach (var node in code.DescendantNodesAndSelf(node => MayReachOutput(node, semantic)))
            InspectNode(node, semantic);
    }

    private static bool MayReachOutput(SyntaxNode node, SemanticModel semantic) =>
        node is not AttributeListSyntax && !IsNameOf(node, semantic);

    private static bool IsNameOf(SyntaxNode node, SemanticModel semantic) =>
        node is InvocationExpressionSyntax { Expression: IdentifierNameSyntax callee }
        && callee.Identifier.ValueText == "nameof"
        && semantic.GetOperation(node) is INameOfOperation;

    /// <summary>
    /// Every simple name is resolved, so a type is caught in any position it can be
    /// spelled — patterns, catch declarations, local functions, lambda parameters,
    /// constraints, <c>typeof</c>, <c>default</c>, casts, <c>new</c> — and a member in
    /// any position it can be read or called from. Type arguments are names of their
    /// own, so a name checks only the symbol it binds to. An indexer is called by an
    /// element access, which names nothing, so that node is resolved as well.
    /// </summary>
    private void InspectNode(SyntaxNode node, SemanticModel semantic)
    {
        switch (node)
        {
            case SimpleNameSyntax name:
                InspectName(name, semantic.GetSymbolInfo(name).Symbol);
                break;
            case ImplicitObjectCreationExpressionSyntax creation:
                CheckType(semantic.GetTypeInfo(creation).Type, node.GetLocation());
                break;
            case CollectionExpressionSyntax collection:
                if (TargetCollectionTypeOf(collection, semantic) is { } collectionTarget)
                    CheckType(collectionTarget, collection.GetLocation(), inferredType: true);
                break;
            case ImplicitArrayCreationExpressionSyntax array:
                if (semantic.GetOperation(array) is IArrayCreationOperation { Type: { } arrayType })
                    CheckType(arrayType, array.GetLocation(), inferredType: true);
                break;
            case LiteralExpressionSyntax literal
                when literal.IsKind(SyntaxKind.DefaultLiteralExpression):
                var defaultType = semantic.GetTypeInfo(literal).Type
                    ?? semantic.GetTypeInfo(literal).ConvertedType;

                if (defaultType is not null)
                    CheckType(defaultType, literal.GetLocation(), inferredType: true);
                break;
            case DeclarationExpressionSyntax
            {
                Type.IsVar: true,
                Designation: ParenthesizedVariableDesignationSyntax
            } deconstruction when semantic.GetSymbolInfo(deconstruction.Type).Symbol is null:
                CheckType(
                    semantic.GetTypeInfo(deconstruction).Type,
                    deconstruction.Type.GetLocation()
                );
                break;
            case InvocationExpressionSyntax invocation:
                InspectInvocation(invocation, semantic);
                break;
            case MemberAccessExpressionSyntax access:
                InspectMemberReceiver(access, semantic);
                break;
            case ElementAccessExpressionSyntax
            or ElementBindingExpressionSyntax
            or ImplicitElementAccessSyntax:
                CheckMember(semantic.GetSymbolInfo(node).Symbol, node.GetLocation());
                break;
            case ParameterSyntax parameter
                when parameter.Type is null
                    && parameter.Parent
                        is SimpleLambdaExpressionSyntax
                            or ParameterListSyntax { Parent: ParenthesizedLambdaExpressionSyntax }
                    && semantic.GetDeclaredSymbol(parameter) is IParameterSymbol parameterSymbol:
                CheckType(parameterSymbol.Type, parameter.GetLocation(), inferredType: true);
                break;
        }
    }

    private void InspectInvocation(InvocationExpressionSyntax invocation, SemanticModel semantic)
    {
        if (semantic.GetSymbolInfo(invocation).Symbol is not IMethodSymbol method)
            return;

        if (
            method.IsGenericMethod
            && invocation.Expression is not GenericNameSyntax
            && invocation.Expression is not MemberAccessExpressionSyntax { Name: GenericNameSyntax }
        )
        {
            foreach (var argument in method.TypeArguments)
                CheckType(argument, invocation.GetLocation(), inferredType: true);
        }

        if (
            invocation.ArgumentList.Arguments.Any(a =>
                a.RefOrOutKeyword.IsKind(SyntaxKind.OutKeyword)
            )
        )
        {
            foreach (var parameter in method.Parameters)
            {
                if (parameter.RefKind == RefKind.Out)
                    CheckType(parameter.Type, invocation.GetLocation(), inferredType: true);
            }
        }

        if (UnemittedTypeReferenceRule.IsListFindMethod(method, out var findElementType))
            CheckType(findElementType, invocation.GetLocation(), inferredType: true);

        foreach (
            var elementType in UnemittedTypeReferenceRule.StringTextElementTypesOf(
                invocation,
                method,
                semantic
            )
        )
        {
            if (elementType.UnwrapNullableValueType() is { TypeKind: TypeKind.Enum } enumType)
                CheckType(enumType, invocation.GetLocation(), inferredType: true);
        }
    }

    /// <summary>
    /// The receiver of an instance access spells no type (<c>m.Value</c>), so the
    /// accessed member's containing type is checked at the receiver. For a static
    /// access (<c>Marker.Value</c>) the name walk reports the same location, and
    /// each rule keeps it to one diagnostic.
    /// </summary>
    private void InspectMemberReceiver(MemberAccessExpressionSyntax access, SemanticModel semantic)
    {
        if (semantic.GetSymbolInfo(access).Symbol?.ContainingType is { } owner)
            CheckType(owner, access.Expression.GetLocation());
    }

    /// <summary>
    /// <c>var</c> spells no type, so the inferred type is checked whole (type
    /// arguments included) at the keyword.
    /// </summary>
    private void InspectName(SimpleNameSyntax name, ISymbol? symbol)
    {
        var location = name.GetLocation();

        switch (symbol)
        {
            case ITypeSymbol inferred when name.IsVar:
                CheckType(inferred, location);
                break;
            case INamedTypeSymbol named:
                CheckNamedType(named, location);
                break;
            default:
                CheckMember(symbol, location);
                break;
        }
    }

    private void CheckType(ITypeSymbol? candidate, Location? location, bool inferredType = false)
    {
        if (candidate is null || location is null)
            return;

        // Walk into generic args / array elements so `List<IgnoredType>`
        // and `IgnoredType[]` light up the same way bare references do.
        switch (candidate)
        {
            case IArrayTypeSymbol array:
                CheckType(array.ElementType, location, inferredType);
                return;
            case INamedTypeSymbol named:
                foreach (var argument in named.TypeArguments)
                    CheckType(argument, location, inferredType);

                CheckNamedType(named, location, inferredType);
                return;
        }
    }

    private void CheckNamedType(INamedTypeSymbol type, Location location, bool inferredType = false)
    {
        foreach (var rule in _rules)
        {
            if (inferredType)
                rule.CheckInferredType(type, location);
            else
                rule.CheckType(type, location);
        }
    }

    private void CheckMember(ISymbol? candidate, Location location)
    {
        if (candidate is null || !IsMemberKind(candidate))
            return;

        foreach (var rule in _rules)
            rule.CheckMember(candidate, location);
    }

    private static ITypeSymbol? TargetCollectionTypeOf(
        CollectionExpressionSyntax collection,
        SemanticModel semantic
    ) =>
        (semantic.GetOperation(collection) as ICollectionExpressionOperation)?.Type
        ?? semantic.GetTypeInfo(collection).ConvertedType;

    private static bool IsMemberKind(ISymbol symbol) =>
        symbol.Kind
            is SymbolKind.Method
                or SymbolKind.Property
                or SymbolKind.Field
                or SymbolKind.Event;
}
