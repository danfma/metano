using System.Text;
using Metano.Annotations;
using Metano.Compiler.IR;
using Metano.Compiler.TypeScript.AST;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// The private backing fields behind the properties that are emitted as accessors over
/// storage of their own: a property the C# compiler synthesized a field for and that has
/// an accessor body (<see cref="IrPropertySemantics.IsFieldBacked"/>, C# 14's
/// <c>field</c>), and an overridable auto-property, whose storage is kept apart per class
/// (<see cref="IrPropertySemantics.OwnsPerClassStorage"/>). For the latter, a plain class
/// field is one own instance property for the whole hierarchy, so a base field would
/// shadow a derived accessor (TS2611) and <c>super.p</c> could not reach the base
/// value; the property becomes an accessor over a field named
/// <c>&lt;property&gt;$&lt;Class&gt;_&lt;hash&gt;</c> instead. The hash is a stable
/// base36 FNV-1a of <c>&lt;package&gt;:&lt;namespace&gt;.&lt;class&gt;</c> (including the
/// generic arity), so two classes with the same name in different namespaces never
/// share a field, and the name is the same on every run and machine.
/// <para>
/// A get-only auto-property has no setter, yet C# lets the declaring constructor assign
/// it, and a member initializer the constructor now runs (primary-constructor
/// initializer deferral) stores to the member's own storage whatever accessors a derived
/// class overrides: both lower to the backing field itself, found through the
/// <see cref="ScopeFor"/> or <see cref="InstanceScopeFor"/> scope the caller threads into the expression bridge.
/// </para>
/// <para>
/// <c>JSON.stringify</c> walks own enumerable properties, so it would expose the
/// mangled names. A class that gained a field therefore carries a <c>toJSON()</c>
/// (<see cref="BuildToJson"/>) that answers the public shape instead. The runtime
/// <c>publicJsonShape</c> recognizes a backing field by this naming scheme
/// (<c>&lt;property&gt;$&lt;Class&gt;_&lt;six base-36 characters&gt;</c>): change
/// <see cref="HashLength"/> or the separators together with its pattern.
/// </para>
/// </summary>
internal sealed class PerClassBackingFields
{
    private const string PublicJsonShapeFunction = "publicJsonShape";
    private const int HashLength = 6;
    private const uint FnvOffsetBasis = 2166136261;
    private const uint FnvPrime = 16777619;

    // 36^HashLength: the hash is reduced to HashLength base-36 characters.
    private static readonly long Base36HashSpace = (long)Math.Pow(36, HashLength);

    private readonly string _suffix;

    private PerClassBackingFields(string suffix) => _suffix = suffix;

    /// <summary>The field behind <paramref name="property"/>.</summary>
    public string FieldOf(IrPropertyDeclaration property) =>
        $"{IrToTsNamingPolicy.ToDeclaredDataMemberName(property.Name, property.Attributes)}${_suffix}";

    /// <summary>
    /// The backing fields of the class being emitted: those of its own properties that
    /// declare one. The caller threads the returned scope through the expression bridge —
    /// no ambient state. <paramref name="className"/> is the name the class is emitted
    /// under, which qualifies a static field.
    /// </summary>
    public PerClassBackingFieldScope ScopeFor(IrClassDeclaration ir, string className) =>
        new(className, BackedPropertiesOf(ir));

    /// <summary>
    /// The scope of a caller that reaches instance storage only:
    /// <see cref="PerClassBackingFieldScope.StorageOf"/> rejects a static property.
    /// </summary>
    public PerClassBackingFieldScope InstanceScopeFor(IrClassDeclaration ir) =>
        new(null, BackedPropertiesOf(ir));

    /// <summary>The backing fields of <paramref name="type"/>'s own properties.</summary>
    public static PerClassBackingFields For(INamedTypeSymbol type) =>
        new($"{type.Name}_{StableHash(Identity(type))}");

    /// <summary>
    /// The property is emitted as a backing field plus accessors: it owns storage the
    /// target emits, decided by the one core predicate
    /// (<see cref="IrPropertySemantics.DeclaresBackingField"/>).
    /// </summary>
    public static bool DeclaresBackingField(IrPropertyDeclaration property) =>
        property is { Semantics.DeclaresBackingField: true };

    /// <summary>Lazy structs must keep auto-property accessors, which trigger their initializer.</summary>
    internal static bool DeclaresBackingField(
        IrClassDeclaration ir,
        IrPropertyDeclaration property
    ) =>
        DeclaresBackingField(property)
        || ir is { Semantics.IsValueType: true, StaticInitializer: not null }
            && property
                is {
                    IsStatic: false,
                    Semantics: { IsAbstract: false, HasGetterBody: false, HasSetterBody: false },
                };

    /// <summary><c>this.&lt;field&gt;</c>.</summary>
    public static TsPropertyAccess StorageAccess(string field) =>
        new(new TsIdentifier("this"), field);

    /// <summary>
    /// <c>toJSON(): unknown { return publicJsonShape(this); }</c> for a class that
    /// declares at least one backing field; <c>null</c> for any other class, or for one
    /// that already carries a <c>toJSON</c> — its own, or an ancestor's that the
    /// compilation declares. Only instance fields count. The runtime function keeps the
    /// keys and values <c>JSON.stringify</c> produced while the property was a field
    /// (every own property of the instance, base classes included), renaming a backing
    /// field back to its property and reading the value through the accessor. The method
    /// overrides the one of an ancestor that declares a backing field, when the class
    /// extends it (<paramref name="extendsBase"/>).
    /// </summary>
    public static TsMethodMember? BuildToJson(IrClassDeclaration ir, bool extendsBase)
    {
        var members = ir.Members ?? [];

        if (
            !members
                .OfType<IrPropertyDeclaration>()
                .Any(property => !property.IsStatic && DeclaresBackingField(ir, property))
        )
            return null;

        if (ir.Semantics.DeclaresToJson)
            return null;

        return new TsMethodMember(
            "toJSON",
            [],
            new TsNamedType("unknown"),
            [
                new TsReturnStatement(
                    new TsTemplate(
                        $"{PublicJsonShapeFunction}($0)",
                        Receiver: null,
                        [new TsIdentifier("this")]
                    )
                    {
                        RuntimeImports = [PublicJsonShapeFunction],
                    }
                ),
            ],
            Override: extendsBase && ir.Semantics.InheritsBackingField
        );
    }

    private Dictionary<string, BackedProperty> BackedPropertiesOf(IrClassDeclaration ir) =>
        (ir.Members ?? [])
            .OfType<IrPropertyDeclaration>()
            .Where(property => DeclaresBackingField(ir, property))
            .ToDictionary(
                property => property.Name,
                property => new BackedProperty(
                    FieldOf(property),
                    property.Accessors is IrPropertyAccessors.GetOnly
                ),
                StringComparer.Ordinal
            );

    private static string Identity(INamedTypeSymbol type) =>
        $"{PackageIdentity(type.ContainingAssembly)}:{type.ContainingNamespace.ToDisplayString()}.{MetadataPath(type)}";

    private static string PackageIdentity(IAssemblySymbol assembly) =>
        SymbolHelper.GetEmitPackage(assembly, (int)EmitTarget.JavaScript) ?? assembly.Name;

    /// <summary>Outer-to-inner metadata names, whose backtick suffix carries the generic arity.</summary>
    private static string MetadataPath(INamedTypeSymbol type) =>
        type.ContainingType is { } outer
            ? $"{MetadataPath(outer)}.{type.MetadataName}"
            : type.MetadataName;

    private static string StableHash(string identity)
    {
        var hash = FnvOffsetBasis;

        foreach (var octet in Encoding.UTF8.GetBytes(identity))
            hash = unchecked((hash ^ octet) * FnvPrime);

        return ToBase36(hash % Base36HashSpace).PadLeft(HashLength, '0');
    }

    private static string ToBase36(long value)
    {
        const string digits = "0123456789abcdefghijklmnopqrstuvwxyz";

        if (value == 0)
            return "0";

        var result = new StringBuilder();

        for (; value > 0; value /= 36)
            result.Insert(0, digits[(int)(value % 36)]);

        return result.ToString();
    }
}

/// <summary>One property of the class being emitted that declares a backing field.</summary>
internal sealed record BackedProperty(string Field, bool GetOnly);

/// <summary>
/// The per-class backing fields of the one class whose members are being mapped. The
/// class emitter creates it (<see cref="PerClassBackingFields.ScopeFor"/>) and threads
/// it through the expression bridge inside <see cref="IrToTsBridgeContext"/>, so
/// expression lowering reads no ambient state: outside the class's scope — the
/// <see cref="None"/> null object — no write is recognized and no field resolves.
/// </summary>
internal sealed class PerClassBackingFieldScope
{
    /// <summary>The scope outside any class emission: no backing fields at all.</summary>
    internal static readonly PerClassBackingFieldScope None = new(
        null,
        new Dictionary<string, BackedProperty>()
    );

    private readonly string? _className;
    private readonly IReadOnlyDictionary<string, BackedProperty> _properties;

    internal PerClassBackingFieldScope(
        string? className,
        IReadOnlyDictionary<string, BackedProperty> properties
    )
    {
        _className = className;
        _properties = properties;
    }

    private string QualifyingClassName =>
        _className
        ?? throw new InvalidOperationException(
            "A static backing field is reached only from the scope of the class being emitted."
        );

    /// <summary>
    /// The backing field behind <paramref name="property"/>, or <c>null</c> when this
    /// scope holds no field for it (always, under <see cref="None"/>). The one way to
    /// resolve a field name.
    /// </summary>
    public string? FieldOf(IrPropertyDeclaration property) =>
        _properties.TryGetValue(property.Name, out var backed) ? backed.Field : null;

    internal string? FieldOf(string propertyName) =>
        _properties.TryGetValue(propertyName, out var backed) ? backed.Field : null;

    /// <summary>
    /// <c>this.&lt;field&gt;</c>, or <c>&lt;Class&gt;.&lt;field&gt;</c> for a static
    /// property, whose accessors may run with a derived class as <c>this</c>.
    /// </summary>
    public TsPropertyAccess StorageOf(IrPropertyDeclaration property) =>
        property.IsStatic
            ? new(new TsIdentifier(QualifyingClassName), FieldOf(property)!)
            : PerClassBackingFields.StorageAccess(FieldOf(property)!);

    /// <summary>
    /// The backing field an assignment to <c>this.P</c> stores to inside the class being
    /// emitted: always for a get-only property (only the declaring constructor can assign
    /// it, and it has no setter), and for a writable one when the assignment is a moved
    /// member initializer (<see cref="IrMemberOrigin.IsInitializerWrite"/>). An explicit
    /// <c>P = x</c> on a writable property stays a virtual setter call, as in C#. <c>null</c>
    /// for every other access.
    /// </summary>
    public string? TryBackingFieldWrite(IrMemberAccess access) =>
        access is { Target: IrThisExpression, IsBackingFieldAccess: false }
        && _properties.TryGetValue(access.MemberName, out var property)
        && (property.GetOnly || access.Origin is { IsInitializerWrite: true })
            ? property.Field
            : null;
}
