namespace Metano.Compiler.IR;

/// <summary>
/// Describes the semantic nature of a property independent of how any target
/// renders it, and independent of whether any expression/statement bodies have
/// been extracted yet. Backends read these flags to decide their lowering strategy.
/// </summary>
/// <param name="HasGetterBody">The getter is computed (expression-bodied or block-bodied),
/// not a plain auto-accessor. The actual body expression lands on
/// <see cref="IrPropertyDeclaration.GetterBody"/> when expression extraction is available.</param>
/// <param name="HasSetterBody">The setter has a custom body (block or expression-bodied).</param>
/// <param name="HasInitializer">The declaration includes an <c>= value</c> initializer.
/// The expression lands on <see cref="IrPropertyDeclaration.Initializer"/> when available.</param>
/// <param name="IsAbstract">Declared <c>abstract</c>.</param>
/// <param name="IsVirtual">Declared <c>virtual</c>.</param>
/// <param name="IsOverride">Declared <c>override</c>.</param>
/// <param name="IsSealed">Declared <c>sealed override</c>.</param>
/// <param name="IsRequired">Declared <c>required</c>: every object creation sets it
/// through an object initializer (or a <c>[SetsRequiredMembers]</c> constructor).</param>
/// <param name="OwnsPerClassStorage">A <c>virtual</c> or <c>override</c> auto-property, or one that
/// hides such a property (<c>new</c>); decided from the property alone, so a library and
/// its consumers agree. C# keeps a separate private backing field per declaring class, so a backend
/// that lowers an auto-property to one field named after it must keep the storage apart
/// per class instead (the shared field would hide a derived accessor and a
/// <c>base.P</c> read).</param>
/// <param name="EmitsPerClassStorage">The property owns per-class storage and is a member
/// the target emits — not <c>private protected</c> and not <c>[Ignore]</c>d for it —
/// so the backend declares the backing field. The core-computed single source of that
/// decision (<c>OverrideChains.EmitsPerClassStorage</c>).</param>
/// <param name="InheritedAccessor">The accessor of the nearest overridden property up the chain, declared by a class the toolchain emits (this compilation or a transpiled package), that this override leaves to its base.</param>
/// <param name="IsAssignedByStaticConstructor">A static get-only auto-property that the static
/// constructor of its type writes. C# allows that write; a backend whose lowering of the
/// constructor writes the property from outside its declaration keeps a way to write
/// it.</param>
public sealed record IrPropertySemantics(
    bool HasGetterBody = false,
    bool HasSetterBody = false,
    bool HasInitializer = false,
    bool IsAbstract = false,
    bool IsVirtual = false,
    bool IsOverride = false,
    bool IsSealed = false,
    bool IsRequired = false,
    bool OwnsPerClassStorage = false,
    bool EmitsPerClassStorage = false,
    IrInheritedAccessor InheritedAccessor = IrInheritedAccessor.None,
    bool IsAssignedByStaticConstructor = false
)
{
    /// <summary>
    /// The property is an indexer (<c>this[int i]</c>), whose accessors take the
    /// index as a parameter.
    /// </summary>
    public bool IsIndexer { get; init; }

    /// <summary>
    /// The get accessor is an iterator block (<c>yield</c>). The property keeps
    /// its declared type; the module-function form of a getter says the same
    /// with <see cref="IrMethodSemantics.IsGenerator"/>.
    /// </summary>
    public bool IsIteratorGetter { get; init; }

    /// <summary>
    /// The property only re-publishes a less accessible property of the same name that
    /// the type inherits (a pure explicit forwarder of a public interface property,
    /// #822), and how that inherited property keeps its value. The declaration then
    /// carries the inherited property's accessors, a setter the interface does not
    /// publish keeping the inherited visibility in
    /// <see cref="IrPropertyDeclaration.SetterVisibility"/>, and no bodies.
    /// </summary>
    public IrRepublishedProperty Republishes { get; init; }
}

/// <summary>
/// How the inherited property a property re-publishes keeps its value
/// (<see cref="IrPropertySemantics.Republishes"/>).
/// </summary>
public enum IrRepublishedProperty
{
    /// <summary>The property re-publishes nothing.</summary>
    None,

    /// <summary>
    /// An auto-property whose one backing storage the whole hierarchy shares: it owns no
    /// per-class storage (<see cref="IrPropertySemantics.OwnsPerClassStorage"/>).
    /// </summary>
    SharedStorage,

    /// <summary>
    /// Accessors: the inherited property has accessor bodies, or per-class storage behind
    /// its accessors (<see cref="IrPropertySemantics.EmitsPerClassStorage"/>).
    /// </summary>
    Accessors,
}

/// <summary>
/// An accessor of an overridden property that an override leaves to its base
/// (<see cref="IrPropertySemantics.InheritedAccessor"/>). C# lets an override declare
/// only one accessor and inherits the other; a target whose accessor declaration
/// replaces both (JavaScript) must forward the missing one to the base.
/// </summary>
public enum IrInheritedAccessor
{
    /// <summary>The override declares every accessor the overridden property has.</summary>
    None,

    /// <summary>The override declares only <c>set</c>; <c>get</c> is the base's.</summary>
    Getter,

    /// <summary>The override declares only <c>get</c>; <c>set</c> (or <c>init</c>) is the base's.</summary>
    Setter,
}
