using Metano.Annotations;
using Metano.Compiler.Frontend.Roslyn;
using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler;

/// <summary>
/// Target-agnostic helpers for reading Metano attributes from Roslyn symbols and
/// performing common name conversions used by the file system layout (kebab-case).
///
/// Methods that are TypeScript/JavaScript-specific (camelCase identifiers, JS reserved
/// words, [Emit] string templates) live in the TypeScript target instead.
/// </summary>
public static partial class SymbolHelper
{
    /// <summary>
    /// Arity of the widest C# tuple whose elements sit side by side: from the
    /// eighth element on, C# nests the tail in <c>ValueTuple</c>'s <c>Rest</c>
    /// element, and the type mapping keeps that nesting.
    /// </summary>
    public const int MaxFlatTupleArity = 7;

    /// <summary>The prefix of a C# tuple's default element names (<c>Item1</c>, …).</summary>
    private const string TupleItemPrefix = "Item";

    /// <summary>The extension declarations per type; ignores are target-aware.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<
        INamedTypeSymbol,
        List<ISymbol>
    > ExtensionMemberHolders = new();

    /// <summary>
    /// Stable display format used when the same type symbol must produce the
    /// same string in two unrelated places — for instance, both
    /// <c>DeclarativeMappingRegistry</c> and <c>IrExpressionExtractor</c> key
    /// off the type's "full name" to join a BCL mapping with the call site
    /// that needs it. Pinning the format here keeps the round-trip
    /// deterministic across Roslyn versions and display-option defaults.
    /// </summary>
    public static readonly SymbolDisplayFormat StableTypeFullNameFormat =
        SymbolDisplayFormat.CSharpErrorMessageFormat;

    /// <summary>
    /// Namespace of the TypeScript-target-specific Metano annotations
    /// (<c>[External]</c>, <c>[Optional]</c>, <c>[JsxComponentBuilder]</c>,
    /// <c>[JsxNativeElement]</c>, …). Readers match on this fully-qualified
    /// namespace so unrelated attributes that share a short name (e.g. COM's
    /// <c>System.Runtime.InteropServices.OptionalAttribute</c>) are not
    /// mistaken for the Metano variant.
    /// </summary>
    private const string TypeScriptAnnotationsNamespace = "Metano.Annotations.TypeScript";

    /// <summary>
    /// True when <paramref name="attribute"/> is a Metano TypeScript-target
    /// annotation whose class name matches one of <paramref name="names"/>
    /// (with or without the <c>Attribute</c> suffix) and lives in
    /// <see cref="TypeScriptAnnotationsNamespace"/>.
    /// </summary>
    private static bool IsMetanoTsAttribute(AttributeData attribute, params string[] names)
    {
        var name = attribute.AttributeClass?.Name;
        if (name is null)
            return false;
        if (
            attribute.AttributeClass?.ContainingNamespace?.ToDisplayString()
            != TypeScriptAnnotationsNamespace
        )
            return false;
        foreach (var candidate in names)
        {
            if (name == candidate || name == candidate + "Attribute")
                return true;
        }
        return false;
    }

    /// <summary>
    /// Returns the type's open-generic full name in a format stable enough
    /// to use as a dictionary key across the IR pipeline (registry build /
    /// IR origin extraction).
    /// </summary>
    public static string GetStableFullName(this ITypeSymbol type) =>
        type.OriginalDefinition.ToDisplayString(StableTypeFullNameFormat);

    /// <summary>
    /// Returns the key used by
    /// <see cref="IR.IrCompilation.CrossAssemblyOrigins"/> to store an
    /// <see cref="IR.IrTypeOrigin"/> for a type that lives in a referenced
    /// transpilable assembly. The key is assembly-qualified
    /// (<c>"{assemblyName}:{stableFullName}"</c>) so two referenced
    /// assemblies that happen to expose types with identical stable full
    /// names cannot silently clobber each other's origin entry.
    /// </summary>
    public static string GetCrossAssemblyOriginKey(this ITypeSymbol type) =>
        $"{type.ContainingAssembly?.Name ?? string.Empty}:{type.GetStableFullName()}";

    public static bool HasAttribute(this ISymbol symbol, string attributeName)
    {
        return symbol
            .GetAttributes()
            .Any(a =>
                a.AttributeClass?.Name == attributeName
                || a.AttributeClass?.Name == attributeName + "Attribute"
            );
    }

    /// <summary>
    /// True when <paramref name="symbol"/> carries an attribute whose short
    /// name is <paramref name="shortName"/> (with or without the
    /// <c>Attribute</c> suffix) declared in the
    /// <see cref="TypeScriptAnnotationsNamespace"/>. Factors the repeated
    /// namespace-qualified match shared by the TS-annotation predicates.
    /// </summary>
    private static bool HasTypeScriptAttribute(ISymbol symbol, string shortName) =>
        symbol
            .GetAttributes()
            .Any(a =>
                (
                    a.AttributeClass?.Name == shortName
                    || a.AttributeClass?.Name == shortName + "Attribute"
                )
                && a.AttributeClass?.ContainingNamespace?.ToDisplayString()
                    == TypeScriptAnnotationsNamespace
            );

    /// <summary>
    /// The instance property named <paramref name="name"/> declared on
    /// <paramref name="type"/> or the nearest base that declares one — how a
    /// constructor parameter (<c>title</c>) finds the property it initializes.
    /// Uses the same match rule as <see cref="FindInstanceDataMemberInHierarchy"/>:
    /// an exact (case-sensitive) name first, then the same name ignoring case.
    /// </summary>
    public static IPropertySymbol? FindInstancePropertyInHierarchy(
        ITypeSymbol? type,
        string name
    ) => FindInstanceMemberInHierarchy<IPropertySymbol>(type, name);

    /// <summary>
    /// The instance property or field named <paramref name="name"/> declared
    /// on <paramref name="type"/> or the nearest base that declares one — how
    /// a record's positional <c>Deconstruct</c> parameter finds the member it
    /// reads (a positional parameter may be backed by an explicit field).
    /// An exact (case-sensitive) name wins anywhere in the hierarchy, so
    /// <c>record R(int X) { private int x; }</c> resolves <c>X</c> to the
    /// property, not the field; only when nothing matches exactly does the
    /// name match ignoring case (the C# convention between a parameter
    /// <c>title</c> and its property <c>Title</c>). Indexers and static
    /// members never match.
    /// </summary>
    public static ISymbol? FindInstanceDataMemberInHierarchy(ITypeSymbol? type, string name) =>
        FindInstanceMemberInHierarchy<ISymbol>(type, name);

    private static TMember? FindInstanceMemberInHierarchy<TMember>(ITypeSymbol? type, string name)
        where TMember : class, ISymbol =>
        FindInstanceMemberInHierarchy<TMember>(type, name, StringComparison.Ordinal)
        ?? FindInstanceMemberInHierarchy<TMember>(type, name, StringComparison.OrdinalIgnoreCase);

    private static TMember? FindInstanceMemberInHierarchy<TMember>(
        ITypeSymbol? type,
        string name,
        StringComparison comparison
    )
        where TMember : class, ISymbol
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            var member = current
                .GetMembers()
                .OfType<TMember>()
                .FirstOrDefault(m => IsInstanceDataMemberNamed(m, name, comparison));

            if (member is not null)
                return member;
        }

        return null;
    }

    private static bool IsInstanceDataMemberNamed(
        ISymbol member,
        string name,
        StringComparison comparison
    ) =>
        member is IFieldSymbol { IsImplicitlyDeclared: true }
            ? false
            : IsInstanceDataMember(member) && string.Equals(member.Name, name, comparison);

    /// <summary>
    /// The one rule for "is a data member": an instance field or property.
    /// Indexers are accessors over a parameterized lookup, not data, so every
    /// consumer that enumerates data members (guards, interface fields, JSON
    /// shapes, equality) goes through this predicate.
    /// </summary>
    public static bool IsInstanceDataMember(ISymbol member) =>
        member is (IFieldSymbol or IPropertySymbol { IsIndexer: false }) && !member.IsStatic;

    /// <summary>
    /// Reads a symbol's <c>[Name]</c> override. Multiple <c>[Name]</c>
    /// attributes can coexist on the same symbol — at most one untargeted
    /// plus at most one per <see cref="TargetLanguage"/> — so resolution
    /// picks the best match:
    /// <list type="number">
    ///   <item>A <c>[Name(target, "…")]</c> with a matching target wins.</item>
    ///   <item>Otherwise the untargeted <c>[Name("…")]</c> (if any).</item>
    ///   <item>Otherwise <c>null</c>.</item>
    /// </list>
    /// </summary>
    /// <remarks>
    /// On a method, this is the attribute's value only: an overload of a
    /// dispatched group uses it as a suffix, not as its name (spec 013
    /// FR-005); ask <see cref="Extraction.OverloadEmittedName"/> for the name
    /// a method is declared and called by.
    /// </remarks>
    public static string? GetNameOverride(this ISymbol symbol, TargetLanguage? target = null) =>
        FindNameOverrideAttribute(symbol, target) is { } attribute
            ? NameOverrideValueOf(attribute)
            : null;

    /// <summary>
    /// The <c>[Name]</c> attribute <see cref="GetNameOverride"/> resolves its
    /// value from, by the same rules; <c>null</c> when none applies. Callers
    /// that report on the value locate the attribute through it.
    /// </summary>
    internal static AttributeData? FindNameOverrideAttribute(
        this ISymbol symbol,
        TargetLanguage? target = null
    )
    {
        AttributeData? untargeted = null;

        foreach (var attr in symbol.GetAttributes())
        {
            if (attr.AttributeClass?.Name is not ("NameAttribute" or "Name"))
                continue;

            // Two constructor shapes exist: (string name) → untargeted; and
            // (TargetLanguage target, string name) → per-target. Roslyn surfaces
            // the enum as its backing integer value in ConstructorArguments.
            if (attr.ConstructorArguments is [{ Value: string }])
            {
                untargeted = attr;
                continue;
            }

            if (
                attr.ConstructorArguments is [{ Value: int targetValue }, { Value: string }, ..]
                && target is TargetLanguage wanted
                && (int)wanted == targetValue
            )
            {
                // Exact match — early return, no need to scan further.
                return attr;
            }
        }

        return untargeted;
    }

    /// <summary>
    /// The name a <c>[Name]</c> attribute carries, in either constructor
    /// shape; <c>null</c> for a malformed attribute.
    /// </summary>
    internal static string? NameOverrideValueOf(AttributeData attribute) =>
        attribute.ConstructorArguments switch
        {
            [{ Value: string untargeted }] => untargeted,
            [{ Value: int }, { Value: string targeted }, ..] => targeted,
            _ => null,
        };

    public static bool HasTranspile(this ISymbol symbol) => HasAttribute(symbol, "Transpile");

    public static bool HasStringEnum(this ISymbol symbol) => HasAttribute(symbol, "StringEnum");

    /// <summary>
    /// The text a <c>[StringEnum]</c> member is emitted as: its <c>[Name]</c>
    /// override, or its C# name.
    /// </summary>
    public static string StringEnumValueOf(IFieldSymbol member) =>
        GetNameOverride(member) ?? member.Name;

    public static bool HasFlags(this ISymbol symbol) =>
        HasAttribute(symbol, "Flags") || HasAttribute(symbol, "FlagsAttribute");

    /// <summary>
    /// Target-agnostic overload: matches untargeted <c>[Ignore]</c>, including
    /// opt-in inheritance (FR-114). Callers that know which backend they are
    /// emitting for should prefer the target-aware overload below so a
    /// <c>[Ignore(TargetLanguage.Dart)]</c> doesn't silently suppress a member
    /// on the TS side.
    /// </summary>
    public static bool HasIgnore(this ISymbol symbol) => HasIgnore(symbol, target: null);

    /// <summary>
    /// Target-aware <c>[Ignore]</c> lookup. Returns true when either an
    /// untargeted <c>[Ignore]</c> is present or a <c>[Ignore(target)]</c> for
    /// the given <paramref name="target"/>. Per-target occurrences for a
    /// different target are treated as absent — they do not suppress the
    /// member on the current target.
    /// An applicable <c>Inherited = true</c> occurrence on an overridden
    /// declaration or implemented interface member also ignores this member.
    /// </summary>
    public static bool HasIgnore(this ISymbol symbol, TargetLanguage? target) =>
        IgnoreResults.GetValue(symbol, static _ => new()).GetOrCompute(symbol, target);

    /// <summary>
    /// The interfaces that reach <paramref name="type"/>'s emitted heritage clause
    /// (<c>implements</c> for classes/records/structs, <c>extends</c> for interfaces).
    /// An interface ignored for <paramref name="target"/> is .NET-only, so it is
    /// erased instead of raising <c>MS0013</c> (#247) — and replaced by its own kept
    /// base interfaces (recursively), so erasing <c>IDotNetOnly : IKept</c> keeps
    /// <c>IKept</c> on the type. Results keep declaration order without duplicates;
    /// the erased interface's members stay on the type as ordinary members.
    /// </summary>
    public static IReadOnlyList<INamedTypeSymbol> EmittedInterfaces(
        INamedTypeSymbol type,
        TargetLanguage? target
    )
    {
        var emitted = new List<INamedTypeSymbol>();

        var included = new HashSet<INamedTypeSymbol>(
            type.Interfaces.Where(iface => !HasIgnore(iface, target)),
            SymbolEqualityComparer.Default
        );

        foreach (var iface in type.Interfaces)
        {
            if (HasIgnore(iface, target))
                AddKeptBaseInterfaces(iface, target, emitted, included);
            else
                emitted.Add(iface);
        }

        return emitted;
    }

    private static void AddKeptBaseInterfaces(
        INamedTypeSymbol erased,
        TargetLanguage? target,
        List<INamedTypeSymbol> emitted,
        HashSet<INamedTypeSymbol> included
    )
    {
        foreach (var baseInterface in erased.Interfaces)
        {
            if (HasIgnore(baseInterface, target))
                AddKeptBaseInterfaces(baseInterface, target, emitted, included);
            else if (included.Add(baseInterface))
                emitted.Add(baseInterface);
        }
    }

    /// <summary>
    /// Shared matcher for per-target "flag" attributes (e.g. <c>[Ignore]</c>)
    /// that carry only an optional <see cref="TargetLanguage"/>.
    /// <para>Match rules:</para>
    /// <list type="bullet">
    ///   <item>An <em>untargeted</em> occurrence (<c>[Attr]</c>) satisfies every
    ///   caller, regardless of <paramref name="target"/>.</item>
    ///   <item>A <em>targeted</em> occurrence (<c>[Attr(target)]</c>) only satisfies
    ///   callers passing the exact same <paramref name="target"/>. A caller
    ///   passing <c>null</c> (target-agnostic queries such as the legacy
    ///   <see cref="IsTranspilable(this ISymbol, bool, IAssemblySymbol?)"/>)
    ///   does <b>not</b> match a targeted occurrence — otherwise
    ///   <c>[Ignore(TargetLanguage.Dart)]</c> would suppress TS discovery too.</item>
    /// </list>
    /// </summary>
    private static bool HasTargetableFlag(
        ISymbol symbol,
        string attributeShortName,
        TargetLanguage? target,
        bool requireInherited = false
    )
    {
        var attributeName = attributeShortName + "Attribute";

        foreach (var attr in symbol.GetAttributes())
        {
            if (
                attr.AttributeClass?.Name != attributeShortName
                && attr.AttributeClass?.Name != attributeName
            )
                continue;

            if (
                requireInherited
                && !attr.NamedArguments.Any(argument =>
                    argument.Key == "Inherited" && argument.Value.Value is true
                )
            )
                continue;

            // Untargeted form — constructor with no args. Matches every caller.
            if (attr.ConstructorArguments.Length == 0)
                return true;

            // Targeted form — single TargetLanguage arg (surfaces as int).
            // Only matches a non-null caller that asked for the same target;
            // target-null callers fall through so a Dart-specific flag cannot
            // poison TS discovery paths (see IsTranspilable).
            if (
                attr.ConstructorArguments.Length == 1
                && attr.ConstructorArguments[0].Value is int targetValue
                && target is TargetLanguage wanted
                && (int)wanted == targetValue
            )
                return true;
        }

        return false;
    }

    public static bool HasModule(this ISymbol symbol) => HasAttribute(symbol, "Module");

    public static bool HasExportedAsModule(this ISymbol symbol) =>
        HasAttribute(symbol, "ExportedAsModule");

    public static bool HasImport(this ISymbol symbol) => HasAttribute(symbol, "Import");

    public static bool HasEmit(this ISymbol symbol) => HasAttribute(symbol, "Emit");

    public static string? GetEmitTemplate(this ISymbol symbol) =>
        symbol
            .GetAttributes()
            .FirstOrDefault(a => a.AttributeClass?.Name is "EmitAttribute" or "Emit")
            ?.ConstructorArguments.FirstOrDefault()
            .Value as string;

    public static bool HasName(this ISymbol symbol) => HasAttribute(symbol, "Name");

    public static bool HasGenerateGuard(this ISymbol symbol) =>
        HasAttribute(symbol, "GenerateGuard");

    public static bool HasModuleEntryPoint(this ISymbol symbol) =>
        HasAttribute(symbol, "ModuleEntryPoint");

    public static bool HasPlainObject(this ISymbol symbol) => HasAttribute(symbol, "PlainObject");

    /// <summary>
    /// Reads <c>[Optional]</c> from the
    /// <c>Metano.Annotations.TypeScript</c> namespace. TS-specific
    /// attribute — callers outside the TS target should treat
    /// <c>true</c> as a no-op (the field stays nullable either way).
    /// Matches on the fully-qualified namespace so the unrelated
    /// <c>System.Runtime.InteropServices.OptionalAttribute</c> (which
    /// shares the same short name and is used by COM interop) is not
    /// mistaken for the Metano variant.
    /// </summary>
    public static bool HasOptional(this ISymbol symbol) =>
        HasTypeScriptAttribute(symbol, "Optional");

    /// <summary>
    /// Reads <c>[External]</c> from the
    /// <c>Metano.Annotations.TypeScript</c> namespace. TS-specific
    /// attribute marking the symbol as runtime-provided — no
    /// declaration is emitted for it. This helper only answers
    /// whether the attribute is present; the exact call-site shape
    /// (flatten vs. class-qualified access, per-member vs. class
    /// scope) is decided by the lowering pipeline. In the current
    /// slice, class-level <c>[External]</c> flattens static member
    /// access at the bridge; per-member lowering ships alongside the
    /// <c>[Ignore]</c> redefinition. Namespace-qualified match so
    /// unrelated <c>[External]</c> attributes from other libraries
    /// are not mistaken for the Metano variant.
    /// </summary>
    public static bool HasExternal(this ISymbol symbol) =>
        HasTypeScriptAttribute(symbol, "External");

    /// <summary>
    /// Whether the type, or any type containing it, is <c>[External]</c>: provided by
    /// the host and never emitted. A type nested in an <c>[External]</c> container is
    /// not emitted, so it is reached through the container's global like the container
    /// itself. Use <see cref="HasExternal"/> only where the literal attribute is meant.
    /// </summary>
    public static bool IsAmbient(this INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.ContainingType)
        {
            if (HasExternal(current))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Reads <c>[JsxComponentBuilder]</c> from the
    /// <c>Metano.Annotations.TypeScript</c> namespace. Marks the abstract
    /// base of a JSX component family (the marker carrier itself, not the
    /// concrete components that derive from it). Namespace-qualified match so
    /// unrelated attributes sharing the short name are not mistaken for the
    /// Metano variant.
    /// </summary>
    public static bool HasJsxComponentBuilder(this ISymbol symbol) =>
        HasTypeScriptAttribute(symbol, "JsxComponentBuilder");

    /// <summary>
    /// Reads the tag name from <c>[JsxNativeElement("tag")]</c> (in the
    /// <c>Metano.Annotations.TypeScript</c> namespace). Returns the
    /// constructor argument when present, or <c>null</c> otherwise. The
    /// attribute class has no <c>Attribute</c> suffix, so the match accepts
    /// both spellings defensively. Namespace-qualified so unrelated
    /// attributes are not mistaken for the Metano variant.
    /// </summary>
    public static string? GetJsxNativeElementTag(this ISymbol symbol)
    {
        var attr = symbol
            .GetAttributes()
            .FirstOrDefault(a => IsMetanoTsAttribute(a, "JsxNativeElement"));
        if (attr is null || attr.ConstructorArguments.Length == 0)
            return null;
        return attr.ConstructorArguments[0].Value as string;
    }

    /// <summary>
    /// Walks the <see cref="INamedTypeSymbol.BaseType"/> chain and returns
    /// <c>true</c> when any base carries <c>[JsxComponentBuilder]</c>. The
    /// type's own attribute is not consulted — a component is recognized by
    /// the marker on one of its bases (the abstract builder), not on itself.
    /// </summary>
    public static bool DerivesFromJsxComponentBuilder(this INamedTypeSymbol type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current.HasJsxComponentBuilder())
                return true;
        }
        return false;
    }

    /// <summary>
    /// True when <paramref name="type"/> is a JSX <em>component</em> — a type a
    /// JSX backend emits as a function component. The single predicate both the
    /// type-semantics extractor and the type-ref mapper consult.
    /// <para>
    /// Three conditions must all hold:
    /// <list type="bullet">
    ///   <item>it derives (transitively) from a <c>[JsxComponentBuilder]</c>
    ///   base — that is the marker of the component family;</item>
    ///   <item>it is <em>not</em> the abstract marker carrier itself — the base
    ///   that carries <c>[JsxComponentBuilder]</c> is the family root, not an
    ///   emittable component;</item>
    ///   <item>it is <em>not</em> a native element (<c>[JsxNativeElement]</c>) —
    ///   <c>Html.Div</c> derives from the builder base yet must lower to the
    ///   intrinsic <c>&lt;div&gt;</c>, not a <c>&lt;Div/&gt;</c> component.</item>
    /// </list>
    /// </para>
    /// </summary>
    public static bool IsJsxComponent(this INamedTypeSymbol type) =>
        type.DerivesFromJsxComponentBuilder()
        && !type.HasJsxComponentBuilder()
        && type.GetJsxNativeElementTag() is null;

    /// <summary>
    /// True when <paramref name="type"/> is renderable in a JSX value
    /// position: it is a component (derives from a <c>[JsxComponentBuilder]</c>
    /// base), OR it carries <c>[JsxNativeElement]</c>, OR it is an
    /// <c>[Import]</c>/<c>[External]</c>-typed library renderable that is (or
    /// is implicitly convertible to) the marked <c>JsxElement</c> type.
    /// </summary>
    public static bool IsJsxRenderable(this ITypeSymbol type)
    {
        if (type is INamedTypeSymbol named && named.DerivesFromJsxComponentBuilder())
            return true;

        if (type.GetJsxNativeElementTag() is not null)
            return true;

        // Imported renderable (FR-022): a library-provided element typed as
        // the marked JsxElement. Recognize when the type itself carries
        // [Import] or is ambient ([External] / nested in [External]) and
        // is/derives-from the marked element type.
        if (
            (type.HasImport() || (type is INamedTypeSymbol ambient && ambient.IsAmbient()))
            && IsMarkedJsxElementType(type)
        )
            return true;

        return false;
    }

    /// <summary>
    /// True when <paramref name="member"/> is a JSX element base's
    /// children-collection slot: a property or field whose type is an array (or
    /// array-like collection) of the marked <c>[External] JsxElement</c> type
    /// (e.g. <c>JsxElement[]? Children</c> on the element base or on a
    /// <c>solid-router</c> <c>Route</c>). A JSX backend routes an assignment to
    /// such a member into the element's children — by this resolved shape, never
    /// by the literal member name — so a binding may name its slot anything.
    /// </summary>
    public static bool IsJsxChildrenSlot(this ISymbol member)
    {
        var memberType = member switch
        {
            IPropertySymbol property => property.Type,
            IFieldSymbol field => field.Type,
            _ => null,
        };
        var elementType = memberType switch
        {
            IArrayTypeSymbol array => array.ElementType,
            INamedTypeSymbol { TypeArguments.Length: 1 } named when named.IsCollectionLike() =>
                named.TypeArguments[0],
            _ => null,
        };
        return elementType is not null && IsMarkedJsxElementType(elementType);
    }

    /// <summary>
    /// v1 recognition heuristic for the abstract element type that
    /// <c>IJsxComponentBuilder&lt;TSelf, TElement&gt;</c> uses as
    /// <c>TElement</c>: a type (or one of its bases) named <c>JsxElement</c>
    /// that is ambient (<c>[External]</c> or nested in <c>[External]</c>).
    /// Pragmatic on purpose — a precise
    /// resolution of the open generic's <c>TElement</c> argument is deferred
    /// until a binding needs more than the name-plus-marker check.
    /// <para>
    /// Public so the JSX-position validator (MS0026) can ask whether a
    /// <em>position's expected/converted type</em> is the marked element — i.e.
    /// whether the source actually expects a renderable there — before judging
    /// the concrete constructed type's classification.
    /// </para>
    /// </summary>
    public static bool IsMarkedJsxElementType(ITypeSymbol type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (
                current.Name == "JsxElement"
                && current is INamedTypeSymbol namedCurrent
                && namedCurrent.IsAmbient()
            )
                return true;
        }

        return false;
    }

    /// <summary>
    /// Reads <c>[This]</c> from <c>Metano.Annotations</c>. Marks
    /// the first parameter of a delegate (or inlinable method) as
    /// the JavaScript <c>this</c> receiver so backends that support
    /// the rebind can drop the parameter from the positional list
    /// and emit it as the function type's synthetic <c>this</c>
    /// annotation. Namespace-qualified match so unrelated
    /// <c>[This]</c> attributes from other libraries are not
    /// mistaken for the Metano variant.
    /// </summary>
    public static bool HasThis(this ISymbol symbol) =>
        symbol
            .GetAttributes()
            .Any(a =>
                a.AttributeClass?.Name is ("ThisAttribute" or "This")
                && a.AttributeClass?.ContainingNamespace?.ToDisplayString() == "Metano.Annotations"
            );

    /// <summary>
    /// True when the symbol carries <c>[ObjectArgs]</c> from
    /// <c>Metano.Annotations</c>, asking the transpiler to lower its
    /// parameter list as a single object literal at the TypeScript
    /// surface (JSX-style "props as object"). Applies to methods,
    /// constructors, and classes (class-level form propagates to the
    /// primary constructor).
    /// </summary>
    public static bool HasObjectArgs(this ISymbol symbol) =>
        symbol
            .GetAttributes()
            .Any(a =>
                a.AttributeClass?.Name is ("ObjectArgsAttribute" or "ObjectArgs")
                && a.AttributeClass?.ContainingNamespace?.ToDisplayString() == "Metano.Annotations"
            );

    /// <summary>
    /// Reads <c>[Inline]</c> from <c>Metano.Annotations</c>. Marks
    /// a <c>static readonly</c> field or a <c>static</c> property
    /// for use-site substitution — every reference to the member is
    /// replaced by its initializer (or getter expression) before
    /// lowering. Namespace-qualified match so unrelated
    /// <c>[Inline]</c> attributes from other libraries are not
    /// mistaken for the Metano variant.
    /// </summary>
    public static bool HasInline(this ISymbol symbol) =>
        symbol
            .GetAttributes()
            .Any(a =>
                a.AttributeClass?.Name is ("InlineAttribute" or "Inline")
                && a.AttributeClass?.ContainingNamespace?.ToDisplayString() == "Metano.Annotations"
            );

    /// <summary>
    /// Reads the <see cref="Metano.Annotations.InlineMode"/> argument from a
    /// member's <c>[Inline]</c> attribute. Returns
    /// <see cref="Metano.Annotations.InlineMode.Materialize"/> when the
    /// attribute is absent or its constructor argument is missing — matching
    /// the attribute's own default.
    /// </summary>
    public static Metano.Annotations.InlineMode GetInlineMode(this ISymbol symbol)
    {
        var attr = FindInlineAttribute(symbol);
        if (attr is null && symbol.ContainingType is { } containing)
            attr = FindInlineAttribute(containing);
        if (attr is null || attr.ConstructorArguments.Length == 0)
            return Metano.Annotations.InlineMode.Materialize;
        var raw = attr.ConstructorArguments[0].Value;
        return raw is int value
            ? (Metano.Annotations.InlineMode)value
            : Metano.Annotations.InlineMode.Materialize;
    }

    private static AttributeData? FindInlineAttribute(ISymbol symbol) =>
        symbol
            .GetAttributes()
            .FirstOrDefault(a =>
                a.AttributeClass?.Name is ("InlineAttribute" or "Inline")
                && a.AttributeClass?.ContainingNamespace?.ToDisplayString() == "Metano.Annotations"
            );

    /// <summary>
    /// True when the member is effectively inline-marked — either
    /// directly via <c>[Inline]</c> or because its containing static
    /// class carries <c>[Inline]</c> as a propagation directive
    /// (catalog-style classes whose entries all inline). Only static
    /// fields, properties, and methods qualify; the propagation
    /// silently skips members that cannot satisfy <c>[Inline]</c>
    /// (instance members, void methods, multi-statement bodies) and
    /// the validator surfaces those as MS0016 separately.
    /// </summary>
    public static bool IsInlineMember(this ISymbol symbol) =>
        symbol.HasInline() || HasInheritedInlineFromStaticClass(symbol);

    /// <summary>
    /// The member carries <c>[CompilerGenerated]</c>: a member the compiler
    /// synthesized (a record's <c>Equals</c>, an auto-property accessor) as a
    /// referenced assembly shows it, where <see cref="ISymbol.IsImplicitlyDeclared"/>
    /// is <c>false</c>. The attribute survives in reference assemblies.
    /// </summary>
    public static bool IsCompilerGenerated(this ISymbol symbol) =>
        symbol
            .GetAttributes()
            .Any(attribute =>
                attribute.AttributeClass
                    is {
                        Name: "CompilerGeneratedAttribute",
                        ContainingNamespace.Name: "CompilerServices"
                    }
            );

    /// <summary>
    /// The C# compiler synthesized a backing field for the property: an auto-property,
    /// or one whose accessors use <c>field</c>. A referenced assembly imports no private
    /// fields, so there this reads as <c>false</c>.
    /// </summary>
    public static bool HasSynthesizedBackingField(this IPropertySymbol property) =>
        property
            .ContainingType.GetMembers()
            .OfType<IFieldSymbol>()
            .Any(field => SymbolEqualityComparer.Default.Equals(field.AssociatedSymbol, property));

    /// <summary>A user-defined operator or conversion (<c>operator +</c>, <c>implicit operator</c>).</summary>
    public static bool IsUserDefinedOperatorOrConversion(this IMethodSymbol method) =>
        method.MethodKind is MethodKind.UserDefinedOperator or MethodKind.Conversion;

    /// <summary>
    /// A method whose every call site is rewritten, so it is never declared as a
    /// member. <c>[Emit]</c> methods are inline templates with no real body: a
    /// declaration would be a stub whose generated body is never called.
    /// <c>[Import]</c> methods follow the same contract (every call site is
    /// rewritten to the imported identifier), and so do <c>[Inline]</c> members
    /// (<see cref="IsInlineMember"/>).
    /// </summary>
    public static bool IsInlinedAtCallSite(this IMethodSymbol method) =>
        method.HasEmit() || method.GetImport() is not null || method.IsInlineMember();

    private static bool HasInheritedInlineFromStaticClass(ISymbol symbol)
    {
        // Reduced extension calls (`value.Method()`) surface a non-static
        // method symbol whose `ReducedFrom` points back at the actual
        // static declaration. Unreduce so propagation lookups see the
        // same member identity regardless of call syntax.
        var canonical = symbol is IMethodSymbol method
            ? (ISymbol)(method.ReducedFrom ?? method)
            : symbol;
        if (!canonical.IsStatic)
            return false;
        var containing = canonical.ContainingType;
        if (containing is null || !containing.IsStatic || !containing.HasInline())
            return false;
        return canonical switch
        {
            IFieldSymbol field => field.IsReadOnly && HasFieldInitializerSyntax(field),
            IPropertySymbol property => HasExpressionBodiedGetterSyntax(property),
            IMethodSymbol m
                when m.MethodKind
                    is not (
                        MethodKind.Constructor
                        or MethodKind.StaticConstructor
                        or MethodKind.PropertyGet
                        or MethodKind.PropertySet
                    ) => HasInlinableMethodBodySyntax(m),
            _ => false,
        };
    }

    private static bool HasFieldInitializerSyntax(IFieldSymbol field)
    {
        foreach (var reference in field.DeclaringSyntaxReferences)
        {
            if (
                reference.GetSyntax()
                    is Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax declarator
                && declarator.Initializer is not null
            )
                return true;
        }
        return false;
    }

    private static bool HasExpressionBodiedGetterSyntax(IPropertySymbol property)
    {
        foreach (var reference in property.DeclaringSyntaxReferences)
        {
            if (
                reference.GetSyntax()
                is not Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax decl
            )
                continue;
            if (decl.ExpressionBody is not null)
                return true;
            if (decl.AccessorList is { } accessorList)
            {
                foreach (var accessor in accessorList.Accessors)
                {
                    if (
                        accessor.IsKind(
                            Microsoft.CodeAnalysis.CSharp.SyntaxKind.GetAccessorDeclaration
                        ) && accessor.ExpressionBody is not null
                    )
                        return true;
                }
            }
        }
        return false;
    }

    private static bool HasInlinableMethodBodySyntax(IMethodSymbol method)
    {
        foreach (var reference in method.DeclaringSyntaxReferences)
        {
            if (
                reference.GetSyntax()
                is not Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax decl
            )
                continue;
            if (decl.ExpressionBody is not null)
                return true;
            if (
                decl.Body is { Statements: { Count: 1 } statements }
                && statements[0]
                    is Microsoft.CodeAnalysis.CSharp.Syntax.ReturnStatementSyntax
                    {
                        Expression: not null,
                    }
            )
                return true;
        }
        return false;
    }

    /// <summary>
    /// Reads <c>[Constant]</c> from <c>Metano.Annotations</c>. Marks
    /// a parameter or field whose value must be a compile-time
    /// constant literal. Used by downstream lowering
    /// (<c>[Emit]</c> / <c>[Inline]</c>) to guarantee the value is
    /// known at compile time. Namespace-qualified match so unrelated
    /// <c>[Constant]</c> attributes from other libraries are not
    /// mistaken for the Metano variant.
    /// </summary>
    public static bool HasConstant(this ISymbol symbol) =>
        symbol
            .GetAttributes()
            .Any(a =>
                a.AttributeClass?.Name is ("ConstantAttribute" or "Constant")
                && a.AttributeClass?.ContainingNamespace?.ToDisplayString() == "Metano.Annotations"
            );

    /// <summary>
    /// Reads <c>[NoContainer]</c> from <c>Metano.Annotations</c>. Static
    /// class whose scope vanishes at every call site — no
    /// <c>.ts</c> file, and static member access drops the enclosing
    /// class name (<c>HtmlElementType.Div</c> → <c>Div</c>). Members
    /// inside emit per their own attributes (plain body → top-level
    /// function, <c>[External]</c> → ambient, <c>[Emit]</c> → template,
    /// <c>[Inline]</c> → expansion, <c>[Ignore]</c> → dropped).
    /// Subsumes <c>[ExportedAsModule]</c> (deprecated) and fixes the
    /// latent call-site flatten bug.
    /// </summary>
    public static bool HasNoContainer(this ISymbol symbol) =>
        symbol
            .GetAttributes()
            .Any(a =>
                a.AttributeClass?.Name is ("NoContainerAttribute" or "NoContainer")
                && a.AttributeClass?.ContainingNamespace?.ToDisplayString() == "Metano.Annotations"
            );

    /// <summary>
    /// True when the type emits no container: <c>[NoContainer]</c> or its deprecated
    /// predecessor <c>[ExportedAsModule]</c>. Its static methods become top-level
    /// functions, so both its declaration and its qualified call sites flatten
    /// (<c>Module.Count(x)</c> lowers to the bare imported function <c>count(x)</c>).
    /// </summary>
    public static bool IsContainerless(this ISymbol symbol) =>
        HasNoContainer(symbol) || HasExportedAsModule(symbol);

    /// <summary>
    /// Whether a type declares extension members: a classic <c>this T</c>
    /// extension method or a C# 14 <c>extension(...)</c> block member, excluding
    /// declarations ignored for the target (#858). The cached declarations are
    /// target-neutral; an ignore is evaluated for each target, including metadata.
    /// </summary>
    public static bool HasExtensionMembers(this INamedTypeSymbol type, TargetLanguage? target) =>
        ExtensionMemberHolders
            .GetValue(type.OriginalDefinition, DeclaredExtensionMembers)
            .Any(member => !HasIgnore(member, target));

    /// <summary>
    /// Whether a static class holding extension members is one the toolchain emits
    /// itself (#554): transpiled for <paramref name="target"/>, not containerless (that
    /// is <see cref="IsContainerless"/>) and bound to no runtime declaration
    /// (<c>[Import]</c>, <c>[External]</c>). A BCL class such as <c>Enumerable</c>, a
    /// type of a plain metadata reference and a bound class are not, so their static
    /// calls keep the class qualifier. A target that emits such a class as a module of
    /// functions flattens exactly the static calls into these types.
    /// </summary>
    public static bool IsEmittedExtensionContainer(
        this INamedTypeSymbol type,
        TargetLanguage? target
    ) =>
        type is { IsStatic: true }
        && !type.IsContainerless()
        && !HasImport(type)
        && !type.IsAmbient()
        && Extraction.IrTypeRefMapper.IsTranspilableType(type, target)
        && type.HasExtensionMembers(target);

    /// <summary>The shared target-aware static module shape for declarations and calls (#858).</summary>
    public static bool DeclaresModuleFunctions(
        this INamedTypeSymbol type,
        TargetLanguage? target
    ) => type.IsStatic && (type.IsContainerless() || type.IsEmittedExtensionContainer(target));

    /// <summary>
    /// Whether a type declares its static fields and properties as module variables
    /// for a target that emits extension containers as modules: a containerless
    /// class (#314) or an emitted extension container (#859). Call sites read such
    /// members as bare identifiers, so the module must declare them. Unlike
    /// <see cref="DeclaresModuleFunctions"/>, a non-static containerless class (already
    /// reported as MS0015) still counts, so its module-state checks keep running.
    /// </summary>
    public static bool DeclaresModuleVariables(
        this INamedTypeSymbol type,
        TargetLanguage? target
    ) => type.IsContainerless() || type.IsEmittedExtensionContainer(target);

    /// <summary>
    /// Classic methods and the actual declarations of C# 14 extension blocks.
    /// Roslyn exposes the block's type in both source and metadata (#761);
    /// a block alone is not a surviving extension member.
    /// </summary>
    private static List<ISymbol> DeclaredExtensionMembers(INamedTypeSymbol type) =>
        type.GetMembers()
            .OfType<IMethodSymbol>()
            .Where(method => method is { IsExtensionMethod: true, MethodKind: MethodKind.Ordinary })
            .Cast<ISymbol>()
            .Concat(
                type.ExtensionBlockMembers()
                    .Where(member =>
                        member
                            is IMethodSymbol
                                {
                                    MethodKind: MethodKind.Ordinary
                                        or MethodKind.UserDefinedOperator
                                        or MethodKind.Conversion
                                }
                                or IPropertySymbol
                    )
            )
            .ToList();

    /// <summary>
    /// The members declared inside the C# 14 <c>extension</c> blocks of
    /// <paramref name="type"/>, which Roslyn holds on the blocks' own types.
    /// </summary>
    public static IEnumerable<ISymbol> ExtensionBlockMembers(this INamedTypeSymbol type) =>
        type.GetTypeMembers()
            .Where(block => block.IsExtension)
            .SelectMany(block => block.GetMembers());

    /// <summary>
    /// Whether a target emits this member of an extension block: any one that is
    /// not <c>[Ignore]</c>d, of any accessibility. An accessor is judged by its
    /// property or indexer. Whether an operator is lowered at all is <see
    /// cref="IsLoweredExtensionBlockMember"/>'s question.
    /// </summary>
    public static bool IsEmittedExtensionBlockMember(this ISymbol member, TargetLanguage? target) =>
        !HasIgnore((member as IMethodSymbol)?.AssociatedSymbol ?? member, target);

    /// <summary>
    /// Whether an extension-block member becomes module functions: an emitted one
    /// (<see cref="IsEmittedExtensionBlockMember"/>) that, if it is an operator,
    /// <see cref="Extraction.ExtensionOperators"/> lowers. That depends on whether
    /// the block's class is emitted, so the walk that computes reachability cannot
    /// ask it.
    /// </summary>
    public static bool IsLoweredExtensionBlockMember(this ISymbol member, TargetLanguage? target) =>
        member.IsEmittedExtensionBlockMember(target)
        && (
            member is not IMethodSymbol method
            || Extraction.ExtensionOperators.ContainerOf(method) is not { } container
            || Extraction.ExtensionOperators.UnsupportedReasonOf(method, container, target) is null
        );

    /// <summary>
    /// Whether other files may import an emitted extension-block member (<see
    /// cref="IsEmittedExtensionBlockMember"/>): any one but a private one, which
    /// stays local to its module.
    /// </summary>
    public static bool IsExportedExtensionBlockMember(
        this ISymbol member,
        TargetLanguage? target
    ) =>
        member.DeclaredAccessibility is not Accessibility.Private
        && member.IsEmittedExtensionBlockMember(target);

    /// <summary>
    /// Whether the method is one module function a target emits (spec 013
    /// FR-032): an ordinary static (<see cref="IsOrdinaryStatic"/>) of any
    /// accessibility — a private helper is emitted beside the functions that
    /// call it (#609) — that none of the exclusions drops: <c>[Ignore]</c>, a
    /// call-site lowering (<see cref="IsInlinedAtCallSite"/>), a member
    /// declared inside a C# 14 <c>extension</c> block (emitted from the block
    /// instead), a property accessor or a <c>get_</c>/<c>set_</c>-named
    /// helper. The one definition the module-function extractor, the barrel
    /// claim pass and the call-site binding share; <see
    /// cref="IsExportedModuleFunction"/> narrows it to what other files import.
    /// </summary>
    public static bool IsEmittedModuleFunction(this IMethodSymbol method, TargetLanguage? target) =>
        IsOrdinaryStatic(method)
        && !HasIgnore(method, target)
        && !method.IsInlinedAtCallSite()
        && !IsDeclaredInsideExtensionBlock(method)
        && method.AssociatedSymbol is not IPropertySymbol
        && !method.Name.StartsWith("get_", StringComparison.Ordinal)
        && !method.Name.StartsWith("set_", StringComparison.Ordinal);

    /// <summary>
    /// Whether the method is an emitted module function other files may import (<see
    /// cref="IsEmittedModuleFunction"/>): any one but a private helper, which stays
    /// local to its module. The export registries read this one.
    /// </summary>
    public static bool IsExportedModuleFunction(
        this IMethodSymbol method,
        TargetLanguage? target
    ) =>
        method.DeclaredAccessibility is not Accessibility.Private
        && IsEmittedModuleFunction(method, target);

    /// <summary>
    /// Whether the method's declaring syntax sits inside a C# 14
    /// <c>extension(R r) { … }</c> block: Roslyn surfaces block members both
    /// lifted onto the static class and on the block's synthetic type, and
    /// the lifted view walks up to the block's declaration.
    /// </summary>
    private static bool IsDeclaredInsideExtensionBlock(IMethodSymbol method)
    {
        foreach (var syntaxRef in method.DeclaringSyntaxReferences)
        {
            for (var node = syntaxRef.GetSyntax().Parent; node is not null; node = node.Parent)
            {
                // No SyntaxKind member in Roslyn 5.3 — the extension block
                // declares itself only as a node kind string.
                if (node.Kind().ToString() == "ExtensionBlockDeclaration")
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether the method is an ordinary static — classic extensions included,
    /// whose receiver Roslyn already exposes as the first parameter: the shape
    /// every module function starts from.
    /// </summary>
    private static bool IsOrdinaryStatic(IMethodSymbol method) =>
        method.IsStatic && method.MethodKind == MethodKind.Ordinary;

    /// <summary>
    /// A member of a C# 14 <c>extension(R r) { … }</c> block: Roslyn declares it
    /// on the block's unnamed type, nested in the static class that holds it.
    /// </summary>
    public static bool IsExtensionBlockMember(this ISymbol member) =>
        member.ContainingType is { Name: "", ContainingType.IsStatic: true };

    /// <summary>
    /// The class that declares <paramref name="member"/>: for a member of an
    /// <c>extension</c> block, whose own type has no name, the class that holds
    /// the block.
    /// </summary>
    public static INamedTypeSymbol? DeclaringClass(this ISymbol member) =>
        member.IsExtensionBlockMember()
            ? member.ContainingType.ContainingType
            : member.ContainingType;

    /// <summary>
    /// Reads <c>[StrictUnionGuard]</c> from the
    /// <c>Metano.Annotations.TypeScript</c> namespace. When present on
    /// a <c>[GenerateGuard]</c> abstract base, the emitted guard
    /// dispatches per-variant shape validation to the variants' guards
    /// (from its own guard module, spec 011 FR-029) instead of relying on
    /// the discriminator-only narrow. Namespace-qualified match so
    /// unrelated <c>[StrictUnionGuard]</c> attributes from other
    /// libraries cannot be mistaken for the Metano variant.
    /// </summary>
    public static bool HasStrictUnionGuard(this ISymbol symbol) =>
        HasTypeScriptAttribute(symbol, "StrictUnionGuard");

    /// <summary>
    /// Reads <c>[JsTuple]</c> from the
    /// <c>Metano.Annotations.TypeScript</c> namespace. Marks a positional
    /// record as a JS array-tuple (the array-shape sibling of
    /// <c>[PlainObject]</c>): standalone it lowers to a tuple type alias
    /// <c>= [T0, T1, …]</c>; combined with <c>[Import]</c> it is erased and
    /// resolves to the imported library tuple. TS-specific — callers outside
    /// the TypeScript target should treat <c>true</c> as a no-op.
    /// Namespace-qualified match so unrelated <c>[JsTuple]</c> attributes
    /// from other libraries are not mistaken for the Metano variant.
    /// </summary>
    public static bool HasJsTuple(this ISymbol symbol) => HasTypeScriptAttribute(symbol, "JsTuple");

    /// <summary>
    /// Reads <c>[JsCallable]</c> from the
    /// <c>Metano.Annotations.TypeScript</c> namespace. Marks an erased
    /// interface modeling a JS callable value; calls to its <c>Invoke(…)</c>
    /// member(s) lower to direct receiver invocation. TS-specific — callers
    /// outside the TypeScript target should treat <c>true</c> as a no-op.
    /// Namespace-qualified match so unrelated <c>[JsCallable]</c> attributes
    /// from other libraries are not mistaken for the Metano variant.
    /// </summary>
    public static bool HasJsCallable(this ISymbol symbol) =>
        HasTypeScriptAttribute(symbol, "JsCallable");

    /// <summary>
    /// The sole member name a <c>[JsCallable]</c> interface may declare — the
    /// conventional .NET call-operation name (mirrors delegate <c>.Invoke</c>).
    /// Shared by the invoke-lowering predicate and the MS0028 validator so the
    /// magic string lives in one place.
    /// </summary>
    public const string JsCallableInvokeMember = "Invoke";

    /// <summary>
    /// True when <paramref name="method"/> is the <c>Invoke</c> member of a
    /// <c>[JsCallable]</c> interface — the shape the expression bridge lowers
    /// to a direct receiver call (<c>recv.Invoke(args)</c> → <c>recv(args)</c>).
    /// Matches by member name (<c>Invoke</c>) plus the
    /// <see cref="HasJsCallable"/> marker on the containing type, so any
    /// overload of <c>Invoke</c> qualifies regardless of arity.
    /// </summary>
    public static bool IsJsCallableInvoke(IMethodSymbol method) =>
        method.Name == JsCallableInvokeMember
        && method.ContainingType is { } containing
        && containing.HasJsCallable();

    /// <summary>
    /// Returns the primary (positional) constructor of <paramref name="type"/>
    /// when it declares one with at least one parameter — the positional shape
    /// <c>[JsTuple]</c> needs. Probes the declaring syntax for a
    /// <c>TypeDeclarationSyntax</c> carrying a <c>ParameterList</c> (records and
    /// C# 12 primary constructors). Returns <c>null</c> when the type has no
    /// positional constructor. Single source of truth for both the
    /// element-index resolution (<see cref="GetJsTupleElementIndex"/>) and the
    /// MS0027 positional-shape validation in <c>CSharpSourceFrontend</c>.
    /// </summary>
    public static IMethodSymbol? GetPositionalPrimaryConstructor(INamedTypeSymbol type) =>
        type.InstanceConstructors.FirstOrDefault(c =>
            c.Parameters.Length > 0
            && c.DeclaringSyntaxReferences.Any(r =>
                r.GetSyntax() is TypeDeclarationSyntax { ParameterList: not null }
            )
        );

    /// <summary>
    /// Resolves the positional index of <paramref name="member"/> within its
    /// <c>[JsTuple]</c> record's primary (positional) constructor. Returns the
    /// zero-based slot index when the containing type carries <c>[JsTuple]</c>
    /// and the member maps to a primary-constructor parameter (by name), or
    /// <c>-1</c> otherwise. The index drives positional element access
    /// (<c>value.Item</c> → <c>value[i]</c>) on a tuple-typed receiver.
    /// </summary>
    public static int GetJsTupleElementIndex(ISymbol member)
    {
        if (member.ContainingType is not { } containing || !containing.HasJsTuple())
            return -1;

        var primaryConstructor = GetPositionalPrimaryConstructor(containing);
        if (primaryConstructor is null)
            return -1;

        for (var i = 0; i < primaryConstructor.Parameters.Length; i++)
        {
            if (
                string.Equals(
                    primaryConstructor.Parameters[i].Name,
                    member.Name,
                    StringComparison.Ordinal
                )
            )
                return i;
        }

        return -1;
    }

    /// <summary>
    /// The kind and zero-based position of the positional element
    /// <paramref name="member"/> reads: a <c>[JsTuple]</c> record's positional
    /// member (<see cref="GetJsTupleElementIndex"/>), or a C# tuple element
    /// read by its name or as <c>ItemN</c> (<c>t.x</c>, <c>t.Item2</c>).
    /// <see cref="IrTupleElementKind.None"/> and <c>-1</c> for any other
    /// member, and for the elements from the eighth on, which C# nests in the
    /// tuple's <c>Rest</c> element.
    /// </summary>
    public static (IrTupleElementKind Kind, int Index) GetPositionalTupleElement(ISymbol member)
    {
        var jsTupleIndex = GetJsTupleElementIndex(member);

        if (jsTupleIndex >= 0)
            return (IrTupleElementKind.JsTuple, jsTupleIndex);

        var valueTupleIndex = GetValueTupleElementIndex(member);

        return valueTupleIndex >= 0
            ? (IrTupleElementKind.ValueTuple, valueTupleIndex)
            : (IrTupleElementKind.None, -1);
    }

    /// <summary>
    /// The position of a C# tuple element field: a named element and its
    /// <c>ItemN</c> alias both correspond to the default <c>ItemN</c> field,
    /// whose number is the one-based position. <c>-1</c> for any other member
    /// (<c>Rest</c> included) and for the elements C# nests in <c>Rest</c>.
    /// </summary>
    private static int GetValueTupleElementIndex(ISymbol member)
    {
        if (member is not IFieldSymbol { ContainingType.IsTupleType: true } field)
            return -1;

        var defaultName = (field.CorrespondingTupleField ?? field).Name;

        if (!TryParseItemPosition(defaultName, out var position))
            return -1;

        return position <= MaxFlatTupleArity ? position - 1 : -1;
    }

    /// <summary>
    /// The default name C# gives the tuple element at
    /// <paramref name="zeroBasedIndex"/> (<c>Item1</c> for 0).
    /// </summary>
    public static string TupleItemName(int zeroBasedIndex) =>
        TupleItemPrefix
        + (zeroBasedIndex + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The one-based <c>N</c> of a default tuple element name <c>ItemN</c>.</summary>
    private static bool TryParseItemPosition(string defaultName, out int position)
    {
        position = 0;

        return defaultName.StartsWith(TupleItemPrefix, StringComparison.Ordinal)
            && int.TryParse(defaultName.AsSpan(TupleItemPrefix.Length), out position);
    }

    /// <summary>
    /// Reads <c>[Discriminator("FieldName")]</c> from the
    /// <c>Metano.Annotations.TypeScript</c> namespace. Returns the
    /// discriminant field name (original C# casing) when the attribute
    /// is present, or <c>null</c> otherwise. Namespace-qualified match
    /// so unrelated <c>[Discriminator]</c> attributes from other
    /// libraries cannot be mistaken for the Metano variant. Callers
    /// outside the TypeScript target should treat a non-null result as
    /// a no-op (Dart / Kotlin have no equivalent narrowing
    /// convention).
    /// </summary>
    public static string? GetDiscriminatorFieldName(this ISymbol symbol) =>
        symbol
            .GetAttributes()
            .Where(a =>
                a.AttributeClass?.Name is ("DiscriminatorAttribute" or "Discriminator")
                && a.AttributeClass?.ContainingNamespace?.ToDisplayString()
                    == "Metano.Annotations.TypeScript"
            )
            .Select(a =>
                a.ConstructorArguments.Length > 0 ? a.ConstructorArguments[0].Value as string : null
            )
            .FirstOrDefault(s => s is not null);

    /// <summary>Reads the TypeScript closed-family discriminant name from the symbol's
    /// own configuration. Other targets ignore this annotation.</summary>
    public static string? GetClosedFamilyDiscriminantName(this ISymbol symbol) =>
        symbol.FindClosedFamilyAttribute()?.ConstructorArguments.FirstOrDefault().Value as string;

    /// <summary>The namespace-qualified closed-family configuration, including an
    /// invalid null name, so diagnostics can point to its application.</summary>
    public static AttributeData? FindClosedFamilyAttribute(this ISymbol symbol) =>
        symbol.GetAttributes().FirstOrDefault(a => IsMetanoTsAttribute(a, "ClosedFamily"));

    /// <summary>
    /// Reads the file name from <c>[EmitInFile("name")]</c> on a type symbol, or null
    /// when the attribute isn't present (in which case the type takes its own name as
    /// the file).
    /// </summary>
    public static string? GetEmitInFile(this ISymbol symbol)
    {
        var attr = symbol
            .GetAttributes()
            .FirstOrDefault(a => a.AttributeClass?.Name is "EmitInFileAttribute" or "EmitInFile");
        if (attr is null || attr.ConstructorArguments.Length == 0)
            return null;
        return attr.ConstructorArguments[0].Value as string;
    }

    /// <summary>
    /// Reads <c>[ExportVarFromBody("name", AsDefault = ?, InPlace = ?)]</c> from a method
    /// symbol. Returns null when the attribute isn't present.
    /// </summary>
    public static ExportVarFromBodyInfo? GetExportVarFromBody(this ISymbol symbol)
    {
        var attr = symbol
            .GetAttributes()
            .FirstOrDefault(a =>
                a.AttributeClass?.Name is "ExportVarFromBodyAttribute" or "ExportVarFromBody"
            );
        if (attr is null)
            return null;

        var name =
            attr.ConstructorArguments.Length > 0
                ? attr.ConstructorArguments[0].Value?.ToString()
                : null;
        if (name is null)
            return null;

        var asDefault = false;
        var inPlace = false;
        foreach (var named in attr.NamedArguments)
        {
            if (named.Key == "AsDefault" && named.Value.Value is bool ad)
                asDefault = ad;
            else if (named.Key == "InPlace" && named.Value.Value is bool ip)
                inPlace = ip;
        }

        return new ExportVarFromBodyInfo(name, asDefault, inPlace);
    }

    public sealed record ExportVarFromBodyInfo(string Name, bool AsDefault, bool InPlace);

    /// <summary>
    /// Reads the <c>[assembly: EmitPackage("name", target)]</c> declaration from
    /// <paramref name="assembly"/> for the requested <paramref name="target"/>. Returns
    /// the package info (name + optional version override) on a match, or <c>null</c>
    /// when no matching attribute exists. Multiple <c>[EmitPackage]</c> instances are
    /// supported (one per target); the first one whose <c>Target</c> matches wins.
    /// </summary>
    /// <param name="targetEnumValue">Integer value of the EmitTarget enum (matches the
    /// underlying value the attribute was constructed with). Pass 0 for JavaScript.</param>
    public static EmitPackageInfo? GetEmitPackageInfo(IAssemblySymbol assembly, int targetEnumValue)
    {
        var attr = FindEmitPackageAttribute(assembly, targetEnumValue);

        if (attr is null)
            return null;

        var declaredSubpathRoot = ReadNonEmptyNamedString(
            attr,
            nameof(EmitPackageAttribute.SubpathRoot)
        );

        var hasValidSubpathRoot = PackageSubpathRoot.TryFrom(
            declaredSubpathRoot,
            out var subpathRoot
        );

        return new EmitPackageInfo(
            (string)attr.ConstructorArguments[0].Value!,
            ReadNonEmptyNamedString(attr, nameof(EmitPackageAttribute.Version)),
            subpathRoot,
            hasValidSubpathRoot ? null : declaredSubpathRoot,
            attr.ApplicationSyntaxOn(assembly)?.GetLocation()
        );
    }

    /// <summary>
    /// Finds the <c>[assembly: EmitPackage("name", target)]</c> instance declared for
    /// <paramref name="targetEnumValue"/> — the first one with a non-empty name whose
    /// <c>Target</c> matches — or <c>null</c> when there is none.
    /// </summary>
    private static AttributeData? FindEmitPackageAttribute(
        IAssemblySymbol assembly,
        int targetEnumValue
    )
    {
        foreach (var attr in assembly.GetAttributes())
        {
            if (attr.AttributeClass?.Name is not ("EmitPackageAttribute" or "EmitPackage"))
                continue;

            // Constructor: (string name, EmitTarget target = JavaScript)
            if (attr.ConstructorArguments.Length == 0)
                continue;

            if (string.IsNullOrEmpty(attr.ConstructorArguments[0].Value as string))
                continue;

            if (ReadEmitTarget(attr) == targetEnumValue)
                return attr;
        }

        return null;
    }

    /// <summary>
    /// The attribute's <c>EmitTarget</c> argument; omitted means JavaScript (0).
    /// </summary>
    private static int ReadEmitTarget(AttributeData attr) =>
        attr.ConstructorArguments.Length > 1 && attr.ConstructorArguments[1].Value is int target
            ? target
            : 0;

    private static string? ReadNonEmptyNamedString(AttributeData attr, string name)
    {
        foreach (var named in attr.NamedArguments)
        {
            if (named.Key == name && named.Value.Value is string { Length: > 0 } value)
                return value;
        }

        return null;
    }

    /// <summary>
    /// Convenience overload that returns just the package name (or null) for callers
    /// that don't care about the version override.
    /// </summary>
    public static string? GetEmitPackage(IAssemblySymbol assembly, int targetEnumValue) =>
        GetEmitPackageInfo(assembly, targetEnumValue)?.Name;

    /// <summary>
    /// The resolved <c>[EmitPackage]</c> declaration for one target.
    /// </summary>
    /// <param name="Name">Package name in the target ecosystem.</param>
    /// <param name="Version">Explicit version specifier, or <c>null</c>.</param>
    /// <param name="SubpathRoot">The validated <c>SubpathRoot</c>; <see cref="PackageSubpathRoot.None"/>
    /// when omitted, empty, or invalid.</param>
    /// <param name="InvalidSubpathRoot">The raw <c>SubpathRoot</c> when it is not a dotted
    /// C# namespace, else <c>null</c>. The producer reports it as <c>MS0029</c>;
    /// consumers just see <see cref="PackageSubpathRoot.None"/>.</param>
    /// <param name="Location">Where the attribute is applied, for diagnostics; <c>null</c>
    /// for metadata-only assemblies.</param>
    public sealed record EmitPackageInfo(
        string Name,
        string? Version,
        PackageSubpathRoot SubpathRoot = default,
        string? InvalidSubpathRoot = null,
        Location? Location = null
    );

    /// <summary>
    /// Returns <c>true</c> when the compilation declares
    /// <c>[assembly: TranspileAssembly]</c>. Checks the semantic model
    /// first (covers MSBuild-driven projects) and falls back to walking
    /// the syntax trees for inline test compilations whose attribute may
    /// not yet appear on <see cref="IAssemblySymbol.GetAttributes"/>.
    /// Single source of truth for both the legacy
    /// <c>TypeTransformer</c> and the IR <c>CSharpSourceFrontend</c>.
    /// </summary>
    public static bool HasTranspileAssembly(this Compilation compilation)
    {
        if (compilation.Assembly.HasTranspileAssembly())
            return true;

        foreach (var tree in compilation.SyntaxTrees)
        {
            var root = tree.GetRoot();
            foreach (var attrList in root.DescendantNodes().OfType<AttributeListSyntax>())
            {
                if (attrList.Target?.Identifier.Text != "assembly")
                    continue;

                foreach (var attr in attrList.Attributes)
                {
                    var name = attr.Name.ToString();
                    if (
                        name
                        is "TranspileAssembly"
                            or "TranspileAssemblyAttribute"
                            or "Metano.TranspileAssembly"
                            or "Metano.TranspileAssemblyAttribute"
                    )
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Reads <c>[Branded]</c> or its predecessor
    /// <c>[InlineWrapper]</c> from <c>Metano.Annotations</c>. Both
    /// attributes mark a value-like struct as a branded primitive
    /// companion on the TS side — identical semantics, different
    /// names for the same shape. Accepting either here lets callers
    /// migrate to <c>[Branded]</c> without breaking pre-existing
    /// <c>[InlineWrapper]</c> usages.
    /// <para>
    /// Namespace-qualified match so unrelated <c>[Branded]</c> or
    /// <c>[InlineWrapper]</c> attributes shipped by third-party
    /// assemblies are not mistaken for the Metano variants — the
    /// short name <c>Branded</c> is generic enough that a collision
    /// would silently rewrite types into branded primitives.
    /// </para>
    /// </summary>
    public static bool HasBranded(this ISymbol symbol) =>
        symbol
            .GetAttributes()
            .Any(a =>
                a.AttributeClass?.Name
                    is (
                        "BrandedAttribute"
                        or "Branded"
                        or "InlineWrapperAttribute"
                        or "InlineWrapper"
                    )
                && a.AttributeClass?.ContainingNamespace?.ToDisplayString() == "Metano.Annotations"
            );

    /// <summary>
    /// True when <paramref name="symbol"/> carries <c>[JsonFactory]</c> from
    /// <c>Metano.Annotations</c> (namespace-qualified, like <see cref="HasBranded"/>).
    /// </summary>
    public static bool HasJsonFactory(this ISymbol symbol) =>
        symbol
            .GetAttributes()
            .Any(a =>
                a.AttributeClass?.Name is "JsonFactoryAttribute" or "JsonFactory"
                && a.AttributeClass?.ContainingNamespace?.ToDisplayString() == "Metano.Annotations"
            );

    /// <summary>
    /// Legacy alias preserved so older call sites keep compiling
    /// after the <c>[InlineWrapper]</c> → <c>[Branded]</c> rename.
    /// Delegates to <see cref="HasBranded"/> so adding <c>[Branded]</c>
    /// on a type is equivalent to the historical attribute.
    /// </summary>
    public static bool HasInlineWrapper(this ISymbol symbol) => HasBranded(symbol);

    /// <summary>
    /// Resolves the single wrapped value member of a <c>[Branded]</c>
    /// struct: the only public, non-static, non-<c>[Ignore]</c> field or
    /// getter-shaped (parameterless) property. Returns <c>null</c> when the
    /// type is not a branded struct, declares no such member, or declares
    /// more than one — the shape is then not a wrapper and falls back to the
    /// regular class/record lowering. The <c>TypeKind.Struct</c> check only
    /// restates <c>[Branded]</c>'s <c>AttributeUsage(Struct)</c>.
    /// <para>
    /// The rule is shape-only: it does not look at the member's type. Both
    /// the type-level wrapper detection (the underlying type) and the
    /// call-site value-read flag consult it, and each additionally requires
    /// the wrapped type to be a brandable primitive
    /// (<c>IrPrimitiveExtensions.IsBrandablePrimitive</c>), so a wrapper that
    /// falls back to a class keeps its <c>.value</c> reads.
    /// </para>
    /// </summary>
    public static ISymbol? GetBrandedValueMember(INamedTypeSymbol type)
    {
        if (type.TypeKind != TypeKind.Struct || !HasBranded(type))
            return null;

        ISymbol? valueMember = null;

        foreach (var member in type.GetMembers())
        {
            if (!IsBrandedValueMemberCandidate(member))
                continue;

            if (valueMember is not null)
                return null;

            valueMember = member;
        }

        return valueMember;
    }

    /// <summary>
    /// True when <paramref name="member"/> is the wrapped value member of its
    /// <c>[Branded]</c> declaring type, as resolved by
    /// <see cref="GetBrandedValueMember"/>. Compared by symbol identity on the
    /// original definition, never by name.
    /// </summary>
    public static bool IsBrandedValueMember(ISymbol member) =>
        member is IFieldSymbol or IPropertySymbol
        && member.ContainingType is { } containingType
        && SymbolEqualityComparer.Default.Equals(
            GetBrandedValueMember(containingType.OriginalDefinition),
            member.OriginalDefinition
        );

    /// <summary>
    /// The type of the wrapped value member resolved by
    /// <see cref="GetBrandedValueMember"/>, or <c>null</c> when the type is
    /// not a wrapper.
    /// </summary>
    public static ITypeSymbol? GetBrandedValueType(INamedTypeSymbol type) =>
        GetBrandedValueMember(type) switch
        {
            IFieldSymbol field => field.Type,
            IPropertySymbol property => property.Type,
            _ => null,
        };

    /// <summary>
    /// Whether <paramref name="type"/> is a <c>[Branded]</c> /
    /// <c>[InlineWrapper]</c> struct whose single value member is a brandable
    /// primitive (<c>IrPrimitiveExtensions.IsBrandablePrimitive</c>): the
    /// wrapper a backend can lower to the primitive itself. A wrapper over
    /// anything else falls back to the regular class/record lowering.
    /// </summary>
    public static bool IsPrimitiveBackedBranded(INamedTypeSymbol type) =>
        HasBranded(type)
        && GetBrandedValueType(type.OriginalDefinition) is { } valueType
        && Extraction.IrTypeRefMapper.Map(valueType).IsBrandablePrimitive();

    private static bool IsBrandedValueMemberCandidate(ISymbol member) =>
        !member.IsImplicitlyDeclared
        && !member.IsStatic
        && member.DeclaredAccessibility == Accessibility.Public
        && !HasIgnore(member)
        && member is IFieldSymbol or IPropertySymbol { GetMethod: not null, Parameters.Length: 0 };

    /// <summary>
    /// Whether <paramref name="assembly"/> carries <c>[assembly: TranspileAssembly]</c>
    /// as a bound attribute (a referenced package, or a compilation whose attribute
    /// already resolved).
    /// </summary>
    public static bool HasTranspileAssembly(this IAssemblySymbol assembly) =>
        assembly
            .GetAttributes()
            .Any(a =>
                a.AttributeClass?.Name is "TranspileAssemblyAttribute" or "TranspileAssembly"
            );

    /// <summary>
    /// Whether the compilation declaring <paramref name="type"/> transpiles it,
    /// by the rule that compilation applies to its own types
    /// (<see cref="IsTranspilable"/>): a target asks it of a type declared in
    /// this compilation or in a project reference alike.
    /// </summary>
    public static bool IsTranspiledByItsAssembly(INamedTypeSymbol type) =>
        IsTranspilable(
            type,
            type.ContainingAssembly.HasTranspileAssembly(),
            type.ContainingAssembly
        );

    /// <summary>
    /// Determines if a type should be transpiled, considering:
    /// 1. [Ignore] → always excluded; type is paint-as-.NET-only and
    ///    references from transpiled code raise MS0013.
    /// 2. [External] → excluded from transpilation, but the type stays
    ///    discoverable via the Roslyn semantic model so user code can
    ///    reference it. No .ts file is generated and no import is added —
    ///    it's an ambient declaration over an external library shape.
    /// 3. [Transpile] → always included.
    /// 4. assemblyWideTranspile + public, or nested (any accessibility) in an
    ///    opted-in container, or reached from emitted code → included (see
    ///    <see cref="IsAssemblyWideOptIn"/>).
    /// </summary>
    public static bool IsTranspilable(
        ISymbol symbol,
        bool assemblyWideTranspile = false,
        IAssemblySymbol? currentAssembly = null
    ) => IsTranspilable(symbol, assemblyWideTranspile, currentAssembly, includeReached: true);

    /// <summary>
    /// <see cref="IsTranspilable(ISymbol, bool, IAssemblySymbol?)"/> without the types that
    /// are transpiled only because emitted code reaches them: the roots
    /// <see cref="Frontend.Roslyn.InternalTypeReachability"/> walks from.
    /// </summary>
    internal static bool IsTranspilableAsDeclared(
        ISymbol symbol,
        IAssemblySymbol currentAssembly
    ) =>
        IsTranspilable(symbol, assemblyWideTranspile: true, currentAssembly, includeReached: false);

    /// <summary>
    /// Whether <paramref name="type"/> is transpiled only because emitted code reaches it
    /// (#770): a non-public type of an <c>[assembly: TranspileAssembly]</c> assembly that a
    /// transpiled member's signature or body references. A target keeps it off the
    /// package's public surface (barrels, exports).
    /// </summary>
    public static bool IsReachedInternalType(INamedTypeSymbol type) =>
        type.ContainingAssembly is { } assembly
        && assembly.HasTranspileAssembly()
        && !IsTranspilable(type, assemblyWideTranspile: true, assembly, includeReached: false)
        && IsTranspilable(type, assemblyWideTranspile: true, assembly, includeReached: true);

    private static bool IsTranspilable(
        ISymbol symbol,
        bool assemblyWideTranspile,
        IAssemblySymbol? currentAssembly,
        bool includeReached
    )
    {
        if (HasIgnore(symbol))
            return false;
        // `[External]` (including types nested in `[External]` containers) is
        // emission-scope "no emit": the type is a stub for runtime globals and
        // must never produce a .ts file. `[NoContainer]` participates in
        // transpilation instead — its members project as top-level exports in
        // a file named after the class, while static member access flattens at
        // the call site. Both are kept separate from `[Ignore]` so the
        // attribute semantics stay explicit at the source-code layer.
        if (HasExternal(symbol) || (symbol is INamedTypeSymbol namedType && namedType.IsAmbient()))
            return false;
        // `[JsCallable]` interfaces are erased — they model a JS callable
        // value (every `recv.Invoke(args)` lowers to `recv(args)`), not a TS
        // type. They never produce a .ts file and must not be registered as a
        // transpilable type ref (a reference would otherwise import a
        // non-existent module). Per research D9 this holds with or without
        // `[External]`/`[Import]`.
        if (HasJsCallable(symbol))
            return false;
        // C# 11 file-scoped types are emit-time metadata carriers
        // (e.g. `[ImportAlias]` carriers in #181 Stage 3). They never
        // produce a .ts file regardless of the surrounding
        // [Transpile] / [assembly: TranspileAssembly] state.
        if (symbol is INamedTypeSymbol { IsFileLocal: true })
            return false;
        if (HasTranspile(symbol))
            return true;

        return assemblyWideTranspile
            && IsAssemblyWideOptIn(symbol, currentAssembly, includeReached);
    }

    /// <summary>
    /// True for a named <c>private</c> nested type: C# makes it reachable only from its
    /// declaring type, so a target that can hide declarations keeps it out of the
    /// container's exported surface (#412). <c>internal</c> and the protected family
    /// stay on the surface — other files of the assembly (and derived types) reach them
    /// as <c>Outer.Inner</c>, and the targets have no package-internal level.
    /// </summary>
    public static bool IsContainerPrivateNestedType(INamedTypeSymbol type) =>
        type.ContainingType is not null
        && type.DeclaredAccessibility == Accessibility.Private
        && !string.IsNullOrEmpty(type.Name);

    /// <summary>
    /// The <c>[assembly: TranspileAssembly]</c> inclusion rule: the type lives in the
    /// current compilation's assembly (not BCL / referenced assemblies) and is either
    /// public, or a named nested type whose container is itself opted in. A nested type
    /// of any accessibility (<c>private</c>, <c>internal</c>, <c>protected</c>) is part
    /// of its emitted container's surface — the container's members reference it, so it
    /// must be emitted alongside the container (#264); where a target declares it
    /// (companion namespace or module-local) is its own policy (#412).
    /// <c>[Ignore]</c> on a nested type opts it out. With <paramref name="includeReached"/>,
    /// a non-public type that emitted code reaches is included too (#770, see
    /// <see cref="Frontend.Roslyn.InternalTypeReachability"/>).
    /// </summary>
    private static bool IsAssemblyWideOptIn(
        ISymbol symbol,
        IAssemblySymbol? currentAssembly,
        bool includeReached
    )
    {
        var inCurrentAssembly =
            currentAssembly is null
            || SymbolEqualityComparer.Default.Equals(symbol.ContainingAssembly, currentAssembly);

        if (!inCurrentAssembly)
            return false;

        if (symbol.DeclaredAccessibility == Accessibility.Public)
            return true;

        if (IsNestedInOptedInContainer(symbol, currentAssembly, includeReached))
            return true;

        return includeReached
            && symbol is INamedTypeSymbol type
            && Frontend.Roslyn.InternalTypeReachability.IsReached(type);
    }

    /// <summary>
    /// True for a named, source-declared nested type whose container is itself opted
    /// into transpilation. Unnamed nested types (C# 14 extension blocks) and
    /// compiler-synthesized ones never qualify.
    /// </summary>
    private static bool IsNestedInOptedInContainer(
        ISymbol symbol,
        IAssemblySymbol? currentAssembly,
        bool includeReached
    ) =>
        symbol is INamedTypeSymbol { ContainingType: { } container } nested
        && !string.IsNullOrEmpty(nested.Name)
        && !nested.IsImplicitlyDeclared
        && !HasIgnore(container)
        && (
            HasTranspile(container)
            || IsAssemblyWideOptIn(container, currentAssembly, includeReached)
        );

    /// <summary>
    /// "Author opted this type into transpilation" — it carries
    /// <c>[Transpile]</c>, or the assembly is in <c>[assembly: TranspileAssembly]</c>
    /// mode and the type is public or nested in an opted-in container (and not
    /// <c>[Ignore]</c>).
    /// <para>
    /// Unlike <see cref="IsTranspilable(ISymbol, bool, IAssemblySymbol?)"/>, this
    /// does <b>not</b> short-circuit on the emission-scope markers
    /// (<c>[External]</c>, <c>[JsCallable]</c>, file-local) that make a type
    /// emit no <c>.ts</c> file. Those markers are exactly the ones whose misuse a
    /// declaration-time validator must still flag — gating such a validator on
    /// <see cref="IsTranspilable"/> would silently suppress its own diagnostic
    /// (a <c>[JsCallable]</c> interface is never <c>IsTranspilable</c>). Use this
    /// predicate to scope attribute validators to author-opted-in types.
    /// </para>
    /// </summary>
    public static bool IsDeclaredTranspilable(
        ISymbol symbol,
        bool assemblyWideTranspile,
        IAssemblySymbol? currentAssembly = null
    )
    {
        if (HasIgnore(symbol))
            return false;
        if (HasTranspile(symbol))
            return true;

        return assemblyWideTranspile
            && IsAssemblyWideOptIn(symbol, currentAssembly, includeReached: true);
    }

    /// <summary>
    /// Whether <paramref name="type"/> derives from System.Text.Json's
    /// <c>JsonSerializerContext</c>: a source-generated serializer context.
    /// </summary>
    public static bool IsJsonSerializerContext(INamedTypeSymbol type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (current.ToDisplayString() == "System.Text.Json.Serialization.JsonSerializerContext")
                return true;
        }

        return false;
    }

    /// <summary>
    /// Whether the toolchain names <paramref name="type"/>'s members — so a
    /// reference to one must use the name the backend declares it with: a
    /// type of <paramref name="currentAssembly"/> or of a transpiled package
    /// (<c>[Transpile]</c> or <c>[assembly: TranspileAssembly]</c>). A source
    /// type that is not emitted (<c>[Ignore]</c>) still counts: it has no
    /// declaration a reference could disagree with. <c>object</c> and other special
    /// types, the BCL, <c>[External]</c> stubs and <c>[Import]</c> bindings are
    /// declared outside the toolchain.
    /// </summary>
    public static bool IsToolchainDeclared(
        INamedTypeSymbol type,
        IAssemblySymbol? currentAssembly
    ) =>
        type.SpecialType == SpecialType.None
        && !type.IsAmbient()
        && !HasImport(type)
        && (IsDeclaredIn(type, currentAssembly) || IsTranspiledPackageType(type));

    /// <summary>
    /// Whether <paramref name="member"/> comes from a referenced .NET assembly —
    /// the BCL or a third-party library — that the toolchain neither transpiles
    /// nor binds to the target, so the target has no declaration of it and the
    /// member is reachable only through a declarative mapping. A hand-written
    /// binding opts out: <c>[External]</c>, <c>[Import]</c>, <c>[Emit]</c> or
    /// <c>[Name]</c> on the member; <c>[External]</c> (or nested in <c>[External]</c>),
    /// <c>[Import]</c> or <c>[NoContainer]</c> on its type; or an
    /// <c>[ExportFromBcl]</c> for its type in scope of <paramref name="compilation"/>.
    /// </summary>
    public static bool IsForeignMember(ISymbol member, Compilation compilation) =>
        member.ContainingType is { } type
        && IsForeignType(type, compilation)
        && !HasHandWrittenBinding(member);

    private static bool IsForeignType(INamedTypeSymbol type, Compilation compilation) =>
        !HasHandWrittenTypeBinding(type) && !IsKnownToToolchain(type, compilation);

    private static bool HasHandWrittenTypeBinding(INamedTypeSymbol type) =>
        type.IsAmbient() || HasImport(type) || type.IsContainerless();

    /// <summary>
    /// Whether the target has a declaration of <paramref name="type"/>'s
    /// members. An <c>[ExportFromBcl]</c> exception type binds its runtime
    /// class for construction and type tests only (spec 011 FR-014): its static
    /// members stay foreign, so one without a declarative mapping is reported.
    /// </summary>
    private static bool IsKnownToToolchain(INamedTypeSymbol type, Compilation compilation) =>
        IsDeclaredIn(type, compilation.Assembly)
        || IsTranspiledPackageType(type)
        || BindsExportedMembers(type, compilation);

    /// <summary>
    /// Whether an <c>[ExportFromBcl]</c> binds <paramref name="type"/> to a
    /// JavaScript class whose members stand for the type's (decimal.js
    /// <c>Decimal</c>). An exception type is bound for construction and type
    /// tests only.
    /// TODO(#549): the real rule is whether the mapped class implements the
    /// type's statics, a target fact that belongs on the mapping or a port.
    /// </summary>
    private static bool BindsExportedMembers(INamedTypeSymbol type, Compilation compilation) =>
        BclExportReader.IsExported(type, compilation)
        && !Extraction.IrTypeRefMapper.IsExceptionType(type);

    private static bool HasHandWrittenBinding(ISymbol member) =>
        HasExternal(member) || HasImport(member) || HasEmit(member) || HasName(member);

    private static bool IsDeclaredIn(INamedTypeSymbol type, IAssemblySymbol? assembly) =>
        SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, assembly);

    /// <summary>
    /// Whether a reference to <paramref name="type"/> from another project needs an import
    /// from a package of the project that declares it. A project with
    /// <c>[TranspileAssembly]</c> is taken to emit every type. Without it, only a type
    /// marked <c>[Transpile]</c> that is emitted needs one: an ambient <c>[External]</c> or
    /// <c>[Import]</c> binding, and a containerless class whose members all lower at the call
    /// site, leave nothing to import.
    /// </summary>
    public static bool NeedsImportFromItsProject(this INamedTypeSymbol type)
    {
        if (type.ContainingAssembly?.HasTranspileAssembly() == true)
            return true;

        var outermost = type;

        while (outermost.ContainingType is { } container)
            outermost = container;

        if (!HasTranspile(outermost) || outermost.HasExternal() || outermost.HasImport())
            return false;

        return !outermost.IsContainerless()
            || outermost
                .GetMembers()
                .Concat(outermost.ExtensionBlockMembers())
                .Any(IsEmittedModuleMember);
    }

    /// <summary>
    /// Whether a member of a containerless class, or of one of its extension blocks, is
    /// declared in its module, so that another file has to import it.
    /// </summary>
    private static bool IsEmittedModuleMember(ISymbol member) =>
        member.DeclaredAccessibility == Accessibility.Public
        && !member.HasExternal()
        && !member.IsInlineMember()
        && member switch
        {
            IMethodSymbol method => method.MethodKind == MethodKind.Ordinary
                && !method.IsInlinedAtCallSite(),
            IFieldSymbol field => !field.IsConst && !field.IsImplicitlyDeclared,
            IPropertySymbol => true,
            _ => false,
        };

    private static bool IsTranspiledPackageType(INamedTypeSymbol type) =>
        HasTranspile(type) || type.ContainingAssembly?.HasTranspileAssembly() == true;

    /// <summary>
    /// Reads <c>[Import("name", from: "module", AsDefault = ?, Version = ?)]</c> from
    /// a symbol.
    /// </summary>
    public static ImportInfo? GetImport(this ISymbol symbol)
    {
        var attr = symbol
            .GetAttributes()
            .FirstOrDefault(a => a.AttributeClass?.Name is "ImportAttribute" or "Import");

        if (attr is null)
            return null;

        var name =
            attr.ConstructorArguments.Length > 0
                ? attr.ConstructorArguments[0].Value?.ToString()
                : null;
        var from =
            attr.ConstructorArguments.Length > 1
                ? attr.ConstructorArguments[1].Value?.ToString()
                : null;

        if (name is null || from is null)
            return null;

        var asDefault = false;
        string? version = null;
        foreach (var named in attr.NamedArguments)
        {
            if (named.Key == "AsDefault" && named.Value.Value is bool ad)
                asDefault = ad;
            else if (named.Key == "Version" && named.Value.Value is string v && v.Length > 0)
                version = v;
        }

        return new ImportInfo(name, from, asDefault, version);
    }

    public sealed record ImportInfo(
        string Name,
        string From,
        bool AsDefault = false,
        string? Version = null
    );

    /// <summary>
    /// The local name an <c>[Import]</c> facade's call site spells and
    /// binds: its <c>[Name]</c> or camelCased C# name, which aliases the
    /// imported name when the two differ (<c>import { other as fooX }</c>).
    /// </summary>
    public static string ImportFacadeLocalName(this IMethodSymbol method, TargetLanguage? target) =>
        GetNameOverride(method, target) ?? ToCamelCase(method.Name);

    /// <summary>
    /// The name a static <c>[Import]</c> method binds in every file that
    /// calls it: under an <c>[Emit]</c> template the imported name itself,
    /// which the template spells; otherwise the facade's local name (<see
    /// cref="ImportFacadeLocalName"/>). <c>null</c> for a method without
    /// <c>[Import]</c>, an instance or non-ordinary method, or one
    /// <c>[Ignore]</c>d for <paramref name="target"/>.
    /// </summary>
    public static string? ImportBindingOf(this IMethodSymbol method, TargetLanguage? target)
    {
        if (method is not { IsStatic: true, MethodKind: MethodKind.Ordinary })
            return null;

        if (HasIgnore(method, target) || method.GetImport() is not { } import)
            return null;

        return method.HasEmit() ? import.Name : method.ImportFacadeLocalName(target);
    }

    public static string ToCamelCase(string name)
    {
        if (string.IsNullOrEmpty(name))
            return name;
        if (char.IsLower(name[0]))
            return name;
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    public static string? NormalizeDivergentName(string? candidate, string anchor) =>
        candidate is not null && !string.Equals(candidate, anchor, StringComparison.Ordinal)
            ? candidate
            : null;

    /// <summary>
    /// Converts PascalCase to kebab-case for file paths.
    /// Examples: "UserId" → "user-id", "InMemoryIssueRepository" → "in-memory-issue-repository",
    /// "IIssueRepository" → "i-issue-repository", "PageRequest" → "page-request".
    /// </summary>
    public static string ToKebabCase(string name)
    {
        if (string.IsNullOrEmpty(name))
            return name;
        var sb = new System.Text.StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c) && i > 0)
            {
                // Insert hyphen before any uppercase that follows a lowercase or digit,
                // OR before an uppercase that is followed by a lowercase (acronym boundary).
                var prev = name[i - 1];
                var next = i + 1 < name.Length ? name[i + 1] : '\0';
                var prevIsLowerOrDigit = char.IsLower(prev) || char.IsDigit(prev);
                var nextIsLower = char.IsLower(next);
                if (prevIsLowerOrDigit || (char.IsUpper(prev) && nextIsLower))
                    sb.Append('-');
            }
            sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }

    /// <summary>
    /// Resolves the <see cref="SemanticModel"/> for <paramref name="syntaxTree"/>
    /// against <paramref name="compilation"/>, walking referenced
    /// <see cref="CompilationReference"/>s when the tree belongs to a
    /// dependency's compilation. Cross-project <c>[Inline]</c> initializers
    /// and method bodies live in the referenced project's compilation, not
    /// the consumer's, so a plain
    /// <see cref="Compilation.GetSemanticModel(SyntaxTree, bool)"/> on the
    /// outer compilation throws. Returns <c>null</c> when no compilation in
    /// the graph owns the tree.
    /// </summary>
    public static SemanticModel? TryGetSemanticModel(Compilation compilation, SyntaxTree syntaxTree)
    {
        if (compilation.ContainsSyntaxTree(syntaxTree))
            return compilation.GetSemanticModel(syntaxTree);

        foreach (var reference in compilation.References.OfType<CompilationReference>())
        {
            if (reference.Compilation.ContainsSyntaxTree(syntaxTree))
                return reference.Compilation.GetSemanticModel(syntaxTree);
        }

        return null;
    }

    /// <summary>
    /// Whether two methods declare the same parameter types with the same
    /// <c>ref</c> kinds, in the same order: one signature for overloading.
    /// </summary>
    public static bool HasSameParameters(IMethodSymbol method, IMethodSymbol other) =>
        method.Parameters.Length == other.Parameters.Length
        && method
            .Parameters.Zip(other.Parameters, (parameter, otherParameter) =>
                parameter.RefKind == otherParameter.RefKind
                && SymbolEqualityComparer.Default.Equals(parameter.Type, otherParameter.Type)
            )
            .All(same => same);

    /// <summary>
    /// Whether <paramref name="type"/> and every type containing it are declared
    /// <c>public</c>: the type is part of the assembly's public API.
    /// </summary>
    public static bool IsEffectivelyPublic(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.ContainingType)
        {
            if (current.DeclaredAccessibility is not Accessibility.Public)
                return false;
        }

        return true;
    }
}
