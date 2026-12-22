using Metano.Annotations;
using Metano.Compiler.Frontend.Roslyn;
using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.Extraction;

/// <summary>
/// Decides which method calls are lowered to the exact overload Roslyn
/// resolved instead of the runtime dispatcher (spec 013 FR-018, DECIDED-11,
/// DECIDED-24): an instance call keeps its receiver, a static call keeps the
/// type, an extension call keeps the imported helper, an operator call names
/// the operator's fast path, and a method group binds its receiver. The core
/// holds the target-neutral facts — the overload belongs to a dispatched
/// group (two or more declared overloads, an inherited dispatcher, or an
/// anchored one) whose IR is available, declared in this compilation or in a
/// project reference, which loads as source; a type read from metadata only
/// (a DLL or a package) keeps the dispatcher call, since its claimed names
/// are unknown and the dispatcher is slower but reaches the same overload —
/// except for an overload a <c>[Name]</c> pins, whose names its metadata
/// determines (FR-019, the dispatcher may drop it, MS0063), and for a module
/// function whose dispatcher name two referenced packages export, which binds
/// to the first reference (FR-032). A <c>base.M</c>
/// call keeps its own gate (<see
/// cref="IrExpressionExtractor.TryExtractBaseOverloadCall"/>), which binds
/// metadata-only bases too, since their root names come from metadata
/// (DECIDED-28).
/// </summary>
internal static class DispatchedMethodCalls
{
    /// <summary>
    /// The overload a call to <paramref name="method"/> targets directly;
    /// <c>null</c> when the call keeps the dispatcher.
    /// </summary>
    /// <param name="context">The extraction it is asked for: its target
    /// decides which types are emitted, and its
    /// <see cref="IrExtractionContext.EmitsBrandedFastPath"/> capability
    /// which methods of a <c>[Branded]</c> / <c>[InlineWrapper]</c> type are
    /// bound.</param>
    public static IrOverloadRef? RefOf(IMethodSymbol? method, IrExtractionContext context)
    {
        if (method is null)
            return null;

        var target = context.Target;

        var definition = method.OriginalDefinition;
        var containingType = definition.ContainingType;

        if (containingType is not { SpecialType: SpecialType.None })
            return null;

        if (IsExcludedMember(definition))
            return null;

        // The emitted-type gate runs first: naming a metadata-only method
        // groups its type's methods, which a type the target never emits
        // (the BCL, a package without Metano) must not pay for.
        if (!EmittedTypes.IsEmittedContainingType(containingType, target))
            return null;

        if (!IsNameable(definition, context.GroupingPolicy))
            return null;

        if (KeepsBrandedDispatcher(definition, context))
            return null;

        // A containerless class calls only the module functions it emits —
        // the same predicate its extraction and the barrel claim pass use.
        if (
            SymbolHelper.IsContainerless(containingType)
            && !definition.IsEmittedModuleFunction(target)
        )
            return null;

        if (HasUnresolvedTypeArguments(method))
            return null;

        return IsDispatchedGroupMethod(definition, context.GroupingPolicy)
            ? MethodOverloadGroups.RefOf(definition, context.GroupingPolicy)
            : null;
    }

    /// <summary>
    /// A reserved plain name is an inherited method, never a fallback dispatcher.
    /// If this compilation cannot bind the fast path, the call must diagnose.
    /// </summary>
    public static bool HasUnavailableDispatcher(
        IMethodSymbol? method,
        IrExtractionContext context
    ) =>
        method is not null
        && !IsExcludedMember(method)
        && EmittedTypes.IsEmittedContainingType(method.ContainingType, context.Target)
        && !SymbolHelper.IsExtensionBlockMember(method)
        && MethodOverloadGroups.GroupOf(method.OriginalDefinition, context.GroupingPolicy)
            is { RequiresDistinctNames: true }
        && RefOf(method, context) is null;

    /// <summary>
    /// The dispatched overload of an exported module function (spec 013
    /// FR-032): the ref an emission records plus the fast-path name (<see
    /// cref="IrOverloadName"/>) and C# signature its group gave it, the
    /// facts a barrel claim pass and diagnostics need. <c>null</c> under
    /// the same gate <see cref="RefOf"/> applies — the dispatcher stays —
    /// and for an interface member, which no module function declares.
    /// </summary>
    public static (IrOverloadRef Ref, IrOverloadName Name, string SignatureText)? ClaimOf(
        IMethodSymbol? method,
        IrExtractionContext context
    )
    {
        if (method is null || RefOf(method, context) is not { } reference)
            return null;

        var target = context.Target;

        var definition = method.OriginalDefinition;
        var type = definition.ContainingType;

        if (type.TypeKind == TypeKind.Interface)
            return null;

        // RefOf only answers for a member of a dispatched group, so the
        // group and the member always resolve here.
        if (
            MethodOverloadGroups.GroupOf(definition, context.GroupingPolicy) is not { } group
            || group.MemberOf(definition) is not { } member
        )
        {
            throw new InvalidOperationException(
                $"'{definition.Name}' has an overload ref but no dispatched group member."
            );
        }

        var suffix = MethodOverloadGroups.SuffixesOf(type, group, context.GroupingPolicy)[member];

        return (reference, new IrOverloadName(suffix), OverloadSignatureText.Of(definition));
    }

    /// <summary>
    /// A generic call whose type arguments carry no type the backend can
    /// spell — an error type from unresolved code, or an anonymous one, which
    /// no emitted declaration names, however deeply it is nested
    /// (<c>List&lt;Anon&gt;</c>, <c>Anon[]</c>, <c>(Anon, int)</c>) — keeps the
    /// dispatcher (spec 013 FR-018).
    /// </summary>
    private static bool HasUnresolvedTypeArguments(IMethodSymbol method)
    {
        var visited = new HashSet<ITypeSymbol>(SymbolEqualityComparer.Default);

        return method.TypeArguments.Any(type => ContainsUnresolvedType(type, visited));
    }

    private static bool ContainsUnresolvedType(ITypeSymbol type, HashSet<ITypeSymbol> visited)
    {
        if (!visited.Add(type))
            return false;

        return type switch
        {
            { TypeKind: TypeKind.Error } => true,
            INamedTypeSymbol named => named.IsAnonymousType
                || named.TypeArguments.Any(argument => ContainsUnresolvedType(argument, visited))
                || (
                    named.ContainingType is { } container
                    && ContainsUnresolvedType(container, visited)
                ),
            IArrayTypeSymbol array => ContainsUnresolvedType(array.ElementType, visited),
            IPointerTypeSymbol pointer => ContainsUnresolvedType(pointer.PointedAtType, visited),
            IFunctionPointerTypeSymbol functionPointer => ContainsUnresolvedType(
                functionPointer.Signature.ReturnType,
                visited
            )
                || functionPointer.Signature.Parameters.Any(parameter =>
                    ContainsUnresolvedType(parameter.Type, visited)
                ),
            _ => false,
        };
    }

    /// <summary>
    /// Whether a call to <paramref name="method"/> keeps the dispatcher
    /// because its type is a <c>[Branded]</c> / <c>[InlineWrapper]</c> one
    /// and the target declares no fast path for the method (issue #569). The
    /// target answers per method, since which members of a branded type it
    /// emits is its own lowering; a target without the capability keeps every
    /// such call on the dispatcher.
    /// </summary>
    private static bool KeepsBrandedDispatcher(IMethodSymbol method, IrExtractionContext context)
    {
        if (!SymbolHelper.HasBranded(method.ContainingType))
            return false;

        var emitsFastPath = context.EmitsBrandedFastPath?.Invoke(method) ?? false;

        return !emitsFastPath;
    }

    /// <summary>
    /// Whether <paramref name="method"/> belongs to a dispatched group
    /// (DECIDED-15): two or more declared overloads, an inherited dispatcher,
    /// or one member anchored on a dispatched root. A C# 14 extension block's
    /// member is declared on the block's synthetic type, which the groups do
    /// not cover — its call keeps the dispatcher until its claims exist.
    /// </summary>
    private static bool IsDispatchedGroupMethod(
        IMethodSymbol method,
        OverloadGroupingPolicy policy
    ) =>
        !SymbolHelper.IsExtensionBlockMember(method)
        && MethodOverloadGroups.GroupOf(method, policy) is { IsDispatched: true };

    /// <summary>
    /// A member no generated call site may address directly: an
    /// <c>[Emit]</c> template, an <c>[Import]</c> facade or an inlined one —
    /// each lowers at the call site by its own rule (DECIDED-11).
    /// </summary>
    private static bool IsExcludedMember(IMethodSymbol method) => method.IsInlinedAtCallSite();

    /// <summary>
    /// Whether this compilation can name <paramref name="method"/>'s fast path:
    /// its declaring type has syntax — declared here or in a project reference,
    /// which loads as source (DECIDED-24) — or a <c>[Name]</c> pins its suffix,
    /// whose names the declaring type's metadata determines, as an override's
    /// root names do (FR-019, DECIDED-28). A pinned name never takes the claim
    /// pass's <c>$</c> rename, so it is a function of the pin alone. A module
    /// function's (a static class that is containerless or declares extension
    /// members) is claimed across the functions a target imports together, not
    /// per type, so its metadata does not determine it. Any other
    /// metadata-only method keeps the dispatcher.
    /// </summary>
    private static bool IsNameable(IMethodSymbol method, OverloadGroupingPolicy policy) =>
        HasSourceIr(method.ContainingType)
        || (
            !method.ContainingType.DeclaresModuleFunctions(policy.Target)
            && MethodOverloadGroups.IsPinned(method, policy)
        );

    /// <summary>
    /// A declaring type with syntax: declared in this compilation or in a
    /// project reference, which loads as source (DECIDED-24). A retargeted
    /// project reference (#947) is no source assembly and may carry no syntax
    /// of its own, so its declaring compilation's symbol is the one asked; a
    /// type read from a built image has neither.
    /// </summary>
    private static bool HasSourceIr(INamedTypeSymbol type) =>
        ProjectReferenceSources.HasSource(type.ContainingAssembly)
        && !type.OriginalDefinition.AsDeclared().DeclaringSyntaxReferences.IsEmpty;
}
