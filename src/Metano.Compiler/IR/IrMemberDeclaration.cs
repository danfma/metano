namespace Metano.Compiler.IR;

/// <summary>
/// A member of a type declaration. Names stay in their original C# casing —
/// each target backend applies its own naming policy. Member-level attributes
/// (e.g., <c>[Name("x")]</c>, <c>[Ignore]</c>) are carried on <see cref="Attributes"/>.
/// </summary>
public abstract record IrMemberDeclaration(string Name, IrVisibility Visibility, bool IsStatic)
{
    public IReadOnlyList<IrAttribute>? Attributes { get; init; }
}

/// <summary>
/// A method declaration.
/// </summary>
public sealed record IrMethodDeclaration(
    string Name,
    IrVisibility Visibility,
    bool IsStatic,
    IReadOnlyList<IrParameter> Parameters,
    IrTypeRef ReturnType,
    IReadOnlyList<IrStatement>? Body,
    IrMethodSemantics Semantics,
    IReadOnlyList<IrTypeParameter>? TypeParameters = null,
    IReadOnlyList<IrMethodDeclaration>? Overloads = null
) : IrMemberDeclaration(Name, Visibility, IsStatic)
{
    /// <summary>
    /// The overload's name in its dispatched group (spec 013 FR-001);
    /// <c>null</c> when the method is not part of one.
    /// </summary>
    public IrOverloadName? OverloadName { get; init; }

    /// <summary>
    /// The overload's C# signature (<c>From(decimal amount)</c>), which a
    /// target's diagnostics name it by; <c>null</c> outside a dispatched group.
    /// </summary>
    public string? SignatureText { get; init; }

    /// <summary>
    /// The overload's position among the methods its declaring type declares
    /// under its C# name (<see cref="IrOverloadRef.Ordinal"/>, spec 013
    /// DECIDED-18); <c>0</c> outside a dispatched group.
    /// </summary>
    public int DeclarationOrdinal { get; init; }

    /// <summary>
    /// The root declaration whose names the overload reuses (spec 013 FR-025):
    /// the overridden method or the implemented interface member; <c>null</c>
    /// when the overload is its own root.
    /// </summary>
    public IrOverloadAnchor? Anchor { get; init; }

    /// <summary>
    /// On the primary of a group that an emitted base class already
    /// dispatches: the overloads of the inherited dispatcher, as the deriving
    /// type sees them (type arguments substituted), the ones it cannot see
    /// included (spec 013 FR-030). Signatures only. <c>null</c> when no base
    /// dispatches the group. On the first method an interface declares under
    /// a name: the methods of that name its emitted base interfaces declare
    /// and it does not redeclare.
    /// </summary>
    public IReadOnlyList<IrMethodDeclaration>? InheritedOverloads { get; init; }

    /// <summary>
    /// A segregated single-virtual override owns this group's plain name, on this
    /// class or an ancestor. The target must not replace it with a dispatcher.
    /// </summary>
    public bool HasReservedPlainName { get; init; }

    /// <summary>
    /// The value-equality member C# synthesizes that this declaration stands
    /// for in its dispatched group (spec 013 FR-038): its body is the user
    /// declaration folded into it, a route to a record's <c>Equals(R)</c>, or
    /// <c>null</c> for the target to synthesize. <c>null</c> for a declared
    /// method.
    /// </summary>
    public IrSynthesizedValueMember? SynthesizedKind { get; init; }

    /// <summary>
    /// A declared overload of a group holding a synthesized member that a
    /// runtime dispatcher cannot tell from it at an argument count both accept
    /// (spec 013 FR-042): its branch follows the synthesized member's, and is
    /// dropped when the synthesized member covers every count it accepts.
    /// </summary>
    public bool IsShadowedBySynthesized { get; init; }

    /// <summary>
    /// Type parameters of this method that are reified at runtime via hidden
    /// <c>T$type</c> parameters (spec 011 FR-024, stage 011d). Empty when no
    /// type parameter is reified.
    /// </summary>
    public IReadOnlyList<IrReifiedTypeParameter> ReifiedTypeParameters { get; init; } = [];

    /// <summary>
    /// Set on a self-typed static method (spec 001 FR-113), which builds its self
    /// type from the class it is called on instead of a hidden reified parameter.
    /// </summary>
    public IrSelfTypedMember? SelfTyped { get; init; }
}

/// <summary>
/// How a method overload is anchored on a root declaration it does not
/// declare (spec 013 DECIDED-15, FR-025): its emitted names are the root's.
/// </summary>
/// <param name="Root">The root overload: for an override the first
/// declaration of its override chain, for an implementation the interface
/// member's definition.</param>
/// <param name="Kind">Whether the overload overrides a class member or
/// implements an interface member.</param>
/// <param name="FurtherRoots">Other interface members the same method
/// implements, whose names a target emits as forwarding members
/// (naming.md § Root anchoring); <c>null</c> when there are none.</param>
/// <param name="ReimplementedRoots">For an implementation, the roots
/// (<see cref="Root"/> and further ones) an emitted base class already
/// implements: a <c>new</c> method or an explicit re-implementation, whose
/// names for those roots override the base's; <c>null</c> when there are
/// none.</param>
public sealed record IrOverloadAnchor(
    IrOverloadRef Root,
    IrOverloadAnchorKind Kind,
    IReadOnlyList<IrOverloadRef>? FurtherRoots = null,
    IReadOnlyList<IrOverloadRef>? ReimplementedRoots = null
);

/// <summary>What an anchored overload does to its root.</summary>
public enum IrOverloadAnchorKind
{
    /// <summary>It overrides a class member (<c>override</c>).</summary>
    Override,

    /// <summary>It implements an interface member, implicitly or explicitly.</summary>
    Implementation,
}

/// <summary>
/// A property declaration. Carries per-accessor visibility so shapes like
/// <c>public string Status { get; private set; }</c> are representable.
/// </summary>
public sealed record IrPropertyDeclaration(
    string Name,
    IrVisibility Visibility,
    bool IsStatic,
    IrTypeRef Type,
    IrPropertyAccessors Accessors,
    IrVisibility? SetterVisibility = null,
    IrExpression? Initializer = null,
    IReadOnlyList<IrStatement>? GetterBody = null,
    IReadOnlyList<IrStatement>? SetterBody = null,
    IrPropertySemantics? Semantics = null,
    bool IsOptional = false,
    IrExpression? ZeroValue = null
) : IrMemberDeclaration(Name, Visibility, IsStatic);

/// <summary>
/// A field declaration.
/// </summary>
/// <param name="ZeroValue">What an instance field without an initializer starts at,
/// where constructing its struct type would not pass the type arguments it holds
/// (<c>Cell&lt;int&gt;</c>); <c>null</c> everywhere else, static state included. An
/// auto-property has the same.</param>
/// <param name="IsCapturedByCtor">When <c>true</c>, this field's
/// <see cref="Initializer"/> is a bare identifier that names a constructor
/// parameter (DI-style: <c>private readonly IFoo _foo = foo;</c>). The
/// matching <see cref="IrConstructorParameter.CapturedFieldName"/> carries
/// the back-reference. Backends emit the <c>this._foo = foo</c> assignment
/// in the constructor body and skip the field's initializer at the same
/// time so the value is assigned exactly once.</param>
/// <param name="IsRequired">Declared <c>required</c>: every object creation sets it
/// through an object initializer (or a <c>[SetsRequiredMembers]</c> constructor).</param>
/// <param name="IsAssignedByInitAccessor">A <c>readonly</c> field that a transpiled
/// <c>init</c> accessor body of its type assigns (see <c>CustomInitAccessor</c>). C#
/// allows that write; a backend that lowers the accessor to a setter, which cannot
/// write a read-only field, declares the field mutable.</param>
/// <param name="IsAssignedByStaticConstructor">A <c>static readonly</c> field that the
/// static constructor of its type writes. C# allows that write; a backend whose
/// lowering of the constructor writes the field from outside its declaration keeps a
/// way to write it.</param>
/// <param name="IsCompileTimeConstant">Declared with the C# <c>const</c> modifier
/// (Roslyn's <c>IFieldSymbol.IsConst</c>): implies <see cref="IsReadonly"/> (a C#
/// <c>const</c> is read-only). Distinct from <see cref="IsConstant"/>, which is the
/// <c>[Constant]</c> attribute, and from
/// <see cref="IrVariableDeclaration.IsConst"/>, which only means "never
/// reassigned"; a backend may keep such a field's source name (a module-scope
/// constant is the module's public shape, #390).</param>
public sealed record IrFieldDeclaration(
    string Name,
    IrVisibility Visibility,
    bool IsStatic,
    IrTypeRef Type,
    bool IsReadonly,
    IrExpression? Initializer = null,
    bool IsCapturedByCtor = false,
    bool IsConstant = false,
    bool IsRequired = false,
    bool IsAssignedByInitAccessor = false,
    bool IsCompileTimeConstant = false,
    bool IsAssignedByStaticConstructor = false,
    IrExpression? ZeroValue = null
) : IrMemberDeclaration(Name, Visibility, IsStatic);

/// <summary>
/// An event declaration.
/// </summary>
public sealed record IrEventDeclaration(
    string Name,
    IrVisibility Visibility,
    bool IsStatic,
    IrTypeRef HandlerType
) : IrMemberDeclaration(Name, Visibility, IsStatic)
{
    /// <summary>
    /// The event only re-publishes a less accessible event of the same name that the
    /// type inherits (a pure explicit forwarder of a public interface event, #822): it
    /// declares no storage of its own, and adding or removing a handler goes to the
    /// inherited event.
    /// </summary>
    public bool RepublishesInherited { get; init; }
}
