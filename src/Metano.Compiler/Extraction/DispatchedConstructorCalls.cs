using Metano.Annotations;
using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.Extraction;

/// <summary>
/// Decides which constructor calls are lowered to the exact overload Roslyn
/// resolved instead of the runtime dispatcher (spec 013 FR-017, FR-019,
/// DECIDED-11, DECIDED-24): a <c>new T(...)</c> to the overload's factory, a
/// <c>: base(...)</c> to its selector. The core holds the target-neutral
/// facts — the overload belongs to a dispatched set (two or more declared
/// constructors) whose IR is available, declared in this compilation or in a
/// project reference, which loads as source; a type read from metadata only
/// (a DLL or a package) keeps the dispatcher call, since its claimed names are
/// unknown — except for an overload a <c>[Name]</c> pins (FR-019). The dispatcher
/// is a fallback, not an equivalent: it chooses by the values it gets, so it may
/// run another overload than C# resolved, or cannot reach one at all (MS0063). Which shapes a target
/// emits with selectors and factories is the target's call, asked through
/// <see cref="IrExtractionContext.EmitsConstructorSelectors"/>.
/// </summary>
public static class DispatchedConstructorCalls
{
    /// <summary>
    /// The overload a <c>new</c> of <paramref name="constructor"/> constructs
    /// through its factory; <c>null</c> when the call keeps the dispatcher.
    /// </summary>
    public static IrOverloadRef? ConstructionTarget(
        IMethodSymbol? constructor,
        IrExtractionContext context
    ) =>
        constructor is not null
        && context.EmitsConstructorSelectors is { } emitsSelectors
        && !constructor.ContainingType.IsAbstract
        && SelectsOverload(constructor, emitsSelectors, context.Target)
            ? OverloadOf(constructor)
            : null;

    /// <summary>
    /// The overload a <c>: base(...)</c> call to <paramref name="constructor"/>
    /// selects; <c>null</c> when the call keeps the dispatcher. An abstract
    /// base qualifies: it has selectors, only no factories (FR-012).
    /// </summary>
    public static IrOverloadRef? BaseCallTarget(
        IMethodSymbol? constructor,
        IrExtractionContext context
    ) =>
        constructor is not null
        && context.EmitsConstructorSelectors is { } emitsSelectors
        && SelectsOverload(constructor, emitsSelectors, context.Target)
            ? OverloadOf(constructor)
            : null;

    /// <summary>
    /// Whether code constructs <paramref name="type"/> through the factories
    /// of its constructor overloads (FR-007): a concrete type with selectors.
    /// </summary>
    public static bool ConstructsThroughFactories(
        INamedTypeSymbol type,
        Func<INamedTypeSymbol, bool> emitsSelectors
    ) => !type.IsAbstract && HasSelectors(type, emitsSelectors);

    /// <summary>
    /// Whether <paramref name="type"/> has a selector per constructor
    /// overload: a dispatched set, from IR this compilation can read, of a
    /// shape the target emits with selectors.
    /// </summary>
    public static bool HasSelectors(
        INamedTypeSymbol type,
        Func<INamedTypeSymbol, bool> emitsSelectors
    )
    {
        var definition = type.OriginalDefinition;

        return IrConstructorExtractor.IsDispatchedSet(definition)
            && HasSourceIr(definition)
            && emitsSelectors(definition);
    }

    /// <summary>
    /// Whether a call can select <paramref name="constructor"/> by its selector
    /// and factory: its type <see cref="HasSelectors"/>, or the type is a
    /// dispatched set the target emits with selectors, read from metadata only,
    /// and a <c>[Name]</c> pins the overload's suffix, so its metadata
    /// determines the names (FR-019; the dispatcher may drop it, MS0063).
    /// </summary>
    private static bool SelectsOverload(
        IMethodSymbol constructor,
        Func<INamedTypeSymbol, bool> emitsSelectors,
        TargetLanguage? target
    )
    {
        var definition = constructor.ContainingType.OriginalDefinition;

        if (HasSelectors(definition, emitsSelectors))
            return true;

        return OverloadGroupNaming.IsPinnedConstructor(constructor.OriginalDefinition, target)
            && IrConstructorExtractor.IsDispatchedSet(definition)
            && emitsSelectors(definition);
    }

    /// <summary>
    /// A type with syntax: declared in this compilation or in a project
    /// reference (DECIDED-24).
    /// </summary>
    private static bool HasSourceIr(INamedTypeSymbol type) =>
        !type.DeclaringSyntaxReferences.IsEmpty;

    private static IrOverloadRef? OverloadOf(IMethodSymbol constructor) =>
        IrConstructorExtractor.DeclarationOrdinalOf(constructor) is { } ordinal
            ? IrOverloadRef.Constructor(IrTypeKeys.Of(constructor.ContainingType), ordinal)
            : null;
}
