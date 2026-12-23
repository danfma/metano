using Metano.Compiler.IR;
using Metano.Compiler.TypeScript.AST;
using Metano.Compiler.TypeScript.Transformation;

namespace Metano.Compiler.TypeScript.Bridge;

public static partial class IrToTsExpressionBridge
{
    /// <summary>
    /// Whether a static member access drops its type qualifier because the type
    /// emits no class: a member of a containerless class, or a static method (#554)
    /// or module-state field or property (#859) of an extension container, which
    /// TypeScript emits as a module of functions.
    /// </summary>
    private static bool FlattensToModuleMember(IrMemberOrigin origin) =>
        origin is { IsStatic: true, IsDeclaringTypeNoContainer: true }
        || origin.IsDeclaringTypeExtensionContainer;

    /// <summary>
    /// A function of a nested containerless class is declared in the companion
    /// namespace of the class around it (<c>Outer.answer</c>), as its variables are,
    /// so no bare name reaches it. A type the host provides keeps the bare name.
    /// </summary>
    private static bool IsNestedModuleFunction(IrMemberOrigin origin, IrTypeReference container) =>
        origin.IsModuleFunction
        && container is { IsAmbient: false }
        && IsNestedTypeName(container.Name);

    private static bool IsNestedTypeName(string typeName) => typeName.Contains('.');

    /// <summary>
    /// The flattened reference to a member of a module-shaped class. A field or
    /// property is a module variable of the container's file (#314), and a static
    /// method of an extension container is a function of it (#554): both carry the
    /// owner, so another file imports the name from that module rather than from any
    /// same-named function of the package. A function of a nested containerless class is
    /// reached through its container. A top-level containerless function of a referenced
    /// package carries that package (<see cref="TsPackageFunctionReference"/>), since
    /// two packages may export one name. One declared in this project keeps its bare
    /// name, which the project's function registry resolves.
    /// </summary>
    private static TsExpression ModuleMemberReference(
        IrMemberOrigin origin,
        string memberName,
        IrTypeReference container
    )
    {
        // A module member is a top-level binding, so its call site spells the
        // escaped name its declaration took (`package` → `package_`) unless a
        // `[Name]` pinned it verbatim.
        var name = origin.EmittedName is null
            ? TypeScriptNaming.EscapeIfReserved(memberName)
            : memberName;

        var packageOrigin = IrToTsTypeMapper.TryResolveOrigin(container);
        var namesNoPackage = packageOrigin is { NamesPackage: false };

        // Nothing of the referenced project declares the name, so no package is missing.
        if (namesNoPackage && origin.IsNotEmittedByItsProject)
            return new TsIdentifier(name);

        if (
            origin.IsTranspiledDataMember
            || origin.IsDeclaringTypeExtensionContainer
            || IsNestedModuleFunction(origin, container)
        )
            return ModuleExportReference(name, container);

        return packageOrigin is not null && (origin.IsModuleFunction || namesNoPackage)
            ? new TsPackageFunctionReference(name, packageOrigin)
            : new TsIdentifier(name);
    }

    /// <summary>
    /// A claimed fast path of a containerless function declared in a referenced
    /// package, as a reference that carries its origin
    /// (<see cref="TsPackageFunctionReference"/>): the import collector imports it
    /// from the package by that origin, under an alias where the file already takes
    /// the name. <c>null</c> when the access is not a flattened module member of
    /// another package.
    /// </summary>
    private static TsExpression? CrossPackageFastPathReference(
        IrMemberAccess access,
        string fastPath
    )
    {
        if (
            access.Origin is not { } containerless
            || !FlattensToModuleMember(containerless)
            || access.Target is not IrTypeReference { Name: var ownerName } container
            || IsNestedTypeName(ownerName)
        )
            return null;

        return IrToTsTypeMapper.TryResolveOrigin(container) is { } origin
            ? new TsPackageFunctionReference(fastPath, origin)
            : null;
    }
}
