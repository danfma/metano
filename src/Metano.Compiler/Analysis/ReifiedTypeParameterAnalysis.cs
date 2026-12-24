using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using Metano.Annotations;
using Metano.Compiler.Diagnostics;
using Metano.Compiler.Extraction;
using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Metano.Compiler.Analysis;

/// <summary>
/// Post-extraction fixpoint analysis for reified type parameters (spec 011
/// FR-024, stage 011d). Scans transpilable bodies for runtime questions over
/// type parameters (<c>is T</c>, <c>as T</c>, <c>typeof(T)</c>, <c>(T)x</c>,
/// <c>new T()</c>, and sized <c>new T[n]</c> needing a reified default),
/// propagates reification across override/interface groups,
/// derived class chains, and transitive calls, and reports <c>MS0050</c>,
/// <c>MS0054</c>, and <c>MS0001</c> (for <c>new T()</c> without <c>create</c>).
/// </summary>
public sealed class ReifiedTypeParameterAnalysis
{
    public static readonly ReifiedTypeAnalysisResult Disabled = new(
        isEnabled: false,
        reifiedMethodParams: new Dictionary<IMethodSymbol, IReadOnlyList<IrReifiedTypeParameter>>(
            SymbolEqualityComparer.Default
        ),
        reifiedClassParams: new Dictionary<INamedTypeSymbol, IReadOnlyList<IrReifiedTypeParameter>>(
            SymbolEqualityComparer.Default
        ),
        classSlots: new Dictionary<INamedTypeSymbol, string>(SymbolEqualityComparer.Default),
        parameterlessCtors: new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default),
        unreifiableMembers: new HashSet<ISymbol>(SymbolEqualityComparer.Default),
        staticClassReifiedParams: new Dictionary<
            IMethodSymbol,
            IReadOnlyList<ITypeParameterSymbol>
        >(SymbolEqualityComparer.Default)
    );

    public static ReifiedTypeAnalysisResult Analyze(
        Compilation compilation,
        bool assemblyWideTranspile,
        TargetLanguage target,
        IReadOnlyDictionary<string, string>? typeNamesBySymbol,
        List<MetanoDiagnostic> diagnostics,
        bool supportsReifiedTypeParameters = true
    ) =>
        supportsReifiedTypeParameters
            ? Analyze(
                compilation,
                assemblyWideTranspile,
                target,
                typeNamesBySymbol,
                diagnostics,
                new Dictionary<Compilation, ReifiedTypeAnalysisResult>()
            )
            : Disabled;

    internal static ReifiedTypeAnalysisResult Analyze(
        Compilation compilation,
        bool assemblyWideTranspile,
        TargetLanguage target,
        IReadOnlyDictionary<string, string>? typeNamesBySymbol,
        List<MetanoDiagnostic> diagnostics,
        Dictionary<Compilation, ReifiedTypeAnalysisResult> analyzedReferences
    )
    {
        var collector = new Collector(
            compilation,
            assemblyWideTranspile,
            target,
            analyzedReferences
        );

        collector.Collect();
        return collector.Solve(typeNamesBySymbol, diagnostics);
    }

    private sealed class Collector
    {
        private static readonly IReadOnlySet<IMethodSymbol> NoSelfTypedMembers =
            new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);

        private readonly Compilation _compilation;
        private readonly bool _assemblyWideTranspile;
        private readonly TargetLanguage _target;
        private readonly IAssemblySymbol _currentAssembly;
        private readonly bool _isEmitPackage;
        private readonly ReferencedReifications _referenced;

        private readonly List<TriggerSite> _triggers = [];
        private readonly List<CallEdge> _callEdges = [];
        private readonly List<NewEdge> _newEdges = [];
        private readonly List<DerivedEdge> _derivedEdges = [];
        private readonly UndescribableArgumentReports _undescribableArguments = new();
        private readonly List<(IMethodSymbol Member, IMethodSymbol BaseOrIface)> _groupEdges = [];
        private readonly List<IMethodSymbol> _allMethods = [];
        private readonly List<INamedTypeSymbol> _allGenericTypes = [];
        private readonly HashSet<ISymbol> _unreifiableSites = new(SymbolEqualityComparer.Default);
        private readonly Dictionary<
            INamedTypeSymbol,
            IReadOnlySet<ITypeParameterSymbol>
        > _zeroValueParameters = new(SymbolEqualityComparer.Default);
        private readonly HashSet<IMethodSymbol> _jsCallableConversions = new(
            SymbolEqualityComparer.Default
        );
        private readonly HashSet<ITypeParameterSymbol> _newConstraintTriggers = new(
            SymbolEqualityComparer.Default
        );

        private readonly Dictionary<IMethodSymbol, bool> _takesNoHiddenParameter = new(
            SymbolEqualityComparer.Default
        );

        private readonly HashSet<(IMethodSymbol, ITypeParameterSymbol)> _outsideReferencedList = [];

        private GroupClassification? _groups;

        public Collector(
            Compilation compilation,
            bool assemblyWideTranspile,
            TargetLanguage target,
            Dictionary<Compilation, ReifiedTypeAnalysisResult> analyzedReferences
        )
        {
            _compilation = compilation;
            _assemblyWideTranspile = assemblyWideTranspile;
            _target = target;
            _currentAssembly = compilation.Assembly;
            _isEmitPackage =
                SymbolHelper.GetEmitPackage(
                    _currentAssembly,
                    targetEnumValue: (int)target.ToEmitTarget()
                )
                    is not null;
            _referenced = new ReferencedReifications(_currentAssembly, target, analyzedReferences);
        }

        public void Collect()
        {
            VisitNamespace(_currentAssembly.GlobalNamespace);
        }

        private void VisitNamespace(INamespaceSymbol ns)
        {
            foreach (var type in ns.GetTypeMembers())
                VisitType(type);

            foreach (var child in ns.GetNamespaceMembers())
                VisitNamespace(child);
        }

        private void VisitType(INamedTypeSymbol type)
        {
            if (!SymbolHelper.IsTranspilable(type, _assemblyWideTranspile, _currentAssembly))
                return;

            if (SymbolHelper.HasIgnore(type, _target))
                return;

            if (type.TypeParameters.Length > 0)
                _allGenericTypes.Add(type);

            if (type.BaseType is { IsGenericType: true } baseType)
                _derivedEdges.Add(new DerivedEdge(type, baseType));

            foreach (var member in type.GetMembers())
            {
                if (SymbolHelper.HasIgnore(member, _target))
                    continue;

                if (member is IMethodSymbol method)
                {
                    if (
                        method.MethodKind
                        is MethodKind.PropertyGet
                            or MethodKind.PropertySet
                            or MethodKind.EventAdd
                            or MethodKind.EventRemove
                    )
                    {
                        ScanMemberSyntax(method);
                        continue;
                    }

                    _allMethods.Add(method);
                    CollectGroupEdges(method);
                    ScanMemberSyntax(method);
                }
                else if (member is IPropertySymbol or IFieldSymbol)
                {
                    if (
                        type.IsValueType
                        && member is IFieldSymbol { IsStatic: false, IsConst: false } field
                        && field.Type
                            is INamedTypeSymbol
                            {
                                IsValueType: true,
                                TypeArguments.Length: > 0,
                            } fieldStruct
                    )
                    {
                        _newEdges.Add(
                            new NewEdge(
                                type,
                                fieldStruct,
                                field.Locations.FirstOrDefault() ?? Location.None
                            )
                        );
                    }
                    else if (
                        type.IsValueType
                        && member is IPropertySymbol { IsStatic: false } prop
                        && prop.Type
                            is INamedTypeSymbol
                            {
                                IsValueType: true,
                                TypeArguments.Length: > 0,
                            } propStruct
                    )
                    {
                        _newEdges.Add(
                            new NewEdge(
                                type,
                                propStruct,
                                prop.Locations.FirstOrDefault() ?? Location.None
                            )
                        );
                    }

                    ScanMemberSyntax(member);
                }
            }

            foreach (var nested in type.GetTypeMembers())
                VisitType(nested);
        }

        private void CollectGroupEdges(IMethodSymbol method)
        {
            if (method.OverriddenMethod is { } overridden)
                _groupEdges.Add((method, overridden.OriginalDefinition));

            foreach (var explicitIface in method.ExplicitInterfaceImplementations)
                _groupEdges.Add((method, explicitIface.OriginalDefinition));

            var containing = method.ContainingType;

            foreach (var iface in containing.AllInterfaces)
            {
                foreach (var ifaceMember in iface.GetMembers(method.Name).OfType<IMethodSymbol>())
                {
                    var impl = containing.FindImplementationForInterfaceMember(ifaceMember);

                    if (SymbolEqualityComparer.Default.Equals(impl, method))
                        _groupEdges.Add((method, ifaceMember.OriginalDefinition));
                }
            }
        }

        private void ScanMemberSyntax(ISymbol member)
        {
            if (member.IsImplicitlyDeclared)
                return;

            foreach (var syntaxRef in member.DeclaringSyntaxReferences)
            {
                var syntax = syntaxRef.GetSyntax();
                var model = _compilation.GetSemanticModel(syntax.SyntaxTree);
                ScanNode(syntax, model, member);
            }
        }

        private void ScanNode(SyntaxNode root, SemanticModel model, ISymbol enclosingMember)
        {
            foreach (var node in root.DescendantNodesAndSelf())
            {
                var currentOwner = ResolveOwnerForNode(node, model, enclosingMember);

                switch (node)
                {
                    case BinaryExpressionSyntax bin
                        when bin.IsKind(SyntaxKind.IsExpression)
                            || bin.IsKind(SyntaxKind.AsExpression):
                    {
                        var targetType = model.GetTypeInfo(bin.Right).Type;
                        RecordTypeTrigger(
                            targetType,
                            currentOwner,
                            bin.Right.GetLocation(),
                            isNewConstraint: false
                        );
                        break;
                    }

                    case TypePatternSyntax typePattern:
                    {
                        var targetType = model.GetTypeInfo(typePattern.Type).Type;
                        RecordTypeTrigger(
                            targetType,
                            currentOwner,
                            typePattern.Type.GetLocation(),
                            isNewConstraint: false
                        );
                        break;
                    }

                    case RecursivePatternSyntax { Type: { } patternType }
                        when IsInsideLocalFunction(node):
                    {
                        RecordTypeTrigger(
                            model.GetTypeInfo(patternType).Type,
                            currentOwner,
                            patternType.GetLocation(),
                            isNewConstraint: false
                        );

                        break;
                    }

                    case DefaultExpressionSyntax:
                    case LiteralExpressionSyntax literal
                        when literal.IsKind(SyntaxKind.DefaultLiteralExpression):
                        ScanDefaultValue(node, model, currentOwner);
                        break;

                    case DeclarationPatternSyntax declPattern:
                    {
                        var targetType = model.GetTypeInfo(declPattern.Type).Type;
                        RecordTypeTrigger(
                            targetType,
                            currentOwner,
                            declPattern.Type.GetLocation(),
                            isNewConstraint: false
                        );
                        break;
                    }

                    case CastExpressionSyntax cast:
                    {
                        if (
                            model.GetOperation(cast)
                                is not Microsoft.CodeAnalysis.Operations.IConversionOperation conv
                            || conv.GetConversion().IsImplicit
                            || !Frontend.Roslyn.RuntimeQuestionScanner.IsCheckedCast(
                                conv,
                                _compilation
                            )
                        )
                            break;

                        var targetType = model.GetTypeInfo(cast.Type).Type;
                        RecordTypeTrigger(
                            targetType,
                            currentOwner,
                            cast.Type.GetLocation(),
                            isNewConstraint: false
                        );
                        break;
                    }

                    case TypeOfExpressionSyntax typeOf:
                    {
                        var targetType = model.GetTypeInfo(typeOf.Type).Type;
                        RecordTypeTrigger(
                            targetType,
                            currentOwner,
                            typeOf.Type.GetLocation(),
                            isNewConstraint: false
                        );
                        break;
                    }

                    case ObjectCreationExpressionSyntax creation:
                    {
                        var createdType = model.GetTypeInfo(creation.Type).Type;

                        if (createdType is ITypeParameterSymbol tp)
                        {
                            RecordTypeTrigger(
                                tp,
                                currentOwner,
                                creation.GetLocation(),
                                isNewConstraint: true
                            );
                        }
                        else if (createdType is INamedTypeSymbol { IsGenericType: true } named)
                        {
                            _newEdges.Add(new NewEdge(currentOwner, named, creation.GetLocation()));
                            ScanZeroValueConstruction(creation, model, currentOwner);
                        }

                        break;
                    }

                    case ArrayCreationExpressionSyntax { Initializer: null } arrayCreation
                        when model.GetTypeInfo(arrayCreation).Type
                            is IArrayTypeSymbol
                            {
                                Rank: 1,
                                ElementType: ITypeParameterSymbol
                                {
                                    IsReferenceType: false
                                } parameter,
                            }
                            && !SizedArrayCreationFacts.HasConstantZeroLength(arrayCreation, model):
                    {
                        // A reference element has the shared null default; other T
                        // elements need their descriptor even without another runtime question.
                        RecordTypeTrigger(
                            parameter,
                            currentOwner,
                            arrayCreation.GetLocation(),
                            isNewConstraint: false
                        );

                        break;
                    }

                    case ImplicitObjectCreationExpressionSyntax implicitCreation:
                    {
                        if (
                            model.GetTypeInfo(implicitCreation).Type is INamedTypeSymbol
                            {
                                IsGenericType: true
                            } named
                        )
                        {
                            _newEdges.Add(
                                new NewEdge(currentOwner, named, implicitCreation.GetLocation())
                            );
                            ScanZeroValueConstruction(implicitCreation, model, currentOwner);
                        }

                        break;
                    }

                    case InvocationExpressionSyntax inv:
                    {
                        if (model.GetSymbolInfo(inv).Symbol is IMethodSymbol callee)
                        {
                            _callEdges.Add(
                                new CallEdge(
                                    currentOwner,
                                    CalledDeclaration.Of(callee),
                                    inv.GetLocation()
                                )
                            );
                        }

                        break;
                    }

                    // A collection initializer calls Add with no invocation syntax.
                    case InitializerExpressionSyntax initializer
                        when initializer.IsKind(SyntaxKind.CollectionInitializerExpression):
                        RecordImplicitCalls(
                            ImplicitCallSyntax.AddsOf(initializer, model),
                            currentOwner
                        );

                        break;

                    // An interpolated string handler calls Append the same way, with no
                    // invocation syntax.
                    case InterpolatedStringExpressionSyntax interpolated:
                        RecordImplicitCalls(
                            ImplicitCallSyntax.AppendsOf(interpolated, model),
                            currentOwner
                        );

                        break;

                    // A method group, qualified or not: an unqualified generic one (Is<U>)
                    // is a GenericNameSyntax, so every SimpleNameSyntax counts.
                    case SimpleNameSyntax
                    or MemberAccessExpressionSyntax:
                    {
                        if (
                            node.Parent is not InvocationExpressionSyntax
                            && model.GetOperation(node)
                                is IMethodReferenceOperation { Method: var referenced }
                        )
                        {
                            var methodGroup = CalledDeclaration.Of(referenced);

                            _callEdges.Add(
                                new CallEdge(
                                    currentOwner,
                                    methodGroup,
                                    node.GetLocation(),
                                    IsMethodGroup: true
                                )
                            );

                            if (
                                model.GetTypeInfo(node).ConvertedType is INamedTypeSymbol delType
                                && SymbolHelper.HasAttribute(delType, "JsCallableAttribute")
                            )
                            {
                                _jsCallableConversions.Add(methodGroup.OriginalDefinition);
                            }
                        }

                        break;
                    }
                }
            }
        }

        private void RecordImplicitCalls(IEnumerable<ImplicitCall> calls, ISymbol owner)
        {
            foreach (var call in calls)
                _callEdges.Add(
                    new CallEdge(owner, CalledDeclaration.Of(call.Method), call.Site.GetLocation())
                );
        }

        private static ISymbol ResolveOwnerForNode(
            SyntaxNode node,
            SemanticModel model,
            ISymbol fallback
        )
        {
            for (var cur = node.Parent; cur is not null; cur = cur.Parent)
            {
                if (cur is LocalFunctionStatementSyntax localFn)
                {
                    if (model.GetDeclaredSymbol(localFn) is IMethodSymbol localSym)
                        return localSym;
                }
                else if (cur is AnonymousFunctionExpressionSyntax anon)
                {
                    if (model.GetSymbolInfo(anon).Symbol is IMethodSymbol lambdaSym)
                        return lambdaSym;
                }
                else if (
                    cur
                    is MethodDeclarationSyntax
                        or ConstructorDeclarationSyntax
                        or PropertyDeclarationSyntax
                        or FieldDeclarationSyntax
                )
                {
                    break;
                }
            }

            return fallback;
        }

        /// <summary>
        /// A <c>default</c> literal or <c>default(T)</c>. The zero value of a struct of
        /// this compilation fills each field typed by a type parameter from that type
        /// argument's descriptor (#851), so every argument at such a position needs
        /// its descriptor where the site can carry it; the struct itself is not
        /// reified, so its construction stays untouched. A struct that is reified
        /// for another runtime question takes all its arguments, as <c>new</c> does.
        /// </summary>
        private void ScanDefaultValue(SyntaxNode node, SemanticModel model, ISymbol owner)
        {
            var typeInfo = model.GetTypeInfo(node);

            var defaultType =
                node is DefaultExpressionSyntax ? typeInfo.Type : typeInfo.ConvertedType;

            if (defaultType is INamedTypeSymbol { IsValueType: true } defaultedStruct)
            {
                RecordZeroValueArgumentTriggers(defaultedStruct, owner, node);

                // A parameter's default value runs before the trailing descriptor
                // parameters are bound, so it reads none of the owner's.
                if (defaultedStruct.IsGenericType && !ReifiedSymbols.IsInParameterDefault(node))
                    _newEdges.Add(new NewEdge(owner, defaultedStruct, node.GetLocation()));

                return;
            }

            // Local-function lowering must describe the runtime default, not merely its
            // erased return type. Leave lambda-only legacy shapes alone. A generic local
            // function's own type parameter has no descriptor to describe it with.
            if (
                defaultType is ITypeParameterSymbol { IsReferenceType: false } parameter
                && ReifiedSymbols.IsDescribable(parameter)
                && IsInsideLocalFunction(node)
            )
                RecordTypeTrigger(defaultType, owner, node.GetLocation(), isNewConstraint: false);
        }

        /// <summary>
        /// <c>new S&lt;T&gt;()</c> through C#'s implicit parameterless constructor is
        /// the struct's zero value, so it reads the same type arguments
        /// <c>default(S&lt;T&gt;)</c> does (#851).
        /// </summary>
        private void ScanZeroValueConstruction(
            BaseObjectCreationExpressionSyntax creation,
            SemanticModel model,
            ISymbol owner
        )
        {
            var constructor = model.GetSymbolInfo(creation).Symbol as IMethodSymbol;

            if (ReifiedSymbols.ImplicitZeroValueStructOf(creation, constructor) is { } structType)
                RecordZeroValueArgumentTriggers(structType, owner, creation);
        }

        /// <summary>
        /// Reifies, in <paramref name="owner"/>, the open type parameters of the type
        /// arguments <paramref name="defaultedStruct"/>'s zero value reads, when the
        /// owner can take them as a hidden parameter
        /// (<see cref="OwnerCanTakeDescriptorOf"/>). Any other site records nothing: its
        /// zero value reads <c>UnknownType</c> there and reports the fields it leaves
        /// unset.
        /// </summary>
        private void RecordZeroValueArgumentTriggers(
            INamedTypeSymbol defaultedStruct,
            ISymbol owner,
            SyntaxNode site
        )
        {
            // A parameter's default reads no descriptor (see IsDescriptorInScopeAt).
            if (ReifiedSymbols.IsInParameterDefault(site))
                return;

            foreach (var argument in ReadZeroValueArgumentsOf(defaultedStruct))
            {
                if (OwnerCanTakeDescriptorsOf(argument, owner))
                    RecordTypeTrigger(
                        argument,
                        owner,
                        site.GetLocation(),
                        isNewConstraint: false,
                        isZeroValue: true
                    );
            }
        }

        private bool OwnerCanTakeDescriptorsOf(ITypeSymbol argument, ISymbol owner) =>
            ReifiedSymbols
                .CollectTypeParameters(argument)
                .All(tp => OwnerCanTakeDescriptorOf(tp, owner));

        /// <summary>
        /// Whether <paramref name="owner"/> can take <paramref name="parameter"/>'s
        /// descriptor for a zero value: a method that can carry a hidden parameter,
        /// owning a method type parameter or reading its static type's own. A type
        /// parameter owned by a type never qualifies: its descriptor would live in a
        /// slot every construction of the type fills, which a zero value alone does
        /// not justify. A method its group or its export rule out drops the trigger
        /// once the groups are known (<see cref="DropZeroValueTriggersOfClosedMethods"/>).
        /// </summary>
        private bool OwnerCanTakeDescriptorOf(ITypeParameterSymbol parameter, ISymbol owner) =>
            ResolveTypeParameterOwner(parameter, owner) is IMethodSymbol method
            && !CannotCarryHiddenParameter(method);

        /// <summary>
        /// A static constructor, a local function, an operator, a conversion and the
        /// other unreifiable methods take no hidden parameter. A local function with no
        /// type parameters of its own captures the enclosing method's; the ones a local
        /// function declares are not <see cref="ReifiedSymbols.IsDescribable"/>.
        /// </summary>
        private bool CannotCarryHiddenParameter(IMethodSymbol method) =>
            method.MethodKind is MethodKind.StaticConstructor or MethodKind.LocalFunction
            || IsUnreifiableMethod(method, out _);

        /// <summary>
        /// Drops the zero-value triggers (#851) of a method that cannot carry a hidden
        /// parameter for a reason only the complete override/implementation groups
        /// show, or that an <c>[EmitPackage]</c> library exports: their zero value
        /// reads <c>UnknownType</c> and reports MS0001, where a runtime question would
        /// report MS0054.
        /// </summary>
        private void DropZeroValueTriggersOfClosedMethods() =>
            _triggers.RemoveAll(trigger =>
                trigger is { IsZeroValue: true, Owner: IMethodSymbol owner }
                && (
                    IsClosedByGroupOrExport(owner)
                    || IsOutsideReferencedList(owner, trigger.TypeParameter)
                )
            );

        /// <summary>
        /// Whether <paramref name="method"/> is reified only for a zero value (#851), yet
        /// cannot carry a hidden parameter: it passes <c>UnknownType</c> on, and reports
        /// MS0001 where a runtime question would report MS0054.
        /// </summary>
        private bool IsClosedToZeroValueDescriptors(
            IMethodSymbol method,
            IReadOnlyDictionary<ISymbol, HashSet<ITypeParameterSymbol>> reifiedByQuestions
        )
        {
            if (reifiedByQuestions.TryGetValue(method, out var questioned) && questioned.Count > 0)
                return false;

            return TakesNoHiddenParameter(method);
        }

        /// <summary>
        /// Whether <paramref name="method"/> takes no hidden parameter for any reason:
        /// its own kind (<see cref="CannotCarryHiddenParameter"/>), or its group or
        /// export (<see cref="IsClosedByGroupOrExport"/>). Memoized: the propagation
        /// asks at every call edge of every iteration.
        /// </summary>
        private bool TakesNoHiddenParameter(IMethodSymbol method)
        {
            if (_takesNoHiddenParameter.TryGetValue(method, out var known))
                return known;

            var takesNone = CannotCarryHiddenParameter(method) || IsClosedByGroupOrExport(method);

            _takesNoHiddenParameter[method] = takesNone;

            return takesNone;
        }

        /// <summary>
        /// The type parameters of <paramref name="owner"/> that reach its callers: every
        /// reified one, except that a method taking no hidden parameter takes no
        /// descriptor for a zero value, so only its runtime questions reach them (#912).
        /// <c>null</c> when none does.
        /// </summary>
        private HashSet<ITypeParameterSymbol>? TypeParametersReachingCallers(
            ISymbol owner,
            IReadOnlyDictionary<ISymbol, HashSet<ITypeParameterSymbol>> reifiedByOwner,
            IReadOnlyDictionary<ISymbol, HashSet<ITypeParameterSymbol>> reifiedByQuestions
        )
        {
            if (!reifiedByOwner.TryGetValue(owner, out var reified))
                return null;

            var reaching =
                owner is IMethodSymbol method && TakesNoHiddenParameter(method)
                    ? reifiedByQuestions.GetValueOrDefault(owner)
                    : reified;

            return reaching is { Count: > 0 } ? reaching : null;
        }

        /// <summary>
        /// Whether <paramref name="method"/> is exported from the package, or shares an
        /// override/implementation group, transitively, with a member that cannot carry
        /// a hidden parameter: every member of a group takes the same parameters.
        /// </summary>
        private bool IsClosedByGroupOrExport(IMethodSymbol method) =>
            IsExportedFromPackage(method)
            || HasUnreifiableGroupMember(method, out _)
            || Groups.Closed.Contains(method.OriginalDefinition);

        private GroupClassification Groups => _groups ??= ClassifyGroups();

        /// <summary>
        /// The members of every override/implementation group, closed transitively over
        /// <see cref="_groupEdges"/>, that holds a member exported from the package,
        /// that takes no hidden parameter in another assembly, or unable to carry one; and,
        /// for the others, the referenced member whose list their own members declare.
        /// </summary>
        private GroupClassification ClassifyGroups()
        {
            var neighbors = new Dictionary<IMethodSymbol, List<IMethodSymbol>>(
                SymbolEqualityComparer.Default
            );

            foreach (var (member, baseOrIface) in _groupEdges)
            {
                AddNeighbor(neighbors, member.OriginalDefinition, baseOrIface.OriginalDefinition);
                AddNeighbor(neighbors, baseOrIface.OriginalDefinition, member.OriginalDefinition);
            }

            var closed = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);

            var referencedLists = new Dictionary<IMethodSymbol, ReferencedList>(
                SymbolEqualityComparer.Default
            );

            var visited = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);

            foreach (var start in neighbors.Keys)
            {
                if (!visited.Add(start))
                    continue;

                var group = GroupOf(start, neighbors, visited);

                var lists = group
                    .Where(member => !IsDeclaredHere(member))
                    .Select(ReferencedListOf)
                    .OfType<ReferencedList>()
                    .ToList();

                // Two referenced members with different lists leave none to declare.
                var listsDisagree =
                    lists.Count > 1
                    && lists.Any(list => !list.Ordinals.SetEquals(lists[0].Ordinals));

                if (listsDisagree || group.Any(IsClosedGroupMember))
                {
                    closed.UnionWith(group);
                    continue;
                }

                if (lists.Count == 0)
                    continue;

                foreach (var member in group.Where(IsDeclaredHere))
                    referencedLists[member] = lists[0];
            }

            return new GroupClassification(closed, referencedLists);
        }

        private ReferencedList? ReferencedListOf(IMethodSymbol referenced)
        {
            if (_referenced.Of(referenced)?.TypeParametersOf(referenced) is not { } declared)
                return null;

            return new ReferencedList(
                referenced,
                declared.Select(parameter => parameter.Ordinal).ToHashSet()
            );
        }

        /// <summary>
        /// Whether <paramref name="parameter"/> is one of <paramref name="owner"/>'s own
        /// that the referenced member of its group does not take: declaring it would move
        /// the descriptors its callers pass into other slots.
        /// </summary>
        private bool IsOutsideReferencedList(ISymbol owner, ITypeParameterSymbol parameter) =>
            owner is IMethodSymbol method
            && parameter.DeclaringMethod is not null
            && Groups.ReferencedLists.TryGetValue(method, out var list)
            && !list.Ordinals.Contains(parameter.Ordinal);

        private static void AddNeighbor(
            Dictionary<IMethodSymbol, List<IMethodSymbol>> neighbors,
            IMethodSymbol from,
            IMethodSymbol to
        )
        {
            if (!neighbors.TryGetValue(from, out var list))
            {
                list = [];
                neighbors[from] = list;
            }

            list.Add(to);
        }

        private static List<IMethodSymbol> GroupOf(
            IMethodSymbol start,
            Dictionary<IMethodSymbol, List<IMethodSymbol>> neighbors,
            HashSet<IMethodSymbol> visited
        )
        {
            var group = new List<IMethodSymbol> { start };
            var pending = new Stack<IMethodSymbol>([start]);

            while (pending.TryPop(out var current))
            {
                foreach (var next in neighbors[current].Where(visited.Add))
                {
                    group.Add(next);
                    pending.Push(next);
                }
            }

            return group;
        }

        private bool IsClosedGroupMember(IMethodSymbol method) =>
            CannotCarryHiddenParameter(method)
            || IsExportedFromPackage(method)
            || IsReferencedWithoutHiddenParameters(method);

        /// <summary>
        /// A member of another assembly takes the hidden parameters its own build gave
        /// it; one that took none can gain none here.
        /// </summary>
        private bool IsReferencedWithoutHiddenParameters(IMethodSymbol method) =>
            !IsDeclaredHere(method) && _referenced.Of(method.OriginalDefinition) is null;

        private bool IsDeclaredHere(ISymbol symbol) =>
            SymbolEqualityComparer.Default.Equals(symbol.ContainingAssembly, _currentAssembly);

        private static void ReportUnpassedZeroValueDescriptors(
            IMethodSymbol method,
            List<MetanoDiagnostic> diagnostics
        ) =>
            diagnostics.Add(
                new MetanoDiagnostic(
                    MetanoDiagnosticSeverity.Warning,
                    DiagnosticCodes.UnsupportedFeature,
                    $"'{method.ContainingType.Name}.{method.Name}' cannot take hidden "
                        + "type-argument descriptors, so the zero values it reaches leave "
                        + "the fields typed by those arguments null.",
                    method.Locations.FirstOrDefault() ?? Location.None
                )
            );

        /// <summary>
        /// Reports the local functions reified only for a zero value they cannot take.
        /// They are not in <see cref="_allMethods"/>, so the method loop never reaches
        /// them.
        /// </summary>
        private void ReportUnpassedZeroValuesOfLocalFunctions(
            IReadOnlyDictionary<ISymbol, HashSet<ITypeParameterSymbol>> reifiedByOwner,
            IReadOnlyDictionary<ISymbol, HashSet<ITypeParameterSymbol>> reifiedByQuestions,
            List<MetanoDiagnostic> diagnostics
        )
        {
            var closedLocalFunctions = reifiedByOwner
                .Keys.OfType<IMethodSymbol>()
                .Where(method =>
                    method.MethodKind is MethodKind.LocalFunction
                    && IsClosedToZeroValueDescriptors(method, reifiedByQuestions)
                );

            foreach (var localFunction in closedLocalFunctions)
                ReportUnpassedZeroValueDescriptors(localFunction, diagnostics);
        }

        private bool IsExportedFromPackage(IMethodSymbol method) =>
            _isEmitPackage
            && ReifiedSymbols.IsExportedMember(method)
            && method.MethodKind == MethodKind.Ordinary;

        /// <summary>
        /// The type arguments of <paramref name="defaultedStruct"/>, its generic
        /// containers' included (#911), at the positions its fields read a descriptor
        /// from (<see cref="ReifiedSymbols.IsReadByZeroValue"/>), before slot
        /// reification is solved.
        /// </summary>
        private IEnumerable<ITypeSymbol> ReadZeroValueArgumentsOf(INamedTypeSymbol defaultedStruct)
        {
            var read = ZeroValueTypeParametersOf(defaultedStruct);

            return GenericContainers
                .DeclaredParameterArgumentPairsOf(defaultedStruct)
                .Where(pair =>
                    ReifiedSymbols.IsReadByZeroValue(pair.Parameter, pair.Argument, read)
                )
                .Select(pair => pair.Argument);
        }

        private static bool IsInsideLocalFunction(SyntaxNode node) =>
            node.Ancestors().OfType<LocalFunctionStatementSyntax>().Any();

        /// <summary>
        /// The type parameters whose C# default a struct's zero value needs (#851):
        /// those it stores in an instance field (auto-property backing fields
        /// included) and those it passes to a nested struct field that needs them in
        /// turn, its generic containers' included (#911). Memoized per struct
        /// definition; a struct with no type parameters of its own, with no runtime
        /// class (<c>[PlainObject]</c>, <c>[JsTuple]</c>, ambient or imported) or from
        /// another assembly needs none.
        /// </summary>
        private IReadOnlySet<ITypeParameterSymbol> ZeroValueTypeParametersOf(
            INamedTypeSymbol structType
        )
        {
            var definition = structType.OriginalDefinition;

            if (_zeroValueParameters.TryGetValue(definition, out var known))
                return known;

            var needed = new HashSet<ITypeParameterSymbol>(SymbolEqualityComparer.Default);
            _zeroValueParameters[definition] = needed;

            if (definition.TypeParameters.IsEmpty || !IsOwnStructWithRuntimeClass(definition))
                return needed;

            foreach (var field in InstanceFieldsOf(definition))
                needed.UnionWith(FieldZeroValueParametersOf(field.Type, definition));

            return needed;
        }

        /// <summary>
        /// The type parameters each generic struct of this compilation reads a default
        /// from in its zero value (<see cref="ZeroValueTypeParametersOf"/>), in
        /// declaration order, for the structs that read any.
        /// </summary>
        private Dictionary<
            INamedTypeSymbol,
            IReadOnlyList<ITypeParameterSymbol>
        > CollectZeroValueTypeParametersByStruct()
        {
            var result = new Dictionary<INamedTypeSymbol, IReadOnlyList<ITypeParameterSymbol>>(
                SymbolEqualityComparer.Default
            );

            foreach (var type in _allGenericTypes.Where(type => type.IsValueType))
            {
                var needed = ZeroValueTypeParametersOf(type);

                if (needed.Count > 0)
                {
                    result[type.OriginalDefinition] =
                    [
                        .. GenericContainers
                            .DeclaredTypeParametersOf(type.OriginalDefinition)
                            .Where(needed.Contains),
                    ];
                }
            }

            return result;
        }

        private bool IsOwnStructWithRuntimeClass(INamedTypeSymbol definition) =>
            SymbolEqualityComparer.Default.Equals(definition.ContainingAssembly, _currentAssembly)
            && IrTypeRefMapper.IsStructWithRuntimeClass(definition, _target);

        private static IEnumerable<IFieldSymbol> InstanceFieldsOf(INamedTypeSymbol definition) =>
            definition
                .GetMembers()
                .OfType<IFieldSymbol>()
                .Where(field => field is { IsStatic: false, IsConst: false });

        /// <summary>
        /// The type parameters of <paramref name="owner"/> whose default a field of
        /// <paramref name="fieldType"/> needs: the parameter itself, or the ones a
        /// nested generic struct field's arguments are built from at the positions it
        /// reads (<c>Prop&lt;Box&lt;T&gt;&gt;</c> reads <c>T</c> through <c>Box&lt;T&gt;</c>'s
        /// descriptor). A <c>Nullable&lt;T&gt;</c> argument reads none: its default is
        /// <c>null</c>.
        /// </summary>
        private IEnumerable<ITypeParameterSymbol> FieldZeroValueParametersOf(
            ITypeSymbol fieldType,
            INamedTypeSymbol owner
        )
        {
            if (fieldType is ITypeParameterSymbol parameter)
                return IsDeclaredValueParameter(parameter, owner) ? [parameter] : [];

            if (fieldType is not INamedTypeSymbol { IsValueType: true, IsGenericType: true } nested)
                return [];

            return ReadZeroValueArgumentsOf(nested)
                .Where(argument => !argument.IsNullableValueType())
                .SelectMany(ReifiedSymbols.CollectTypeParameters)
                .Where(argument => IsDeclaredValueParameter(argument, owner));
        }

        /// <summary>
        /// Whether <paramref name="parameter"/> is a value-typed parameter that
        /// <paramref name="owner"/>'s declaration declares: its own, or a generic
        /// container's it binds when lowered outside the container (#911).
        /// </summary>
        private static bool IsDeclaredValueParameter(
            ITypeParameterSymbol parameter,
            INamedTypeSymbol owner
        ) =>
            !parameter.IsReferenceType
            && GenericContainers
                .DeclaredTypeParametersOf(owner)
                .Contains(parameter, SymbolEqualityComparer.Default);

        private void RecordTypeTrigger(
            ITypeSymbol? type,
            ISymbol enclosingMember,
            Location location,
            bool isNewConstraint,
            bool isZeroValue = false
        )
        {
            if (type is null)
                return;

            foreach (var tp in ReifiedSymbols.CollectTypeParameters(type))
            {
                if (isNewConstraint)
                    _newConstraintTriggers.Add(tp);

                var owner = ResolveTypeParameterOwner(tp, enclosingMember);
                _triggers.Add(
                    new TriggerSite(
                        owner,
                        tp,
                        enclosingMember,
                        location,
                        isNewConstraint,
                        isZeroValue
                    )
                );
            }
        }

        private static ISymbol? ResolveTypeParameterOwner(
            ITypeParameterSymbol tp,
            ISymbol enclosingMember
        )
        {
            if (tp.DeclaringMethod is { } declaringMethod)
                return declaringMethod.OriginalDefinition;

            if (tp.DeclaringType is { } declaringType)
            {
                var rootMember = ReifiedSymbols.MemberOf(enclosingMember);

                if (rootMember.IsStatic)
                    return rootMember is IMethodSymbol m ? m.OriginalDefinition : rootMember;

                return declaringType.OriginalDefinition;
            }

            return null;
        }

        /// <summary>
        /// <see cref="Propagate"/> over the runtime questions alone, then over every
        /// trigger <paramref name="seeds"/> keeps.
        /// </summary>
        private ReifiedOwners PropagateQuestionsThenZeroValues(
            Func<TriggerSite, bool> seeds,
            IReadOnlySet<IMethodSymbol> selfTyped
        )
        {
            var byQuestions = Propagate(seeds, selfTyped, reifiedByQuestions: null);

            var byOwner = _triggers.Any(trigger => trigger.IsZeroValue)
                ? Propagate(seeds, selfTyped, byQuestions)
                : byQuestions;

            return new ReifiedOwners(byOwner, byQuestions);
        }

        /// <summary>
        /// <see cref="TypeParametersReachingCallers"/> of every owner that has any: the
        /// view of a caller, where a method reified only for a zero value it cannot take
        /// is not reified.
        /// </summary>
        private Dictionary<ISymbol, HashSet<ITypeParameterSymbol>> ReifiedReachingCallers(
            ReifiedOwners reified
        )
        {
            var reachingByOwner = new Dictionary<ISymbol, HashSet<ITypeParameterSymbol>>(
                SymbolEqualityComparer.Default
            );

            foreach (var owner in reified.ByOwner.Keys)
            {
                var reaching = TypeParametersReachingCallers(
                    owner,
                    reified.ByOwner,
                    reified.ByQuestions
                );

                if (reaching is not null)
                    reachingByOwner[owner] = reaching;
            }

            return reachingByOwner;
        }

        /// <summary>
        /// The reified type parameters of each owner: the parameters
        /// <paramref name="seeds"/> keeps among the direct triggers, propagated over
        /// override/interface groups, derived class chains, calls and generic object
        /// creations to a fixpoint. A call to a member of <paramref name="selfTyped"/>
        /// propagates nothing: its self parameter is the receiver class (FR-113). Any other
        /// call propagates what reaches the caller
        /// (<see cref="TypeParametersReachingCallers"/>), judged against
        /// <paramref name="reifiedByQuestions"/>. A <c>null</c> one computes that result:
        /// the run keeps the questions alone, and judges against itself.
        /// </summary>
        private Dictionary<ISymbol, HashSet<ITypeParameterSymbol>> Propagate(
            Func<TriggerSite, bool> seeds,
            IReadOnlySet<IMethodSymbol> selfTyped,
            IReadOnlyDictionary<ISymbol, HashSet<ITypeParameterSymbol>>? reifiedByQuestions
        )
        {
            var reifiedByOwner = new Dictionary<ISymbol, HashSet<ITypeParameterSymbol>>(
                SymbolEqualityComparer.Default
            );

            bool Mark(ISymbol? owner, ITypeParameterSymbol tp)
            {
                if (owner is null)
                    return false;

                if (IsOutsideReferencedList(owner, tp))
                {
                    // Only a runtime question is an error: a zero value reads UnknownType.
                    if (reifiedByQuestions is null)
                        _outsideReferencedList.Add(((IMethodSymbol)owner, tp));

                    return false;
                }

                if (!reifiedByOwner.TryGetValue(owner, out var set))
                {
                    set = new HashSet<ITypeParameterSymbol>(SymbolEqualityComparer.Default);
                    reifiedByOwner[owner] = set;
                }

                return set.Add(tp);
            }

            bool Seeds(TriggerSite trigger) =>
                seeds(trigger) && (reifiedByQuestions is not null || !trigger.IsZeroValue);

            // Seed from direct triggers.
            foreach (var trigger in _triggers.Where(Seeds))
                Mark(trigger.Owner, trigger.TypeParameter);

            // Fixpoint propagation.
            var changed = true;

            while (changed)
            {
                changed = false;

                // 1. Override / interface-implementation groups.
                foreach (var (member, baseOrIface) in _groupEdges)
                {
                    var mOrig = member.OriginalDefinition;
                    var bOrig = baseOrIface.OriginalDefinition;

                    if (!IsDeclaredHere(bOrig))
                    {
                        // The list of a referenced member is fixed by its own build:
                        // an override that can carry one takes all of it, used or not.
                        if (!IsClosedByGroupOrExport(mOrig) && MarkAsDeclaredBy(bOrig, mOrig))
                            changed = true;

                        continue;
                    }

                    for (
                        var i = 0;
                        i < mOrig.TypeParameters.Length && i < bOrig.TypeParameters.Length;
                        i++
                    )
                    {
                        var mTp = mOrig.TypeParameters[i];
                        var bTp = bOrig.TypeParameters[i];

                        if (reifiedByOwner.TryGetValue(mOrig, out var mSet) && mSet.Contains(mTp))
                        {
                            if (Mark(bOrig, bTp))
                                changed = true;
                        }

                        if (reifiedByOwner.TryGetValue(bOrig, out var bSet) && bSet.Contains(bTp))
                        {
                            if (Mark(mOrig, mTp))
                                changed = true;
                        }
                    }
                }

                // 2. Derived class chains.
                foreach (var derivedEdge in _derivedEdges)
                {
                    var baseDef = derivedEdge.BaseType.OriginalDefinition;

                    if (
                        !SymbolEqualityComparer.Default.Equals(
                            baseDef.ContainingAssembly,
                            _currentAssembly
                        )
                    )
                    {
                        continue;
                    }

                    if (!reifiedByOwner.TryGetValue(baseDef, out var baseSet) || baseSet.Count == 0)
                    {
                        continue;
                    }

                    foreach (var arg in derivedEdge.BaseType.TypeArguments)
                    {
                        foreach (var tp in ReifiedSymbols.CollectTypeParameters(arg))
                        {
                            var owner = ResolveTypeParameterOwner(tp, derivedEdge.DerivedType);

                            if (Mark(owner, tp))
                                changed = true;
                        }
                    }
                }

                // 3. Transitive calls & method-group delegates.
                foreach (var call in _callEdges)
                {
                    var calleeDef = call.Callee.OriginalDefinition;

                    if (selfTyped.Contains(calleeDef))
                    {
                        continue;
                    }

                    var calleeSet = IsDeclaredHere(calleeDef)
                        ? TypeParametersReachingCallers(
                            calleeDef,
                            reifiedByOwner,
                            reifiedByQuestions ?? reifiedByOwner
                        )
                        : _referenced.Of(calleeDef)?.TypeParametersOf(calleeDef);

                    if (calleeSet is null)
                    {
                        continue;
                    }

                    foreach (
                        var argument in ReifiedSymbols.ArgumentsBoundTo(call.Callee, calleeSet)
                    )
                    {
                        foreach (var tp in ReifiedSymbols.CollectTypeParameters(argument))
                        {
                            var owner = ResolveTypeParameterOwner(tp, call.Caller);

                            if (Mark(owner, tp))
                                changed = true;
                        }
                    }
                }

                // 4. Generic object creations.
                foreach (var newEdge in _newEdges)
                {
                    var targetDef = newEdge.TargetType.OriginalDefinition;

                    if (
                        !SymbolEqualityComparer.Default.Equals(
                            targetDef.ContainingAssembly,
                            _currentAssembly
                        )
                    )
                    {
                        continue;
                    }

                    if (
                        !reifiedByOwner.TryGetValue(targetDef, out var targetSet)
                        || targetSet.Count == 0
                    )
                    {
                        continue;
                    }

                    foreach (var arg in newEdge.TargetType.TypeArguments)
                    {
                        foreach (var tp in ReifiedSymbols.CollectTypeParameters(arg))
                        {
                            var owner = ResolveTypeParameterOwner(tp, newEdge.Caller);

                            if (Mark(owner, tp))
                                changed = true;
                        }
                    }
                }
            }

            return reifiedByOwner;

            bool MarkAsDeclaredBy(IMethodSymbol referencedBase, IMethodSymbol member)
            {
                if (
                    _referenced.Of(referencedBase)?.TypeParametersOf(referencedBase)
                    is not { } declared
                )
                    return false;

                var marked = false;

                for (var i = 0; i < member.TypeParameters.Length; i++)
                {
                    if (declared.Contains(referencedBase.TypeParameters[i]))
                        marked |= Mark(member, member.TypeParameters[i]);
                }

                return marked;
            }
        }

        public ReifiedTypeAnalysisResult Solve(
            IReadOnlyDictionary<string, string>? typeNamesBySymbol,
            List<MetanoDiagnostic> diagnostics
        )
        {
            DropZeroValueTriggersOfClosedMethods();

            var classifier = new SelfTypedStaticClassifier(
                _triggers,
                _callEdges,
                _newEdges,
                [.. _groupEdges.Select(edge => new GroupEdge(edge.Member, edge.BaseOrIface))],
                _allMethods,
                method => IsUnreifiableMethod(method, out _),
                _currentAssembly,
                _isEmitPackage,
                _target
            );

            var initial = PropagateQuestionsThenZeroValues(_ => true, NoSelfTypedMembers);
            var (selfTyped, forwarders) = classifier.Classify(ReifiedReachingCallers(initial));

            bool OutsideSelfTyped(TriggerSite trigger) =>
                trigger.Owner is not IMethodSymbol owner || !selfTyped.Contains(owner);

            var (reifiedByOwner, reifiedByQuestions) =
                selfTyped.Count > 0
                    ? PropagateQuestionsThenZeroValues(OutsideSelfTyped, selfTyped)
                    : initial;

            // Build final IR descriptors for reified methods and classes, and validate diagnostics.
            var reifiedMethodParams = new Dictionary<
                IMethodSymbol,
                IReadOnlyList<IrReifiedTypeParameter>
            >(SymbolEqualityComparer.Default);
            var staticClassReifiedParams = new Dictionary<
                IMethodSymbol,
                IReadOnlyList<ITypeParameterSymbol>
            >(SymbolEqualityComparer.Default);
            var reifiedClassParams = new Dictionary<
                INamedTypeSymbol,
                IReadOnlyList<IrReifiedTypeParameter>
            >(SymbolEqualityComparer.Default);
            var classSlots = new Dictionary<INamedTypeSymbol, string>(
                SymbolEqualityComparer.Default
            );
            var parameterlessCtors = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);

            foreach (var type in _allGenericTypes)
            {
                if (HasPublicParameterlessCtor(type))
                    parameterlessCtors.Add(type.OriginalDefinition);

                if (
                    reifiedByOwner.TryGetValue(type.OriginalDefinition, out var classSet)
                    && classSet.Count > 0
                )
                {
                    var tsName = ResolveTsClassName(type, typeNamesBySymbol);
                    classSlots[type.OriginalDefinition] = $"$typeArguments${tsName}";

                    var list = new List<IrReifiedTypeParameter>(type.TypeParameters.Length);

                    for (var i = 0; i < type.TypeParameters.Length; i++)
                    {
                        var tp = type.TypeParameters[i];
                        list.Add(new IrReifiedTypeParameter(tp.Name, $"{tp.Name}$type", i, false));
                    }

                    reifiedClassParams[type.OriginalDefinition] = list;

                    // MS0050 for public generic class constructor gaining $typeArgs.
                    if (
                        type.DeclaredAccessibility
                            is Accessibility.Public
                                or Accessibility.Protected
                        && !type.IsAmbient()
                        && !SymbolHelper.HasAttribute(type, "ImportAttribute")
                        && type.Constructors.Any(c =>
                            !c.IsStatic
                            && c.DeclaredAccessibility
                                is Accessibility.Public
                                    or Accessibility.Protected
                        )
                    )
                    {
                        var ctorLoc = type.Constructors.FirstOrDefault(c =>
                                !c.IsStatic && !c.IsImplicitlyDeclared
                            )
                            ?.Locations.FirstOrDefault()
                            ?? type.Locations.FirstOrDefault();

                        if (ctorLoc is not null)
                        {
                            diagnostics.Add(
                                new MetanoDiagnostic(
                                    MetanoDiagnosticSeverity.Warning,
                                    DiagnosticCodes.ReifiedParameterOnInteropSurface,
                                    $"Generic {(type.TypeKind == TypeKind.Struct ? "struct" : "class")} '{type.Name}' gains a hidden '$typeArgs' constructor parameter for reified type arguments; JS callers may pass UnknownType.",
                                    ctorLoc
                                )
                            );
                        }
                    }
                }
            }

            ReportOutsideReferencedList(diagnostics);

            // Check method/function reification, impossibility (MS0054), and interop (MS0050).
            foreach (var method in _allMethods)
            {
                var orig = method.OriginalDefinition;

                if (!reifiedByOwner.TryGetValue(orig, out var methodSet) || methodSet.Count == 0)
                    continue;

                if (IsClosedToZeroValueDescriptors(orig, reifiedByQuestions))
                {
                    _unreifiableSites.Add(orig);
                    ReportUnpassedZeroValueDescriptors(orig, diagnostics);
                    continue;
                }

                if (IsUnreifiableMethod(orig, out var reason))
                {
                    _unreifiableSites.Add(orig);
                    ReportUnreifiableTriggers(orig, reason, diagnostics);
                    continue;
                }

                // Check if any member in override/impl group is unreifiable or from referenced package.
                if (HasUnreifiableGroupMember(orig, out var groupReason))
                {
                    _unreifiableSites.Add(orig);
                    ReportUnreifiableTriggers(orig, groupReason, diagnostics);
                    continue;
                }

                // W5-5d: public member in an [EmitPackage] library reports MS0054.
                if (IsExportedFromPackage(orig))
                {
                    _unreifiableSites.Add(orig);
                    var loc = _triggers
                        .FirstOrDefault(t => SymbolEqualityComparer.Default.Equals(t.Owner, orig))
                        ?.Location
                        ?? orig.Locations.FirstOrDefault()
                        ?? Location.None;
                    diagnostics.Add(
                        new MetanoDiagnostic(
                            MetanoDiagnosticSeverity.Error,
                            DiagnosticCodes.UnreifiableTypeParameter,
                            $"Public member '{orig.ContainingType.Name}.{orig.Name}' in an [EmitPackage] library cannot carry a hidden reified type parameter in 3.0; make it internal/private or pass an explicit descriptor.",
                            loc
                        )
                    );
                    continue;
                }

                var orderedTps = new List<ITypeParameterSymbol>();
                var staticClassTps = new List<ITypeParameterSymbol>();

                if (orig.IsStatic && orig.ContainingType.IsGenericType)
                {
                    foreach (var ctp in orig.ContainingType.OriginalDefinition.TypeParameters)
                    {
                        if (methodSet.Contains(ctp))
                        {
                            orderedTps.Add(ctp);
                            staticClassTps.Add(ctp);
                        }
                    }
                }

                foreach (var mtp in orig.TypeParameters)
                {
                    if (methodSet.Contains(mtp))
                        orderedTps.Add(mtp);
                }

                if (orderedTps.Count == 0)
                    continue;

                if (staticClassTps.Count > 0)
                    staticClassReifiedParams[orig] = staticClassTps;

                var hasParams = orig.Parameters.Length > 0 && orig.Parameters[^1].IsParams;
                var nonParamsCount = hasParams
                    ? orig.Parameters.Length - 1
                    : orig.Parameters.Length;

                // The function lifted from an extension block's instance member declares
                // the block's receiver first.
                var liftedReceiverCount = orig
                    is { IsStatic: false, ContainingType.IsExtension: true }
                    ? 1
                    : 0;

                var hasOptionalPreceding = orig
                    .Parameters.Take(nonParamsCount)
                    .Any(p => p.IsOptional);

                var reifiedList = new List<IrReifiedTypeParameter>(orderedTps.Count);

                for (var i = 0; i < orderedTps.Count; i++)
                {
                    reifiedList.Add(
                        new IrReifiedTypeParameter(
                            orderedTps[i].Name,
                            $"{orderedTps[i].Name}$type",
                            liftedReceiverCount + nonParamsCount + i,
                            hasOptionalPreceding
                        )
                    );
                }

                reifiedMethodParams[orig] = reifiedList;

                // MS0050 on interop surfaces (once per member).
                if (IsInteropSurface(orig))
                {
                    var loc = orig.Locations.FirstOrDefault() ?? Location.None;
                    diagnostics.Add(
                        new MetanoDiagnostic(
                            MetanoDiagnosticSeverity.Warning,
                            DiagnosticCodes.ReifiedParameterOnInteropSurface,
                            $"Member '{orig.ContainingType.Name}.{orig.Name}' gains hidden reified type parameter(s) ({string.Join(", ", reifiedList.Select(r => r.HiddenParameterName))}); JS callers may pass UnknownType.",
                            loc
                        )
                    );
                }
            }

            ReportUnpassedZeroValuesOfLocalFunctions(
                reifiedByOwner,
                reifiedByQuestions,
                diagnostics
            );

            // Check static fields/properties on generic classes that cannot carry hidden params.
            foreach (var trigger in _triggers)
            {
                if (
                    trigger.Owner is IFieldSymbol or IPropertySymbol
                    && trigger.Owner.IsStatic
                    && !SymbolEqualityComparer.Default.Equals(
                        trigger.Owner,
                        trigger.EnclosingMember
                    )
                )
                {
                    _unreifiableSites.Add(trigger.Owner);
                    diagnostics.Add(
                        new MetanoDiagnostic(
                            MetanoDiagnosticSeverity.Error,
                            DiagnosticCodes.UnreifiableTypeParameter,
                            $"Static member '{trigger.Owner.Name}' on a generic class cannot carry a hidden type parameter for '{trigger.TypeParameter.Name}'.",
                            trigger.Location
                        )
                    );
                }
            }

            ReportUnknownReferencedDescriptors(diagnostics);
            classifier.ReportCallSites(selfTyped, reifiedClassParams, diagnostics);
            classifier.ReportHidingStatics(selfTyped, diagnostics);

            // W5-5j: check new T() call sites with concrete types that lack `create`.
            ValidateNewConstraintCallSites(reifiedByOwner, diagnostics);

            // W5-9 R4: check reified call/new sites whose type arguments have no descriptor.
            ValidateReifiedCallSiteDescriptors(
                reifiedMethodParams,
                reifiedClassParams,
                diagnostics
            );

            return new ReifiedTypeAnalysisResult(
                isEnabled: true,
                reifiedMethodParams: reifiedMethodParams,
                reifiedClassParams: reifiedClassParams,
                classSlots: classSlots,
                parameterlessCtors: parameterlessCtors,
                unreifiableMembers: _unreifiableSites,
                staticClassReifiedParams: staticClassReifiedParams
            )
            {
                UndescribableArguments = _undescribableArguments,
                Referenced = _referenced.FreezeReachableFrom(
                    _compilation,
                    _groupEdges.Select(edge => edge.BaseOrIface)
                ),
                ZeroValueParameters = CollectZeroValueTypeParametersByStruct(),
                SelfTyped = new SelfTypedMembers(
                    selfTyped,
                    forwarders,
                    reifiedClassParams.Keys.ToHashSet<INamedTypeSymbol>(
                        SymbolEqualityComparer.Default
                    ),
                    _currentAssembly,
                    _target
                ),
            };
        }

        /// <summary>
        /// Reports <c>MS0054</c> once per method of another package whose hidden
        /// parameters cannot be told, so its calls pass none.
        /// </summary>
        private void ReportUnknownReferencedDescriptors(List<MetanoDiagnostic> diagnostics)
        {
            var unknownCalls = _callEdges
                .Where(call => _referenced.IsUnknown(call.Callee.OriginalDefinition))
                .GroupBy(call => call.Callee.OriginalDefinition, SymbolEqualityComparer.Default);

            foreach (var calls in unknownCalls)
            {
                var first = calls.First();
                var callee = first.Callee.OriginalDefinition;

                diagnostics.Add(
                    new MetanoDiagnostic(
                        MetanoDiagnosticSeverity.Warning,
                        DiagnosticCodes.UnreifiableTypeParameter,
                        $"'{callee.ContainingType.Name}.{callee.Name}' is a non-public generic of a "
                            + "package referenced without its sources: whether it takes hidden "
                            + "type-argument descriptors cannot be told, so its calls pass none. "
                            + "Reference the project instead.",
                        first.Location
                    )
                );
            }
        }

        private void ValidateReifiedCallSiteDescriptors(
            Dictionary<IMethodSymbol, IReadOnlyList<IrReifiedTypeParameter>> reifiedMethodParams,
            Dictionary<INamedTypeSymbol, IReadOnlyList<IrReifiedTypeParameter>> reifiedClassParams,
            List<MetanoDiagnostic> diagnostics
        )
        {
            foreach (var call in _callEdges)
            {
                var calleeDef = call.Callee.OriginalDefinition;

                var reifiedParams = reifiedMethodParams.OwnElseReferenced(calleeDef, definition =>
                    _referenced.Of(definition)?.Parameters
                );

                if (reifiedParams.Count == 0)
                    continue;

                var reifiedNames = new HashSet<string>(
                    reifiedParams.Select(p => p.Name),
                    StringComparer.Ordinal
                );

                for (
                    var i = 0;
                    i < calleeDef.TypeParameters.Length && i < call.Callee.TypeArguments.Length;
                    i++
                )
                {
                    if (!reifiedNames.Contains(calleeDef.TypeParameters[i].Name))
                        continue;

                    ReportIfUndescribableReifiedArg(
                        call.Callee.TypeArguments[i],
                        call.Location,
                        diagnostics
                    );
                }

                if (calleeDef.IsStatic && call.Callee.ContainingType is { } containing)
                {
                    var containingDef = containing.OriginalDefinition;

                    for (
                        var i = 0;
                        i < containingDef.TypeParameters.Length
                            && i < containing.TypeArguments.Length;
                        i++
                    )
                    {
                        if (!reifiedNames.Contains(containingDef.TypeParameters[i].Name))
                            continue;

                        ReportIfUndescribableReifiedArg(
                            containing.TypeArguments[i],
                            call.Location,
                            diagnostics
                        );
                    }
                }
            }

            foreach (var ne in _newEdges)
            {
                var targetDef = ne.TargetType.OriginalDefinition;

                if (!reifiedClassParams.ContainsKey(targetDef))
                    continue;

                foreach (var arg in ne.TargetType.TypeArguments)
                    ReportIfUndescribableReifiedArg(arg, ne.Location, diagnostics);
            }
        }

        private void ReportIfUndescribableReifiedArg(
            ITypeSymbol arg,
            Location location,
            List<MetanoDiagnostic> diagnostics
        )
        {
            if (arg is ITypeParameterSymbol || HasRuntimeDescriptor(arg))
                return;

            if (
                location.SourceTree?.FilePath is { } path
                && path.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase)
            )
                return;

            _undescribableArguments.Add(arg, location);

            diagnostics.Add(
                new MetanoDiagnostic(
                    MetanoDiagnosticSeverity.Warning,
                    DiagnosticCodes.UnsupportedFeature,
                    $"Type '{arg.ToDisplayString()}' has no runtime type descriptor and cannot be tested at runtime; passing it to a reified type parameter will throw NotSupportedException if tested.",
                    location
                )
            );
        }

        private bool HasRuntimeDescriptor(ITypeSymbol type)
        {
            if (type.SpecialType == SpecialType.System_Object)
                return true;

            if (type is ITypeParameterSymbol)
                return true;

            if (type is IArrayTypeSymbol or { TypeKind: TypeKind.Delegate })
                return false;

            if (type is not INamedTypeSymbol named)
                return false;

            if (named.IsTupleType)
                return false;

            if (named.IsNullableValueType())
                return named.TypeArguments.Length == 1
                    && HasRuntimeDescriptor(named.TypeArguments[0]);

            if (IsPrimitiveWithDescriptor(named))
                return true;

            if (Extraction.CollectionKindResolver.KindOf(named) is { } kind)
                return kind
                    is not (IrCollectionKind.KeyCollection or IrCollectionKind.ValueCollection);

            if (IsMappedBclException(named))
                return true;

            if (IsRuntimeDeclaredInterface(named))
                return true;

            if (
                SymbolHelper.HasAttribute(named, "PlainObjectAttribute")
                && named.TypeArguments.Length > 0
            )
                return false;

            if (
                SymbolHelper.HasAttribute(named, "JsTupleAttribute")
                || SymbolHelper.HasAttribute(named, "BrandedAttribute")
                || named.IsAmbient()
                || SymbolHelper.HasAttribute(named, "ImportAttribute")
            )
                return false;

            var def = named.OriginalDefinition;

            var isCurrentAssembly = SymbolEqualityComparer.Default.Equals(
                def.ContainingAssembly,
                _currentAssembly
            );

            var wide = isCurrentAssembly
                ? _assemblyWideTranspile
                : SymbolHelper.HasTranspileAssembly(def.ContainingAssembly);

            return SymbolHelper.IsTranspilable(def, wide, def.ContainingAssembly)
                && !SymbolHelper.HasIgnore(def, _target);
        }

        /// <summary>
        /// An interface the target runtime declares with its descriptor (FR-111); Dart
        /// declares none.
        /// </summary>
        private bool IsRuntimeDeclaredInterface(INamedTypeSymbol named) =>
            _target is not TargetLanguage.Dart
            && BclExportReader.IsRuntimeDeclaredInterface(named, _compilation);

        private static bool IsPrimitiveWithDescriptor(INamedTypeSymbol named) =>
            named.SpecialType switch
            {
                SpecialType.System_Boolean
                or SpecialType.System_Byte
                or SpecialType.System_SByte
                or SpecialType.System_Int16
                or SpecialType.System_UInt16
                or SpecialType.System_Int32
                or SpecialType.System_UInt32
                or SpecialType.System_Int64
                or SpecialType.System_UInt64
                or SpecialType.System_Single
                or SpecialType.System_Double
                or SpecialType.System_Decimal
                or SpecialType.System_Char
                or SpecialType.System_String => true,
                _ => named.ToDisplayString()
                    is "System.Numerics.BigInteger"
                        or "System.Guid"
                        or "System.DateTime"
                        or "System.DateTimeOffset"
                        or "System.DateOnly"
                        or "System.TimeOnly"
                        or "System.TimeSpan",
            };

        private static bool IsMappedBclException(INamedTypeSymbol named)
        {
            if (named.ContainingNamespace?.ToDisplayString() != "System")
                return false;

            return named.Name
                is "Exception"
                    or "SystemException"
                    or "ArgumentException"
                    or "ArgumentNullException"
                    or "ArgumentOutOfRangeException"
                    or "InvalidOperationException"
                    or "NotSupportedException"
                    or "NotImplementedException"
                    or "NullReferenceException"
                    or "IndexOutOfRangeException"
                    or "KeyNotFoundException"
                    or "FormatException"
                    or "OverflowException"
                    or "TimeoutException"
                    or "UnauthorizedAccessException";
        }

        private void ValidateNewConstraintCallSites(
            IReadOnlyDictionary<ISymbol, HashSet<ITypeParameterSymbol>> reifiedByOwner,
            List<MetanoDiagnostic> diagnostics
        )
        {
            if (_newConstraintTriggers.Count == 0)
                return;

            foreach (var call in _callEdges)
            {
                var calleeDef = call.Callee.OriginalDefinition;

                for (
                    var i = 0;
                    i < calleeDef.TypeParameters.Length && i < call.Callee.TypeArguments.Length;
                    i++
                )
                {
                    var tp = calleeDef.TypeParameters[i];

                    if (!_newConstraintTriggers.Contains(tp))
                        continue;

                    var arg = call.Callee.TypeArguments[i];

                    if (arg is ITypeParameterSymbol)
                        continue;

                    if (!HasRuntimeCreate(arg))
                    {
                        diagnostics.Add(
                            new MetanoDiagnostic(
                                MetanoDiagnosticSeverity.Error,
                                DiagnosticCodes.UnsupportedFeature,
                                $"Type '{arg.ToDisplayString()}' has no 'create' factory on its runtime descriptor and cannot be constructed via 'new {tp.Name}()'.",
                                call.Location
                            )
                        );
                    }
                }
            }
        }

        private bool HasRuntimeCreate(ITypeSymbol type)
        {
            if (type.IsValueType)
                return true;

            if (type is INamedTypeSymbol named)
            {
                if (Extraction.CollectionKindResolver.KindOf(named) is not null)
                    return true;

                if (
                    named.TypeKind is TypeKind.Interface or TypeKind.Delegate
                    || named.IsAbstract
                    || SymbolHelper.HasAttribute(named, "PlainObjectAttribute")
                    || named.IsAmbient()
                    || SymbolHelper.HasAttribute(named, "ImportAttribute")
                    || !SymbolHelper.IsTranspilable(
                        named.OriginalDefinition,
                        _assemblyWideTranspile,
                        _currentAssembly
                    )
                )
                {
                    return false;
                }

                return HasPublicParameterlessCtor(named.OriginalDefinition);
            }

            return false;
        }

        private static bool HasPublicParameterlessCtor(INamedTypeSymbol type)
        {
            if (type.IsValueType)
                return true;

            if (type.IsAbstract || type.TypeKind != TypeKind.Class)
                return false;

            return type.InstanceConstructors.Any(c =>
                c.Parameters.Length == 0
                && c.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal
            );
        }

        private bool IsUnreifiableMethod(IMethodSymbol method, out string reason)
        {
            if (
                SymbolHelper.HasAttribute(method, "EmitAttribute")
                || SymbolHelper.HasAttribute(method, "ImportAttribute")
            )
            {
                reason = "an [Emit] or [Import] extern method";
                return true;
            }

            if (SymbolHelper.HasExternal(method) || method.ContainingType.IsAmbient())
            {
                reason = "an [External] interface or type member";
                return true;
            }

            if (SymbolHelper.HasAttribute(method, "ModuleEntryPointAttribute"))
            {
                reason = "a [ModuleEntryPoint] method";
                return true;
            }

            if (method.MethodKind is MethodKind.UserDefinedOperator or MethodKind.Conversion)
            {
                reason = "an operator";
                return true;
            }

            if (
                SymbolHelper.HasAttribute(method, "QueryableAttribute")
                || method.Parameters.Any(p => SymbolHelper.HasAttribute(p, "QueryableAttribute"))
            )
            {
                reason = "a [Queryable] method";
                return true;
            }

            if (
                method.MethodKind == MethodKind.AnonymousFunction
                && SymbolHelper.HasAttribute(method.ContainingType, "JsCallableAttribute")
            )
            {
                reason = "a [JsCallable] body";
                return true;
            }

            reason = "";
            return false;
        }

        private bool HasUnreifiableGroupMember(IMethodSymbol method, out string reason)
        {
            foreach (var (member, baseOrIface) in _groupEdges)
            {
                if (
                    !SymbolEqualityComparer.Default.Equals(member.OriginalDefinition, method)
                    && !SymbolEqualityComparer.Default.Equals(
                        baseOrIface.OriginalDefinition,
                        method
                    )
                )
                {
                    continue;
                }

                var other = SymbolEqualityComparer.Default.Equals(member.OriginalDefinition, method)
                    ? baseOrIface.OriginalDefinition
                    : member.OriginalDefinition;

                if (IsReferencedWithoutHiddenParameters(other))
                {
                    reason =
                        $"an override/implementation group with referenced-package member '{other.ContainingType.Name}.{other.Name}'";
                    return true;
                }

                if (IsUnreifiableMethod(other, out var otherReason))
                {
                    reason = $"an override/implementation group containing {otherReason}";
                    return true;
                }
            }

            reason = "";
            return false;
        }

        private void ReportOutsideReferencedList(List<MetanoDiagnostic> diagnostics)
        {
            var rejectedByOwner = _outsideReferencedList.GroupBy<
                (IMethodSymbol Owner, ITypeParameterSymbol Parameter),
                IMethodSymbol
            >(rejected => rejected.Owner, ReferencedReificationFacts.KeyComparer);

            foreach (var rejected in rejectedByOwner)
            {
                var referenced = Groups.ReferencedLists[rejected.Key].Member;

                var parameters = rejected
                    .Select(entry => entry.Parameter)
                    .ToHashSet<ITypeParameterSymbol>(SymbolEqualityComparer.Default);

                ReportUnreifiableTriggers(
                    rejected.Key,
                    "an override/implementation group with referenced-package member "
                        + $"'{referenced.ContainingType.Name}.{referenced.Name}'",
                    diagnostics,
                    parameters.Contains
                );
            }
        }

        private void ReportUnreifiableTriggers(
            IMethodSymbol owner,
            string reason,
            List<MetanoDiagnostic> diagnostics,
            Func<ITypeParameterSymbol, bool>? reports = null
        )
        {
            var matched = false;

            foreach (var trigger in _triggers)
            {
                if (
                    !SymbolEqualityComparer.Default.Equals(trigger.Owner, owner)
                    || reports?.Invoke(trigger.TypeParameter) == false
                )
                    continue;

                matched = true;
                diagnostics.Add(
                    new MetanoDiagnostic(
                        MetanoDiagnosticSeverity.Error,
                        DiagnosticCodes.UnreifiableTypeParameter,
                        $"Type parameter '{trigger.TypeParameter.Name}' cannot be reified inside {reason}.",
                        trigger.Location
                    )
                );
            }

            if (!matched)
            {
                var loc = owner.Locations.FirstOrDefault() ?? Location.None;
                diagnostics.Add(
                    new MetanoDiagnostic(
                        MetanoDiagnosticSeverity.Error,
                        DiagnosticCodes.UnreifiableTypeParameter,
                        $"Member '{owner.ContainingType.Name}.{owner.Name}' cannot carry a hidden reified type parameter because it is {reason}.",
                        loc
                    )
                );
            }
        }

        private bool IsInteropSurface(IMethodSymbol method)
        {
            if (_jsCallableConversions.Contains(method))
                return true;

            if (SymbolHelper.HasAttribute(method.ContainingType, "ExportedAsModuleAttribute"))
                return method.DeclaredAccessibility is Accessibility.Public;

            if (SymbolHelper.HasAttribute(method.ContainingType, "JsxComponentBuilderAttribute"))
                return true;

            return false;
        }

        private string ResolveTsClassName(
            INamedTypeSymbol type,
            IReadOnlyDictionary<string, string>? typeNamesBySymbol
        )
        {
            var key = type.GetCrossAssemblyOriginKey();

            if (typeNamesBySymbol is not null && typeNamesBySymbol.TryGetValue(key, out var mapped))
                return mapped;

            return SymbolHelper.GetNameOverride(type, _target) ?? type.Name;
        }

        private sealed record ReferencedList(IMethodSymbol Member, IReadOnlySet<int> Ordinals);

        private sealed record GroupClassification(
            IReadOnlySet<IMethodSymbol> Closed,
            IReadOnlyDictionary<IMethodSymbol, ReferencedList> ReferencedLists
        );

        private sealed record DerivedEdge(INamedTypeSymbol DerivedType, INamedTypeSymbol BaseType);

        private sealed record ReifiedOwners(
            IReadOnlyDictionary<ISymbol, HashSet<ITypeParameterSymbol>> ByOwner,
            IReadOnlyDictionary<ISymbol, HashSet<ITypeParameterSymbol>> ByQuestions
        );
    }
}

/// <summary>
/// Immutable result of <see cref="ReifiedTypeParameterAnalysis"/> consumed by
/// extraction and target bridges.
/// </summary>
public sealed class ReifiedTypeAnalysisResult
{
    private readonly IReadOnlyDictionary<
        IMethodSymbol,
        IReadOnlyList<IrReifiedTypeParameter>
    > _reifiedMethodParams;
    private readonly IReadOnlyDictionary<
        INamedTypeSymbol,
        IReadOnlyList<IrReifiedTypeParameter>
    > _reifiedClassParams;
    private readonly IReadOnlyDictionary<INamedTypeSymbol, string> _classSlots;
    private readonly IReadOnlySet<INamedTypeSymbol> _parameterlessCtors;
    private readonly IReadOnlySet<ISymbol> _unreifiableMembers;
    private readonly IReadOnlyDictionary<
        IMethodSymbol,
        IReadOnlyList<ITypeParameterSymbol>
    > _staticClassReifiedParams;
    private readonly IReadOnlySet<INamedTypeSymbol> _slotHierarchyRoots;

    public ReifiedTypeAnalysisResult(
        bool isEnabled,
        IReadOnlyDictionary<
            IMethodSymbol,
            IReadOnlyList<IrReifiedTypeParameter>
        > reifiedMethodParams,
        IReadOnlyDictionary<
            INamedTypeSymbol,
            IReadOnlyList<IrReifiedTypeParameter>
        > reifiedClassParams,
        IReadOnlyDictionary<INamedTypeSymbol, string> classSlots,
        IReadOnlySet<INamedTypeSymbol> parameterlessCtors,
        IReadOnlySet<ISymbol> unreifiableMembers,
        IReadOnlyDictionary<
            IMethodSymbol,
            IReadOnlyList<ITypeParameterSymbol>
        > staticClassReifiedParams
    )
    {
        IsEnabled = isEnabled;
        _reifiedMethodParams = reifiedMethodParams;
        _reifiedClassParams = reifiedClassParams;
        _classSlots = classSlots;
        _slotHierarchyRoots = SelfAndAncestorsOf(classSlots.Keys);
        _parameterlessCtors = parameterlessCtors;
        _unreifiableMembers = unreifiableMembers;
        _staticClassReifiedParams = staticClassReifiedParams;
    }

    public bool IsEnabled { get; }

    /// <summary>The undescribable reified type arguments this phase reported.</summary>
    public UndescribableArgumentReports UndescribableArguments { get; init; } =
        UndescribableArgumentReports.None;

    /// <summary>
    /// The type parameters each generic struct of this compilation reads a default
    /// from in its zero value (#851), in declaration order. Only <c>$default</c>
    /// takes them; the struct's construction does not.
    /// </summary>
    public IReadOnlyDictionary<
        INamedTypeSymbol,
        IReadOnlyList<ITypeParameterSymbol>
    > ZeroValueParameters { get; init; } =
        new Dictionary<INamedTypeSymbol, IReadOnlyList<ITypeParameterSymbol>>(
            SymbolEqualityComparer.Default
        );

    /// <summary>The hidden parameters of methods of referenced packages.</summary>
    internal ReferencedReificationFacts Referenced { get; init; } =
        ReferencedReificationFacts.Empty;

    /// <summary>The self-typed static members of the compilation (FR-113).</summary>
    public SelfTypedMembers SelfTyped { get; init; } = SelfTypedMembers.None;

    /// <summary>
    /// The type parameters <paramref name="type"/>'s zero value reads a default from
    /// (<see cref="ZeroValueParameters"/>), or none.
    /// </summary>
    public IReadOnlyList<ITypeParameterSymbol> ZeroValueTypeParametersOf(INamedTypeSymbol type) =>
        ZeroValueParameters.TryGetValue(type.OriginalDefinition, out var list) ? list : [];

    /// <summary>
    /// Whether <paramref name="type"/> is reified for a runtime question: every
    /// construction fills its type-argument slot.
    /// </summary>
    public bool IsSlotReified(INamedTypeSymbol type) => TypeArgumentSlotOf(type) is not null;

    /// <summary>
    /// Whether <paramref name="type"/>, or a class of this compilation deriving from it,
    /// is slot-reified: its instances may differ only in the type arguments they carry.
    /// </summary>
    public bool IsSlotReifiedInHierarchy(INamedTypeSymbol type) =>
        _slotHierarchyRoots.Contains(type.OriginalDefinition);

    /// <summary>
    /// Whether the struct's <c>$default</c> takes its type arguments: a slot-reified
    /// struct always does, and so does one whose zero value reads a type argument's
    /// default (#851).
    /// </summary>
    public bool ZeroValueTakesTypeArguments(INamedTypeSymbol structType) =>
        IsSlotReified(structType) || ZeroValueTypeParametersOf(structType).Count > 0;

    /// <summary>
    /// Whether <paramref name="structType"/>'s zero value is built by its
    /// <c>$default</c> factory, not by its construction: the struct declares a
    /// constructor (#802), or its zero value reads a type argument's default (#851).
    /// </summary>
    public bool BuildsZeroValueThroughFactory(
        INamedTypeSymbol structType,
        TargetLanguage? target
    ) =>
        IrTypeRefMapper.HasZeroValueFactory(structType, target)
        || ZeroValueTypeParametersOf(structType).Count > 0;

    /// <summary>
    /// For each type argument of <paramref name="structType"/>, its generic
    /// containers' first (<see cref="GenericContainers.DeclaredTypeArgumentsOf"/>,
    /// #911), whether its <c>$default</c> reads that argument's descriptor: every
    /// position of its own of a slot-reified struct, as its construction does, and
    /// the positions its zero value reads
    /// (<see cref="ReifiedSymbols.IsReadByZeroValue"/>). Empty when <c>$default</c>
    /// takes none.
    /// </summary>
    public IReadOnlyList<bool> ZeroValueArgumentPositionsOf(INamedTypeSymbol structType)
    {
        if (!ZeroValueTakesTypeArguments(structType))
            return [];

        var read = ZeroValueTypeParametersOf(structType);
        var containerArity = GenericContainers.ContainerArityOf(structType);
        var isSlotReified = IsSlotReified(structType);

        bool IsReadAt((ITypeParameterSymbol Parameter, ITypeSymbol Argument) pair, int position) =>
            (isSlotReified && position >= containerArity)
            || ReifiedSymbols.IsReadByZeroValue(pair.Parameter, pair.Argument, read);

        return [.. GenericContainers.DeclaredParameterArgumentPairsOf(structType).Select(IsReadAt)];
    }

    /// <summary>
    /// The type arguments <paramref name="structType"/>'s <c>$default</c> reads
    /// descriptors of (<see cref="ZeroValueArgumentPositionsOf"/>).
    /// </summary>
    public IReadOnlyList<ITypeSymbol> ZeroValueArgumentsOf(INamedTypeSymbol structType)
    {
        var positions = ZeroValueArgumentPositionsOf(structType);

        if (positions.Count == 0)
            return [];

        return
        [
            .. GenericContainers.DeclaredTypeArgumentsOf(structType).Where((_, i) => positions[i]),
        ];
    }

    /// <summary>
    /// The type arguments <c>$default</c> of <paramref name="structType"/> takes, one
    /// per type parameter, its generic containers' first: <paramref name="mapType"/>
    /// of each argument it reads (<see cref="ZeroValueArgumentPositionsOf"/>), and an
    /// <see cref="IrUnknownTypeRef"/> at every other position. <c>null</c> when it
    /// takes none, or reads no described argument.
    /// </summary>
    public IReadOnlyList<IrTypeRef>? TypeArgumentsForZeroValue(
        INamedTypeSymbol structType,
        Func<ITypeSymbol, IrTypeRef> mapType
    )
    {
        var positions = ZeroValueArgumentPositionsOf(structType);

        if (positions.Count == 0)
            return null;

        var args = GenericContainers
            .DeclaredTypeArgumentsOf(structType)
            .Select((argument, i) => positions[i] ? mapType(argument) : new IrUnknownTypeRef())
            .ToList();

        // A slot-reified struct's zero value stores its slot: it takes the tuple
        // even when no argument is described.
        if (IsSlotReified(structType))
            return args;

        return args.Any(arg => arg is not IrUnknownTypeRef) ? args : null;
    }

    /// <summary>
    /// The hash of what a call or construction site reads from this result: which
    /// hidden type arguments it passes, and to what. The facts come from bodies, so
    /// no declaration or signature key moves with them, and an incremental cache has
    /// to fold this in.
    /// </summary>
    public string Fingerprint()
    {
        var entries = Entries("method", _reifiedMethodParams, list => string.Join(",", list))
            .Concat(Entries("class", _reifiedClassParams, list => string.Join(",", list)))
            .Concat(Entries("slot", _classSlots, slot => slot))
            .Concat(Entries("static-class", _staticClassReifiedParams, NamesOf))
            .Concat(Entries("zero", ZeroValueParameters, NamesOf))
            .Concat(_parameterlessCtors.Select(type => $"ctor:{KeyOf(type)}"))
            .Concat(_unreifiableMembers.Select(member => $"unreifiable:{KeyOf(member)}"))
            .Concat(SelfTyped.Members.Select(method => $"self:{KeyOf(method)}"))
            .Concat(SelfTyped.Forwarding.Select(method => $"forwards:{KeyOf(method)}"))
            .Concat(Entries("referenced", Referenced.Methods, Describe))
            .Order(StringComparer.Ordinal);

        var bytes = Encoding.UTF8.GetBytes(string.Join("\n", entries));

        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    public bool IsUnreifiable(ISymbol member) =>
        _unreifiableMembers.Contains(member.OriginalDefinition);

    public IReadOnlyList<IrReifiedTypeParameter> ReifiedParametersOf(IMethodSymbol method) =>
        _reifiedMethodParams.OwnElseReferenced(DefinitionCalledBy(method), definition =>
            Referenced.Of(definition)?.Parameters
        );

    public IReadOnlyList<IrReifiedTypeParameter> ReifiedParametersOf(INamedTypeSymbol type) =>
        _reifiedClassParams.TryGetValue(type.OriginalDefinition, out var list) ? list : [];

    /// <summary>
    /// The type parameters of its generic static class that <paramref name="method"/>
    /// takes a descriptor of.
    /// </summary>
    public IReadOnlyList<ITypeParameterSymbol> StaticClassParametersOf(IMethodSymbol method) =>
        _staticClassReifiedParams.OwnElseReferenced(DefinitionCalledBy(method), definition =>
            Referenced.Of(definition)?.StaticClassParametersOf(definition)
        );

    /// <summary>
    /// What this compilation's <paramref name="definition"/> takes, for a consumer of it;
    /// <c>null</c> when it takes none.
    /// </summary>
    internal ReferencedReification? OwnReificationOf(IMethodSymbol definition)
    {
        if (
            !_reifiedMethodParams.TryGetValue(definition, out var parameters)
            || parameters.Count == 0
        )
            return null;

        var staticClassParameters = _staticClassReifiedParams.GetValueOrDefault(definition) ?? [];

        return new ReferencedReification(
            parameters,
            [.. staticClassParameters.Select(parameter => parameter.Ordinal)]
        );
    }

    internal IEnumerable<KeyValuePair<IMethodSymbol, ReferencedReification>> OwnReifications(
        Func<IMethodSymbol, bool> isAskedFor
    )
    {
        foreach (var method in _reifiedMethodParams.Keys.Where(isAskedFor))
        {
            if (OwnReificationOf(method) is { } reification)
                yield return KeyValuePair.Create(method, reification);
        }
    }

    public string? TypeArgumentSlotOf(INamedTypeSymbol type) =>
        _classSlots.TryGetValue(type.OriginalDefinition, out var slot) ? slot : null;

    public bool HasParameterlessCtor(INamedTypeSymbol type) =>
        _parameterlessCtors.Contains(type.OriginalDefinition);

    public IReadOnlyList<IrTypeRef>? ReifiedTypeArgumentsForCall(
        IMethodSymbol callee,
        Func<ITypeSymbol, IrTypeRef> mapType
    ) =>
        ReifiedTypeArgumentSymbolsForCall(callee) is { } symbols
            ? [.. symbols.Select(mapType)]
            : null;

    /// <summary>
    /// The type arguments a call to <paramref name="callee"/> binds to its hidden reified
    /// parameters, in parameter order: the containing type's reified parameters of a
    /// static member first, then the method's own. <c>null</c> when it passes none.
    /// </summary>
    public IReadOnlyList<ITypeSymbol>? ReifiedTypeArgumentSymbolsForCall(IMethodSymbol callee)
    {
        var called = CalledDeclaration.Of(callee);
        var orig = called.OriginalDefinition;
        var reified = ReifiedParametersOf(orig);

        if (reified.Count == 0)
            return null;

        var args = new List<ITypeSymbol>(reified.Count);

        if (orig.IsStatic && called.ContainingType.IsGenericType)
        {
            var containingDef = orig.ContainingType;

            foreach (var ctp in StaticClassParametersOf(orig))
            {
                var idx = containingDef.TypeParameters.IndexOf(ctp);
                args.Add(called.ContainingType.TypeArguments[idx]);
            }
        }

        foreach (var rp in reified)
        {
            var tpIdx = orig.TypeParameters.ToList().FindIndex(t => t.Name == rp.Name);

            if (tpIdx >= 0 && tpIdx < called.TypeArguments.Length)
                args.Add(called.TypeArguments[tpIdx]);
        }

        return args.Count > 0 ? args : null;
    }

    public IReadOnlyList<IrTypeRef>? ReifiedTypeArgumentsForNew(
        INamedTypeSymbol targetType,
        Func<ITypeSymbol, IrTypeRef> mapType
    )
    {
        var def = targetType.OriginalDefinition;

        if (!_reifiedClassParams.TryGetValue(def, out var reified) || reified.Count == 0)
            return null;

        return targetType.TypeArguments.Select(mapType).ToList();
    }

    /// <summary>
    /// Where the descriptor of <paramref name="tp"/> is read in
    /// <paramref name="enclosingMember"/>. <c>Unheld</c> marks a read of a class's
    /// parameter by code with no instance slot of it, and says why: <c>Scope</c> is
    /// <see cref="IrTypeParameterScope.None"/> there.
    /// </summary>
    public (IrTypeParameterScope Scope, IrUnheldTypeParameterCause? Unheld) ResolveScope(
        ITypeParameterSymbol tp,
        ISymbol? enclosingMember
    )
    {
        var scope = DeclaredScopeOf(tp, enclosingMember);

        var readsClassSlot =
            scope is IrTypeParameterScope.ClassSlot or IrTypeParameterScope.CtorParam;

        if (!readsClassSlot || enclosingMember is null)
            return (scope, null);

        var cause = UnheldCauseOf(tp, enclosingMember);

        return cause is null ? (scope, null) : (IrTypeParameterScope.None, cause);
    }

    /// <summary>
    /// Why <paramref name="reader"/> holds no descriptor of the class parameter
    /// <paramref name="tp"/>, or <c>null</c> when it holds one.
    /// </summary>
    private static IrUnheldTypeParameterCause? UnheldCauseOf(
        ITypeParameterSymbol tp,
        ISymbol reader
    )
    {
        var declaring = tp.DeclaringType!;

        if (declaring.IsExtension)
            return IrUnheldTypeParameterCause.ExtensionBlock;

        if (ReifiedSymbols.IsContainerParameterOf(tp, reader))
            return IrUnheldTypeParameterCause.ContainingType;

        return declaring.HasPlainObject() ? IrUnheldTypeParameterCause.PlainObject : null;
    }

    private IrTypeParameterScope DeclaredScopeOf(ITypeParameterSymbol tp, ISymbol? enclosingMember)
    {
        if (!IsEnabled)
            return IrTypeParameterScope.None;

        if (tp.DeclaringMethod is { } declaringMethod)
        {
            return ReifiedParametersOf(declaringMethod).Any(r => r.Name == tp.Name)
                ? IrTypeParameterScope.Method
                : IrTypeParameterScope.None;
        }

        if (SelfTyped.IsReceiverOf(tp, enclosingMember))
            return IrTypeParameterScope.Receiver;

        if (tp.DeclaringType is not { } declaringType)
            return IrTypeParameterScope.None;

        var rootMember = enclosingMember is null ? null : ReifiedSymbols.MemberOf(enclosingMember);

        if (rootMember is { IsStatic: true })
        {
            var reified = rootMember is IMethodSymbol staticMethod
                ? ReifiedParametersOf(staticMethod)
                : [];

            return reified.Any(r => r.Name == tp.Name)
                ? IrTypeParameterScope.Method
                : IrTypeParameterScope.None;
        }

        var definition = declaringType.OriginalDefinition;

        if (!_reifiedClassParams.TryGetValue(definition, out var classParams))
            return IrTypeParameterScope.None;

        var index = definition.TypeParameters.IndexOf(tp);

        if (index < 0 || index >= classParams.Count)
            return IrTypeParameterScope.None;

        if (rootMember is IMethodSymbol { MethodKind: MethodKind.Constructor })
            return IrTypeParameterScope.CtorParam;

        return _classSlots.ContainsKey(definition)
            ? IrTypeParameterScope.ClassSlot
            : IrTypeParameterScope.None;
    }

    private static HashSet<INamedTypeSymbol> SelfAndAncestorsOf(IEnumerable<INamedTypeSymbol> types)
    {
        var found = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);

        foreach (var type in types)
        {
            var current = type;

            while (current is not null && found.Add(current.OriginalDefinition))
                current = current.BaseType;
        }

        return found;
    }

    private static IEnumerable<string> Entries<TKey, TValue>(
        string kind,
        IReadOnlyDictionary<TKey, TValue> facts,
        Func<TValue, string> describe
    )
        where TKey : ISymbol =>
        facts.Select(fact =>
            $"{kind}:{fact.Key.ContainingAssembly?.Name}:{KeyOf(fact.Key)}={describe(fact.Value)}"
        );

    private static string Describe(ReferencedReification fact) =>
        $"{string.Join(",", fact.Parameters)};{string.Join(",", fact.StaticClassOrdinals)}";

    private static string NamesOf(IReadOnlyList<ITypeParameterSymbol> parameters) =>
        string.Join(",", parameters.Select(parameter => parameter.Name));

    private static IMethodSymbol DefinitionCalledBy(IMethodSymbol method) =>
        CalledDeclaration.Of(method).OriginalDefinition;

    /// <summary>A local function has no documentation id; its display text has to do.</summary>
    private static string KeyOf(ISymbol symbol) =>
        symbol.GetDocumentationCommentId()
        ?? $"{symbol.ContainingSymbol.GetDocumentationCommentId()}/{symbol.ToDisplayString()}";
}
