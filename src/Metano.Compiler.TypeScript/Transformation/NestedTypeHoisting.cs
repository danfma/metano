using System.Collections.Concurrent;
using Metano.Annotations;
using Metano.Compiler.Extraction;
using Metano.Compiler.TypeScript.Bridge;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.TypeScript.Transformation;

/// <summary>
/// Decides which nested types the TypeScript target declares at module level (spec
/// 011 FR-040). A TypeScript <c>namespace</c> merged with its owner compiles to an
/// IIFE every bundler keeps, so a container emitted as a class hoists its nested
/// types instead: each is declared module-level under its module-local identifier
/// (<c>Owner$Inner</c>, <see cref="ModuleLocalNaming"/>), the owner exposes it through
/// a static getter and an erased <c>declare namespace</c> keeps the type
/// <c>Owner.Inner</c>. A <c>private</c> nested type is module-level whatever its
/// container (#412).
/// <para>
/// A container hoists only when every non-private nested type it emits is a
/// declaration the hoisting can name and expose: a class (which hoists its own nested
/// types the same way, or has none), an enum, an interface or a delegate without
/// nested types of its own, and none that emits module functions beside its
/// declaration (a guard, the helpers of a <c>[PlainObject]</c>, a module-shaped
/// static class, a branded companion, a JSX component). Any other container keeps the
/// companion namespace of its nested types — except its enums, which a container
/// emitted as a class hoists on its own (#783): its static initializers read them
/// while the class is defined, before the namespace that follows it exists. The guards
/// of such an enum stay in that namespace (<see cref="GuardsStayWithOwner"/>): no load
/// time code reads them. The enums of the other containers lead their
/// <see cref="CompanionNamespace"/>.
/// </para>
/// </summary>
internal sealed class NestedTypeHoisting(
    bool assemblyWideTranspile,
    IAssemblySymbol? currentAssembly
)
{
    private readonly ConcurrentDictionary<INamedTypeSymbol, bool> _hoists = new(
        SymbolEqualityComparer.Default
    );

    /// <summary>
    /// Whether the nested <paramref name="type"/> is emitted: whenever it is
    /// transpilable, whatever its C# accessibility, since its container's members (and,
    /// for <c>internal</c>, other files) reference it. Assembly-wide opt-in already
    /// rejects implicit nested types; the guard keeps the explicit-<c>[Transpile]</c>
    /// path equally strict.
    /// </summary>
    public bool Emits(INamedTypeSymbol type) =>
        IsEmitted(type, assemblyWideTranspile, currentAssembly);

    /// <summary>
    /// <see cref="Emits"/> for a caller that runs before the transform context exists.
    /// </summary>
    public static bool IsEmitted(
        INamedTypeSymbol type,
        bool assemblyWideTranspile,
        IAssemblySymbol? currentAssembly
    ) =>
        !type.IsImplicitlyDeclared
        && SymbolHelper.IsTranspilable(type, assemblyWideTranspile, currentAssembly);

    /// <summary>
    /// True when <paramref name="container"/> declares its non-private nested types
    /// at module level.
    /// </summary>
    public bool HoistsNestedTypesOf(INamedTypeSymbol container) =>
        _hoists.GetOrAdd(container.OriginalDefinition, Decide);

    /// <summary>
    /// True when <paramref name="type"/> is a nested type declared at module level:
    /// a <c>private</c> one, one its container hoists, or an enum of a container
    /// emitted as a class.
    /// </summary>
    public bool IsModuleLevel(INamedTypeSymbol type) =>
        type.ContainingType is { } container
        && Emits(type)
        && (
            SymbolHelper.IsContainerPrivateNestedType(type)
            || HoistsNestedTypesOf(container)
            || IsEnumHoistedAlone(type, container)
        );

    /// <summary>
    /// True when the nested <paramref name="type"/> cannot be emitted: its container is
    /// a primitive-backed <c>[Branded]</c> type, which lowers to a type alias and a
    /// <c>const</c> companion, and the namespace <paramref name="type"/> would join
    /// holds a value (<see cref="DeclaresNamespaceValue"/>), which cannot merge with
    /// that <c>const</c> (TS2451). A module-level type joins no namespace.
    /// </summary>
    public bool CollidesWithCompanionConst(INamedTypeSymbol type) =>
        type.ContainingType is { } container
        && TsCompanionPlan.AppliesTo(container)
        && !IsModuleLevel(type)
        && DeclaresNamespaceValue(type);

    /// <summary>
    /// Whether <paramref name="type"/>, or a type nested in it at any depth, puts a
    /// value in the companion namespace: an enum, a class or a struct does, while an
    /// interface, a delegate and a <c>[PlainObject]</c> declare types only.
    /// </summary>
    private bool DeclaresNamespaceValue(INamedTypeSymbol type) =>
        (
            type.TypeKind is TypeKind.Enum or TypeKind.Class or TypeKind.Struct
            && !SymbolHelper.HasPlainObject(type)
        )
        || EmittedNestedTypes(type)
            .Any(nested => !IsModuleLevel(nested) && DeclaresNamespaceValue(nested));

    /// <summary>
    /// True when other modules reach the module-level <paramref name="type"/> through
    /// its owner (<c>Owner.Inner</c>): no type on its containment path is
    /// <c>private</c>.
    /// </summary>
    public bool IsExposed(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.ContainingType)
        {
            if (SymbolHelper.IsContainerPrivateNestedType(current))
                return false;
        }

        return true;
    }

    /// <summary>
    /// The module-local identifier <paramref name="type"/> is declared under —
    /// its containment path joined by <see cref="ModuleLocalNaming.Separator"/> — or
    /// <c>null</c> when it is not declared at module level.
    /// </summary>
    public string? ModuleLevelName(INamedTypeSymbol type)
    {
        if (!IsModuleLevel(type))
            return null;

        var qualifiedName = IrTypeRefMapper.BuildQualifiedName(type, TargetLanguage.TypeScript);

        return qualifiedName.Replace(".", ModuleLocalNaming.Separator);
    }

    /// <summary>
    /// The dotted qualified names of the module-level nested types under
    /// <paramref name="type"/>, at every depth.
    /// </summary>
    public IEnumerable<string> ModuleLevelNamesUnder(INamedTypeSymbol type) =>
        EmittedNestedTypes(type)
            .SelectMany(nested =>
                ModuleLevelNamesUnder(nested)
                    .Concat(
                        IsModuleLevel(nested)
                            ?
                            [
                                IrTypeRefMapper.BuildQualifiedName(
                                    nested,
                                    TargetLanguage.TypeScript
                                ),
                            ]
                            : []
                    )
            );

    /// <summary>
    /// Whether the guards of the nested <paramref name="type"/> are members of its
    /// owner's <see cref="CompanionNamespace"/> while the type itself is declared at
    /// module level: an exposed <c>[GenerateGuard]</c> enum, whose <c>Owner.isInner</c>
    /// and <c>Owner.assertInner</c> no static getter can stand for (TS2775).
    /// </summary>
    public bool GuardsStayWithOwner(INamedTypeSymbol type) =>
        type is { TypeKind: TypeKind.Enum, ContainingType: not null }
        && SymbolHelper.HasGenerateGuard(type)
        && IsModuleLevel(type)
        && IsExposed(type);

    /// <summary>
    /// Whether the enum <paramref name="type"/> moves to module level whatever its
    /// siblings do: any enum of a container emitted as a class.
    /// </summary>
    private bool IsEnumHoistedAlone(INamedTypeSymbol type, INamedTypeSymbol container) =>
        type.TypeKind == TypeKind.Enum && EmitsAsClass(container);

    private bool Decide(INamedTypeSymbol container) =>
        EmitsAsClass(container)
        && EmittedNestedTypes(container)
            .Where(nested => !SymbolHelper.IsContainerPrivateNestedType(nested))
            .All(IsHoistable);

    private bool IsHoistable(INamedTypeSymbol nested)
    {
        if (EmitsModuleFunctions(nested))
            return false;

        if (EmitsAsClass(nested))
            return !HasExposedNestedTypes(nested) || HoistsNestedTypesOf(nested);

        return nested.TypeKind is TypeKind.Enum or TypeKind.Interface or TypeKind.Delegate
            && !HasExposedNestedTypes(nested);
    }

    private bool HasExposedNestedTypes(INamedTypeSymbol type) =>
        EmittedNestedTypes(type).Any(nested => !SymbolHelper.IsContainerPrivateNestedType(nested));

    private IEnumerable<INamedTypeSymbol> EmittedNestedTypes(INamedTypeSymbol type) =>
        type.GetTypeMembers().Where(Emits);

    /// <summary>
    /// Whether <paramref name="type"/> lowers to a TypeScript class declaration that
    /// can hold the static getters of its nested types.
    /// </summary>
    private static bool EmitsAsClass(INamedTypeSymbol type) =>
        (type.IsRecord || type.TypeKind is TypeKind.Class or TypeKind.Struct)
        && !SymbolHelper.HasImport(type)
        && !SymbolHelper.HasIgnore(type, TargetLanguage.TypeScript)
        && !SymbolHelper.HasJsCallable(type)
        && !SymbolHelper.HasPlainObject(type)
        && !SymbolHelper.HasJsTuple(type)
        && !SymbolHelper.IsJsxComponent(type)
        && !TsCompanionPlan.AppliesTo(type)
        && !TypeTransformer.IsModuleShapedStaticClass(type)
        && !SymbolHelper.IsJsonSerializerContext(type)
        && !type.GetMembers().Any(member => member.HasModuleEntryPoint());

    /// <summary>
    /// Whether <paramref name="type"/> emits module functions beside its declaration,
    /// which a hoisted nested type has no owner member to expose through.
    /// </summary>
    private static bool EmitsModuleFunctions(INamedTypeSymbol type) =>
        SymbolHelper.HasGenerateGuard(type)
        || SymbolHelper.HasPlainObject(type)
        || TsCompanionPlan.AppliesTo(type)
        || SymbolHelper.IsJsxComponent(type)
        || TypeTransformer.IsModuleShapedStaticClass(type);
}
