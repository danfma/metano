namespace Metano.Compiler.IR;

/// <summary>
/// The neutral shape facts of an <see cref="IrCollectionKind"/>: which kinds
/// address their elements by key, which hold a set of distinct elements, which
/// are immutable and which are the mutable interfaces (spec 011 FR-001,
/// FR-054). The one rule every target and extraction site
/// reads them from.
/// </summary>
public static class IrCollectionKinds
{
    private static readonly IReadOnlyDictionary<
        IrCollectionKind,
        IReadOnlyList<IrCollectionKind>
    > ImplementersByInterface = new Dictionary<IrCollectionKind, IReadOnlyList<IrCollectionKind>>
    {
        [IrCollectionKind.IList] =
        [
            IrCollectionKind.List,
            IrCollectionKind.ReadOnlyCollection,
            IrCollectionKind.SortedListView,
            IrCollectionKind.ImmutableListBuilder,
            IrCollectionKind.ImmutableArrayBuilder,
            IrCollectionKind.ImmutableList,
            IrCollectionKind.ImmutableArray,
        ],
        [IrCollectionKind.IReadOnlyList] =
        [
            IrCollectionKind.List,
            IrCollectionKind.ReadOnlyCollection,
            IrCollectionKind.ImmutableList,
            IrCollectionKind.ImmutableArray,
            IrCollectionKind.ImmutableListBuilder,
            IrCollectionKind.ImmutableArrayBuilder,
        ],
        [IrCollectionKind.ICollection] =
        [
            IrCollectionKind.List,
            IrCollectionKind.HashSet,
            IrCollectionKind.Dictionary,
            IrCollectionKind.ReadOnlyCollection,
            IrCollectionKind.SortedSet,
            IrCollectionKind.SortedListView,
            IrCollectionKind.ImmutableListBuilder,
            IrCollectionKind.ImmutableArrayBuilder,
            IrCollectionKind.ImmutableHashSetBuilder,
            IrCollectionKind.ImmutableList,
            IrCollectionKind.ImmutableArray,
            IrCollectionKind.ImmutableHashSet,
            IrCollectionKind.ReadOnlyDictionary,
            IrCollectionKind.FrozenDictionary,
        ],
        [IrCollectionKind.IReadOnlyCollection] =
        [
            IrCollectionKind.List,
            IrCollectionKind.HashSet,
            IrCollectionKind.Queue,
            IrCollectionKind.Stack,
            IrCollectionKind.Dictionary,
            IrCollectionKind.KeyCollection,
            IrCollectionKind.ValueCollection,
            IrCollectionKind.ReadOnlyCollection,
            IrCollectionKind.ImmutableList,
            IrCollectionKind.ImmutableArray,
            IrCollectionKind.ImmutableHashSet,
            IrCollectionKind.ImmutableDictionary,
            IrCollectionKind.ImmutableListBuilder,
            IrCollectionKind.ImmutableArrayBuilder,
            IrCollectionKind.ImmutableHashSetBuilder,
            IrCollectionKind.ImmutableDictionaryBuilder,
            IrCollectionKind.SortedSet,
            IrCollectionKind.SortedDictionary,
            IrCollectionKind.SortedList,
            IrCollectionKind.ConcurrentDictionary,
            IrCollectionKind.ReadOnlyDictionary,
            IrCollectionKind.FrozenDictionary,
        ],
        [IrCollectionKind.IDictionary] =
        [
            IrCollectionKind.Dictionary,
            IrCollectionKind.SortedDictionary,
            IrCollectionKind.SortedList,
            IrCollectionKind.ConcurrentDictionary,
            IrCollectionKind.ImmutableDictionaryBuilder,
            IrCollectionKind.ImmutableDictionary,
            IrCollectionKind.ReadOnlyDictionary,
            IrCollectionKind.FrozenDictionary,
        ],
        [IrCollectionKind.IReadOnlyDictionary] =
        [
            IrCollectionKind.Dictionary,
            IrCollectionKind.SortedDictionary,
            IrCollectionKind.SortedList,
            IrCollectionKind.ConcurrentDictionary,
            IrCollectionKind.ImmutableDictionaryBuilder,
            IrCollectionKind.ImmutableDictionary,
            IrCollectionKind.ReadOnlyDictionary,
            IrCollectionKind.FrozenDictionary,
        ],
        [IrCollectionKind.ISet] =
        [
            IrCollectionKind.HashSet,
            IrCollectionKind.SortedSet,
            IrCollectionKind.ImmutableHashSetBuilder,
            IrCollectionKind.ImmutableHashSet,
        ],
        [IrCollectionKind.IReadOnlySet] =
        [
            IrCollectionKind.HashSet,
            IrCollectionKind.SortedSet,
            IrCollectionKind.ImmutableHashSet,
        ],
        [IrCollectionKind.IImmutableList] =
        [
            IrCollectionKind.ImmutableList,
            IrCollectionKind.ImmutableArray,
        ],
        [IrCollectionKind.IImmutableSet] = [IrCollectionKind.ImmutableHashSet],
        [IrCollectionKind.IImmutableDictionary] = [IrCollectionKind.ImmutableDictionary],
    };

    private static readonly IReadOnlyDictionary<IrCollectionKind, string> ClrNamesByKind =
        new Dictionary<IrCollectionKind, string>
        {
            [IrCollectionKind.List] = "List`1",
            [IrCollectionKind.IList] = "IList`1",
            [IrCollectionKind.ICollection] = "ICollection`1",
            [IrCollectionKind.IReadOnlyList] = "IReadOnlyList`1",
            [IrCollectionKind.IReadOnlyCollection] = "IReadOnlyCollection`1",
            [IrCollectionKind.Dictionary] = "Dictionary`2",
            [IrCollectionKind.IDictionary] = "IDictionary`2",
            [IrCollectionKind.IReadOnlyDictionary] = "IReadOnlyDictionary`2",
            [IrCollectionKind.HashSet] = "HashSet`1",
            [IrCollectionKind.ISet] = "ISet`1",
            [IrCollectionKind.IReadOnlySet] = "IReadOnlySet`1",
            [IrCollectionKind.Queue] = "Queue`1",
            [IrCollectionKind.Stack] = "Stack`1",
            [IrCollectionKind.ReadOnlyCollection] = "ReadOnlyCollection`1",
            [IrCollectionKind.ImmutableList] = "ImmutableList`1",
            [IrCollectionKind.ImmutableArray] = "ImmutableArray`1",
            [IrCollectionKind.ImmutableHashSet] = "ImmutableHashSet`1",
            [IrCollectionKind.ImmutableDictionary] = "ImmutableDictionary`2",
            [IrCollectionKind.IImmutableList] = "IImmutableList`1",
            [IrCollectionKind.IImmutableSet] = "IImmutableSet`1",
            [IrCollectionKind.IImmutableDictionary] = "IImmutableDictionary`2",
            [IrCollectionKind.ImmutableListBuilder] = "ImmutableList`1+Builder",
            [IrCollectionKind.ImmutableArrayBuilder] = "ImmutableArray`1+Builder",
            [IrCollectionKind.ImmutableHashSetBuilder] = "ImmutableHashSet`1+Builder",
            [IrCollectionKind.ImmutableDictionaryBuilder] = "ImmutableDictionary`2+Builder",
            [IrCollectionKind.SortedSet] = "SortedSet`1",
            [IrCollectionKind.SortedDictionary] = "SortedDictionary`2",
            [IrCollectionKind.SortedList] = "SortedList`2",
            [IrCollectionKind.ConcurrentDictionary] = "ConcurrentDictionary`2",
            [IrCollectionKind.ReadOnlyDictionary] = "ReadOnlyDictionary`2",
            [IrCollectionKind.FrozenDictionary] = "FrozenDictionary`2",
        };

    /// <summary>
    /// Whether elements of <paramref name="kind"/> are addressed by key: the
    /// dictionaries, their interfaces and the immutable dictionary builder.
    /// </summary>
    public static bool IsKeyed(IrCollectionKind kind) =>
        kind
            is IrCollectionKind.Dictionary
                or IrCollectionKind.IDictionary
                or IrCollectionKind.IReadOnlyDictionary
                or IrCollectionKind.ImmutableDictionary
                or IrCollectionKind.IImmutableDictionary
                or IrCollectionKind.ImmutableDictionaryBuilder
                or IrCollectionKind.SortedDictionary
                or IrCollectionKind.SortedList
                or IrCollectionKind.ConcurrentDictionary
                or IrCollectionKind.ReadOnlyDictionary
                or IrCollectionKind.FrozenDictionary;

    /// <summary>
    /// Whether <paramref name="kind"/> holds a set of distinct elements: the
    /// sets, their interfaces and the immutable set builder.
    /// </summary>
    public static bool IsSet(IrCollectionKind kind) =>
        kind
            is IrCollectionKind.HashSet
                or IrCollectionKind.ISet
                or IrCollectionKind.IReadOnlySet
                or IrCollectionKind.ImmutableHashSet
                or IrCollectionKind.IImmutableSet
                or IrCollectionKind.ImmutableHashSetBuilder
                or IrCollectionKind.SortedSet;

    /// <summary>
    /// Whether <paramref name="kind"/> is an immutable collection whose .NET
    /// type implements the mutable collection interfaces with mutators that
    /// throw <c>NotSupportedException</c>: <c>ImmutableList&lt;T&gt;</c>,
    /// <c>ImmutableArray&lt;T&gt;</c>, <c>ImmutableHashSet&lt;T&gt;</c> and
    /// <c>ImmutableDictionary&lt;K, V&gt;</c>.
    /// </summary>
    public static bool IsImmutable(IrCollectionKind kind) =>
        kind
            is IrCollectionKind.ImmutableList
                or IrCollectionKind.ImmutableArray
                or IrCollectionKind.ImmutableHashSet
                or IrCollectionKind.ImmutableDictionary;

    /// <summary>
    /// Whether <paramref name="kind"/> is a mutable collection interface:
    /// <c>IList&lt;T&gt;</c>, <c>ICollection&lt;T&gt;</c>, <c>ISet&lt;T&gt;</c> or
    /// <c>IDictionary&lt;K, V&gt;</c>.
    /// </summary>
    public static bool IsMutableInterface(IrCollectionKind kind) =>
        kind
            is IrCollectionKind.IList
                or IrCollectionKind.ICollection
                or IrCollectionKind.ISet
                or IrCollectionKind.IDictionary;

    /// <summary>The list class kind when <paramref name="kind"/> is a list interface, else <paramref name="kind"/>.</summary>
    public static IrCollectionKind ArrayBackedKindOf(IrCollectionKind kind) =>
        kind
            is IrCollectionKind.IList
                or IrCollectionKind.ICollection
                or IrCollectionKind.IReadOnlyList
                or IrCollectionKind.IReadOnlyCollection
            ? IrCollectionKind.List
            : kind;

    /// <summary>The CLR definition name (<c>System.Collections.Generic.List`1</c>) of <paramref name="kind"/>.</summary>
    public static string ClrNameOf(IrCollectionKind kind) =>
        $"{ClrNamespaceOf(kind)}.{ClrNamesByKind[kind]}";

    /// <summary>The CLR definition name of <paramref name="kind"/>, <c>null</c> for a kind with none.</summary>
    public static string? TryClrNameOf(IrCollectionKind kind) =>
        ClrNamesByKind.ContainsKey(kind) ? ClrNameOf(kind) : null;

    /// <summary>The kind a CLR definition name names, <c>null</c> for any other type.</summary>
    public static IrCollectionKind? KindOfClrName(string clrName) =>
        ClrNamesByKind
            .Where(entry => ClrNameOf(entry.Key) == clrName)
            .Select(entry => (IrCollectionKind?)entry.Key)
            .FirstOrDefault();

    /// <summary>Whether <paramref name="kind"/> is a collection interface (no runtime value).</summary>
    public static bool IsInterface(IrCollectionKind kind) =>
        ImplementersByInterface.ContainsKey(kind);

    /// <summary>The concrete classes whose instances a value of <paramref name="kind"/> can be.</summary>
    public static IReadOnlyList<IrCollectionKind> ClassesOf(IrCollectionKind kind) =>
        ImplementersByInterface.TryGetValue(kind, out var implementers) ? implementers : [kind];

    /// <summary>The collection interfaces the runtime class <paramref name="kind"/> implements.</summary>
    public static IReadOnlyList<IrCollectionKind> InterfacesImplementedBy(IrCollectionKind kind) =>
        [
            .. ImplementersByInterface
                .Where(entry => entry.Value.Contains(kind))
                .Select(entry => entry.Key),
        ];

    /// <summary>The concrete collection class kinds (every CLR-named kind that is not an interface).</summary>
    public static IEnumerable<IrCollectionKind> ClassKinds() =>
        ClrNamesByKind.Keys.Where(kind => !IsInterface(kind));

    /// <summary>The immutable class a collection expression builds for an <c>IImmutable*</c> target; any other kind is its own.</summary>
    public static IrCollectionKind BuiltImmutableKind(IrCollectionKind kind) =>
        kind switch
        {
            IrCollectionKind.IImmutableList => IrCollectionKind.ImmutableList,
            IrCollectionKind.IImmutableSet => IrCollectionKind.ImmutableHashSet,
            IrCollectionKind.IImmutableDictionary => IrCollectionKind.ImmutableDictionary,
            _ => kind,
        };

    /// <summary>
    /// The concrete collection classes whose constructions carry their type arguments
    /// when a compilation asks runtime questions about <paramref name="questionedCollectionTypes"/>.
    /// </summary>
    public static IReadOnlySet<IrCollectionKind> QuestionedClassesOf(
        IReadOnlySet<string> questionedCollectionTypes
    ) =>
        questionedCollectionTypes
            .Select(KindOfClrName)
            .OfType<IrCollectionKind>()
            .SelectMany(ClassesOf)
            .ToHashSet();

    private static string ClrNamespaceOf(IrCollectionKind kind) =>
        kind switch
        {
            IrCollectionKind.ReadOnlyCollection or IrCollectionKind.ReadOnlyDictionary =>
                "System.Collections.ObjectModel",
            IrCollectionKind.FrozenDictionary => "System.Collections.Frozen",
            IrCollectionKind.ConcurrentDictionary => "System.Collections.Concurrent",
            IrCollectionKind.IImmutableList
            or IrCollectionKind.IImmutableSet
            or IrCollectionKind.IImmutableDictionary => "System.Collections.Immutable",
            _ when IsImmutable(kind)
                    || kind
                        is IrCollectionKind.ImmutableListBuilder
                            or IrCollectionKind.ImmutableArrayBuilder
                            or IrCollectionKind.ImmutableHashSetBuilder
                            or IrCollectionKind.ImmutableDictionaryBuilder =>
                "System.Collections.Immutable",
            _ => "System.Collections.Generic",
        };
}
