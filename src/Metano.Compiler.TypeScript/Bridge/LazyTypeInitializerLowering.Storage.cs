using Metano.Compiler.IR;
using Metano.Compiler.TypeScript.AST;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// The storage half of the lazy type initializer: each static field and
/// auto-property becomes a <c>#name$</c> slot behind a guarded accessor pair
/// (FR-066). Instance storage is unchanged: the constructor stores it after the
/// guard (<see cref="InstanceFieldStoreLowering"/>).
/// </summary>
internal sealed partial class LazyTypeInitializerLowering
{
    private IReadOnlyList<TsClassMember> LowerStaticStorage(
        TsFieldMember built,
        StaticStorage storage
    )
    {
        var slot = Access($"#{built.Name}$");

        // Without a C# initializer the field already holds its zero value.
        var defaultValue = storage.HasInitializer
            ? IrToTsClassBridge.ComputeDefaultInitializer(storage.Type)
            : built.Initializer;

        var widensToNull = defaultValue is null && !IsNullable(built.Type);

        var slotType = widensToNull
            ? new TsUnionType([built.Type, new TsNamedType("null")])
            : built.Type;

        var slotDefault = SlotDefault(defaultValue, slot);

        if (storage.HasInitializer && built.Initializer is { } initializer)
            _staticInitializers.Add(Assignment(slot, initializer));

        var members = new List<TsClassMember>
        {
            new TsFieldMember($"#{built.Name}$", slotType, slotDefault, Static: true),
            new TsGetterMember(
                built.Name,
                built.Type,
                [
                    Guard(),
                    new TsReturnStatement(
                        widensToNull ? new TsCastExpression(slot, built.Type) : slot
                    ),
                ],
                Static: true,
                Accessibility: built.Accessibility,
                JSDoc: built.JSDoc
            ),
        };

        if (!built.Readonly || storage.IsAssignedByStaticConstructor)
            members.Add(Setter(built, slot));

        _slotOwners.TryAdd(built.Name, storage.Owner);

        return members;
    }

    /// <summary>
    /// The backing field of a static field-backed property is its slot, and the
    /// accessors over it are already built: only the field's initializer moves into the
    /// type initializer, at the property's textual position.
    /// </summary>
    private IReadOnlyList<TsClassMember> DeferInitializerOfBuiltMembers(
        IrPropertyDeclaration property,
        IReadOnlyList<TsClassMember> built
    )
    {
        var members = new List<TsClassMember>(built.Count);

        foreach (var member in built)
        {
            members.Add(
                member is TsFieldMember backingField
                    ? DeferBackingFieldInitializer(backingField, property)
                    : member
            );
        }

        return members;
    }

    private TsFieldMember DeferBackingFieldInitializer(
        TsFieldMember backingField,
        IrPropertyDeclaration property
    )
    {
        var slot = Access(backingField.Name);

        // Without a C# initializer the field already holds its zero value.
        var defaultValue = property.Initializer is not null
            ? IrToTsClassBridge.ComputeDefaultInitializer(property.Type)
            : backingField.Initializer;

        var slotDefault = defaultValue is null ? null : SlotDefault(defaultValue, slot);

        // Without a C# initializer the field holds its zero value, which the slot
        // default above already covers: only a declared one runs in textual order.
        if (property.Initializer is not null && backingField.Initializer is { } initializer)
            _staticInitializers.Add(Assignment(slot, initializer));

        return backingField with
        {
            Initializer = slotDefault,
        };
    }

    /// <summary>
    /// The value a slot holds at class definition: a literal token, or <c>null</c>
    /// for a reference type. Any other default (a struct, an enum's zero member,
    /// <c>UUID.empty</c>) reads or constructs something, so the initializer assigns
    /// it first and the slot is declared without one.
    /// </summary>
    private TsExpression? SlotDefault(TsExpression? defaultValue, TsExpression slot)
    {
        if (defaultValue is null)
            return new TsLiteral("null");

        if (IsLiteralToken(defaultValue))
            return defaultValue;

        _slotDefaults.Add(Assignment(slot, defaultValue));

        return null;
    }

    private static bool IsLiteralToken(TsExpression expression) =>
        expression
            is TsLiteral
                or TsStringLiteral
                or TsCastExpression { Expression: TsLiteral or TsStringLiteral };

    private static bool IsNullable(TsType type) =>
        type is TsUnionType union
        && union.Types.Any(member => member is TsNamedType { Name: "null" });

    /// <summary>
    /// A writable member keeps its accessibility; a read-only one the static
    /// constructor writes gets a private setter, so it stays read-only outside.
    /// </summary>
    private TsSetterMember Setter(TsFieldMember built, TsExpression slot)
    {
        var accessibility = built.Readonly ? TsAccessibility.Private : built.Accessibility;

        return new TsSetterMember(
            built.Name,
            new TsParameter("value", built.Type),
            [Guard(), Assignment(slot, new TsIdentifier("value"))],
            Static: true,
            Accessibility: accessibility,
            JSDoc: built.JSDoc
        );
    }

    /// <summary>The facts a static field or auto-property brings to its slot.</summary>
    private sealed record StaticStorage(
        IrMemberDeclaration Owner,
        IrTypeRef Type,
        bool HasInitializer,
        bool IsAssignedByStaticConstructor
    );
}
