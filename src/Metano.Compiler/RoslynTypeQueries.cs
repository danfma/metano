using Microsoft.CodeAnalysis;

namespace Metano.Compiler;

/// <summary>
/// Target-agnostic Roslyn-side predicates and formatters used across the
/// pipeline. Keeps the "is this a Dictionary-shaped BCL type?" / version
/// formatting logic in one place so the IR extractor and the per-target
/// transformers don't drift on the answer.
/// </summary>
public static class RoslynTypeQueries
{
    private const string SystemAssemblyPrefix = "System.";

    private const string EmitPackageAttributeName = "EmitPackage";

    private const string UnversionedPackageVersion = "0.0.0";

    private static readonly System.Text.RegularExpressions.Regex SemanticVersion = new(
        @"^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant
    );

    /// <summary>The range operators whose lower bound, the base version, satisfies the range.</summary>
    private static readonly string[] SatisfiedByBaseVersionPrefixes = [">=", "^", "~", "=", "v"];

    private static readonly string[] DictionaryTypeNames =
    [
        "System.Collections.Generic.Dictionary",
        "System.Collections.Generic.IDictionary",
        "System.Collections.Generic.IReadOnlyDictionary",
        "System.Collections.Concurrent.ConcurrentDictionary",
        "System.Collections.Immutable.ImmutableDictionary",
        "System.Collections.Immutable.IImmutableDictionary",
        "System.Collections.ObjectModel.ReadOnlyDictionary",
        "System.Collections.Frozen.FrozenDictionary",
    ];

    private static readonly string[] SetTypeNames =
    [
        "System.Collections.Generic.HashSet",
        "System.Collections.Generic.ISet",
        "System.Collections.Generic.SortedSet",
        "System.Collections.Immutable.ImmutableHashSet",
    ];

    /// <summary>
    /// Formats an assembly's version as the npm dependency range a consumer writes: the
    /// caret form (<c>^1.2.3</c>) of <see cref="ReadPackageVersion"/>. An unversioned
    /// assembly (<c>0.0.0</c>) gets <c>workspace:*</c>, which is the right call for sibling
    /// projects in a Bun monorepo. The range and the <c>version</c> the dependency's own
    /// package.json carries come from the same source, so a workspace satisfies it (#765).
    /// </summary>
    public static string FormatAssemblyVersion(IAssemblySymbol assembly)
    {
        var version = ReadPackageVersion(assembly);

        return version == UnversionedPackageVersion ? "workspace:*" : $"^{version}";
    }

    /// <summary>
    /// The version an assembly gives its npm package: its informational version without the
    /// build metadata (<c>1.2.3-beta.1+sha</c> gives <c>1.2.3-beta.1</c>) when that is a
    /// semantic version, else the assembly identity's <c>Major.Minor.Build</c>.
    /// </summary>
    public static string ReadPackageVersion(IAssemblySymbol assembly)
    {
        var informational = assembly
            .GetAttributes()
            .Where(attribute =>
                attribute.AttributeClass?.ToDisplayString()
                == "System.Reflection.AssemblyInformationalVersionAttribute"
            )
            .Select(attribute => attribute.ConstructorArguments.FirstOrDefault().Value as string)
            .FirstOrDefault();

        var withoutMetadata = informational?.Split('+')[0].Trim();

        if (withoutMetadata is not null && SemanticVersion.IsMatch(withoutMetadata))
            return withoutMetadata;

        var identity = assembly.Identity.Version;

        return $"{identity.Major}.{identity.Minor}.{Math.Max(identity.Build, 0)}";
    }

    /// <summary>
    /// The concrete version written to a generated package's own <c>package.json</c>:
    /// <paramref name="explicitVersion"/> (<c>[EmitPackage(Version = …)]</c>) when
    /// <see cref="TryParseExplicitVersion"/> reads one from it, else
    /// <see cref="ReadPackageVersion"/>.
    /// </summary>
    public static string ResolveOwnPackageVersion(
        IAssemblySymbol assembly,
        string? explicitVersion
    ) =>
        TryParseExplicitVersion(explicitVersion, out var version)
            ? version
            : ReadPackageVersion(assembly);

    /// <summary>
    /// Reads a concrete version from an explicit <c>Version</c>: a semantic version, or a
    /// range whose base version satisfies it (<c>^1.2.3</c>, <c>~1.2.3</c>, <c>&gt;=1.2.3</c>,
    /// <c>=1.2.3</c>, <c>v1.2.3</c>). Anything else (<c>&lt;2.0.0</c>, <c>&gt;1.0.0</c>,
    /// compound ranges, <c>workspace:*</c>) names no version that is known to satisfy it.
    /// </summary>
    public static bool TryParseExplicitVersion(
        string? explicitVersion,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? version
    )
    {
        var candidate = explicitVersion?.Trim();

        foreach (var prefix in SatisfiedByBaseVersionPrefixes)
        {
            if (candidate?.StartsWith(prefix, StringComparison.Ordinal) == true)
            {
                candidate = candidate[prefix.Length..];

                break;
            }
        }

        version = candidate is not null && SemanticVersion.IsMatch(candidate) ? candidate : null;

        return version is not null;
    }

    /// <summary>
    /// Whether <paramref name="type"/> is, or is built from, a value type whose
    /// runtime descriptor gives no zero value: a value tuple or a
    /// <c>KeyValuePair</c>. A generic struct's zero value cannot read such a type
    /// argument's default (#851), nor one of its generic containers' (#915).
    /// </summary>
    public static bool LacksZeroValueDescriptor(this ITypeSymbol type) =>
        type switch
        {
            INamedTypeSymbol { IsTupleType: true } => true,
            INamedTypeSymbol named when named.IsKeyValuePair() => true,
            INamedTypeSymbol named => GenericContainers
                .DeclaredTypeArgumentsOf(named)
                .Any(LacksZeroValueDescriptor),
            IArrayTypeSymbol array => array.ElementType.LacksZeroValueDescriptor(),
            _ => false,
        };

    /// <summary>Whether <paramref name="type"/> is <c>KeyValuePair&lt;TKey, TValue&gt;</c>.</summary>
    public static bool IsKeyValuePair(this INamedTypeSymbol type) =>
        type.OriginalDefinition.ToDisplayString()
        == "System.Collections.Generic.KeyValuePair<TKey, TValue>";

    /// <summary>Whether <paramref name="type"/> is <c>Nullable&lt;T&gt;</c> (<c>int?</c>, <c>DateOnly?</c>).</summary>
    public static bool IsNullableValueType(this ITypeSymbol? type) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T };

    /// <summary>
    /// <c>T</c> for <c>Nullable&lt;T&gt;</c>, <paramref name="type"/> itself
    /// otherwise. The non-nullable view of <see cref="UnderlyingValueType"/>:
    /// a <c>Nullable&lt;T&gt;</c> always carries its argument, so a non-null
    /// input never yields null and the assertion below cannot fire.
    /// </summary>
    public static ITypeSymbol UnwrapNullableValueType(this ITypeSymbol type) =>
        type.UnderlyingValueType()!;

    /// <summary>
    /// Whether <paramref name="type"/> is the type that declares
    /// <paramref name="member"/>, or that type's nullable form: the operand a
    /// user-defined operator or conversion applies to on its own type
    /// (<c>Money</c> in <c>operator +(Money a, int b)</c> or
    /// <c>explicit operator int(Money? m)</c>).
    /// </summary>
    public static bool IsDeclaringTypeOf(this ITypeSymbol type, ISymbol member) =>
        SymbolEqualityComparer.Default.Equals(
            type.UnwrapNullableValueType().OriginalDefinition,
            member.ContainingType.OriginalDefinition
        );

    /// <summary><c>T</c> for <c>Nullable&lt;T&gt;</c>, the type itself otherwise.</summary>
    public static ITypeSymbol? UnderlyingValueType(this ITypeSymbol? type) =>
        type
            is INamedTypeSymbol
            {
                OriginalDefinition.SpecialType: SpecialType.System_Nullable_T,
                TypeArguments: [var underlying],
            }
            ? underlying
            : type;

    /// <summary>Whether <paramref name="type"/> is <c>System.Numerics.BigInteger</c>.</summary>
    public static bool IsBigInteger(this ITypeSymbol? type) =>
        type?.ToDisplayString() == "System.Numerics.BigInteger";

    /// <summary>
    /// True for the BCL dictionary types (and their nested types, such as
    /// <c>Dictionary&lt;K,V&gt;.KeyCollection</c>, which callers check first). A
    /// name matches only up to a generic boundary (<c>&lt;</c> or <c>`</c>), so
    /// <c>ImmutableDictionary</c> does not also match a type that merely starts with
    /// the same characters.
    /// </summary>
    public static bool IsDictionaryLike(this INamedTypeSymbol type)
    {
        var fullName = type.ToDisplayString();

        return DictionaryTypeNames.Any(name => HasGenericNamePrefix(fullName, name));
    }

    private static bool HasBclName(string name) =>
        name is "System" or "mscorlib" or "netstandard"
        || name.StartsWith(SystemAssemblyPrefix, StringComparison.Ordinal);

    private static bool HasGenericNamePrefix(string fullName, string name) =>
        fullName.StartsWith(name, StringComparison.Ordinal)
        && (fullName.Length == name.Length || fullName[name.Length] is '<' or '`');

    /// <summary>
    /// Whether <paramref name="assembly"/> is part of the .NET base class
    /// library, by name: the core library (<c>System.Private.CoreLib</c>,
    /// <c>mscorlib</c>, <c>netstandard</c>) or a <c>System</c> /
    /// <c>System.*</c> assembly read from metadata. An assembly compiled from
    /// source never is, and neither is one that Metano transpiles
    /// (<c>[TranspileAssembly]</c> or <c>[EmitPackage]</c>), whatever their
    /// name. The exclusion rests on either fact: a project reference is not
    /// always a source assembly (Roslyn retargets a <c>CompilationReference</c>
    /// to a non-source assembly symbol), so a project reference named
    /// <c>System.*</c> without the Metano attributes counts as base class
    /// library. A third-party package named
    /// <c>System.*</c> that carries neither attribute (for example
    /// <c>System.Reactive</c>) counts as base class library; callers that
    /// report on a BCL member then report for it too, never silently.
    /// </summary>
    public static bool IsBclAssembly(this IAssemblySymbol? assembly) =>
        assembly is not (null or ISourceAssemblySymbol)
        && HasBclName(assembly.Name)
        && !assembly.HasTranspileAssembly()
        && !assembly.HasAttribute(EmitPackageAttributeName);

    /// <summary>
    /// Whether <paramref name="handlerType"/> is an interpolated-string handler
    /// of the base class library (<c>DefaultInterpolatedStringHandler</c>,
    /// <c>StringBuilder.AppendInterpolatedStringHandler</c>, …), whose
    /// conversions keep the template-literal lowering (FR-051), as opposed to a
    /// custom handler (FR-112).
    /// </summary>
    public static bool IsBclInterpolatedStringHandler(this ITypeSymbol? handlerType) =>
        handlerType?.ContainingAssembly.IsBclAssembly() == true;

    /// <summary>
    /// True for <c>Dictionary&lt;K,V&gt;</c>, <c>IDictionary&lt;K,V&gt;</c> and
    /// <c>IReadOnlyDictionary&lt;K,V&gt;</c> themselves (not their nested
    /// <c>KeyCollection</c> / <c>ValueCollection</c> types, nor types that
    /// derive from or implement them): the dictionary types the
    /// declarative BCL mappings cover.
    /// </summary>
    public static bool IsBclDictionaryDefinition(this INamedTypeSymbol type) =>
        type.ContainingType is null
        && type.ContainingNamespace?.ToDisplayString() == "System.Collections.Generic"
        && (type.MetadataName is "Dictionary`2" or "IDictionary`2" or "IReadOnlyDictionary`2");

    /// <summary>
    /// True for the BCL set types (and their nested types). A name matches
    /// only up to a generic boundary, as in <see cref="IsDictionaryLike"/>.
    /// </summary>
    public static bool IsSetLike(this INamedTypeSymbol type)
    {
        var fullName = type.ToDisplayString();

        return SetTypeNames.Any(name => HasGenericNamePrefix(fullName, name));
    }

    /// <summary>
    /// True for <c>SortedDictionary&lt;K,V&gt;</c> and <c>SortedList&lt;K,V&gt;</c>
    /// themselves: dictionaries the type mapper does not map to <c>Map</c>,
    /// but whose collection expressions construct one.
    /// </summary>
    public static bool IsBclSortedDictionaryDefinition(this INamedTypeSymbol type) =>
        type.ContainingType is null
        && type.ContainingNamespace?.ToDisplayString() == "System.Collections.Generic"
        && type.MetadataName is "SortedDictionary`2" or "SortedList`2";

    /// <summary>
    /// True for BCL types that map to a TypeScript <c>Array</c> at the
    /// IR level. <c>IEnumerable&lt;T&gt;</c> is intentionally excluded
    /// — it represents a lazy sequence and lowers to
    /// <c>IrIterableTypeRef</c> (TS <c>Iterable&lt;T&gt;</c>) instead;
    /// see the dedicated branch in <see cref="Metano.Compiler.Extraction.IrTypeRefMapper"/>.
    /// </summary>
    public static bool IsCollectionLike(this INamedTypeSymbol type)
    {
        var fullName = type.ToDisplayString();
        return fullName.StartsWith("System.Collections.Generic.List")
            || fullName.StartsWith("System.Collections.Generic.IList")
            || fullName.StartsWith("System.Collections.Generic.IReadOnlyList")
            || fullName.StartsWith("System.Collections.Generic.ICollection")
            || fullName.StartsWith("System.Collections.Immutable.ImmutableList")
            || fullName.StartsWith("System.Collections.Immutable.ImmutableArray")
            || fullName.StartsWith("System.Collections.Generic.Queue")
            || fullName.StartsWith("System.Collections.Generic.Stack");
    }

    /// <summary>
    /// True when <paramref name="type"/> is a C# 15 <c>closed</c> class, or a type
    /// parameter constrained to one: the shapes for which C# proves a switch
    /// exhaustive once every direct subtype has an arm (spec 010 FR-C2).
    /// </summary>
    public static bool IsClosedHierarchy(ITypeSymbol? type) =>
        type switch
        {
            INamedTypeSymbol named => named.IsClosed,
            ITypeParameterSymbol parameter => parameter.ConstraintTypes.Any(IsClosedHierarchy),
            _ => false,
        };

    /// <summary>
    /// True when <paramref name="type"/> is a C# 15 union type: a <c>union</c>
    /// declaration or a hand-written <c>[Union]</c> type implementing <c>IUnion</c>,
    /// from source or from metadata alike (Roslyn's <see cref="ITypeSymbol.IsUnion"/>).
    /// The one rule spec 010 FR-012a reads, at declarations and at use sites.
    /// </summary>
    public static bool IsUnionType(ITypeSymbol? type) => type is { IsUnion: true };
}
