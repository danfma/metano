// Declarative BCL → JavaScript mappings for the read-only list view (spec 011 FR-054,
// stage 011h): `ReadOnlyCollection<T>` is the `metano-runtime` `ReadOnlyList` class, a
// live view over a `List` or an array (contracts/runtime-collections.md § ReadOnlyList).
// Members are plain renames; the indexer is the element-access bridge's `get`. The view
// is built by its constructor, by `List<T>.AsReadOnly()` (the free `asReadOnly` helper,
// which throws NullReferenceException for a null list as the member call does) and by
// `Array.AsReadOnly(array)`.

// `ReadOnlyDictionary<K, V>` is the runtime `ReadOnlyDictionary` class, a live view over
// another dictionary (spec 001 FR-124), built by its constructor and by the
// `CollectionExtensions.AsReadOnly` extension over an `IDictionary<K, V>`.

using System.Collections.ObjectModel;
using Metano.Annotations;

[assembly: MapProperty(
    typeof(ReadOnlyCollection<>),
    nameof(ReadOnlyCollection<int>.Count),
    JsProperty = "count"
)]
[assembly: MapProperty(
    typeof(ReadOnlyCollection<>),
    nameof(ReadOnlyCollection<int>.Empty),
    JsTemplate = "ReadOnlyList.empty()",
    RuntimeImports = "ReadOnlyList"
)]
[assembly: MapMethod(
    typeof(ReadOnlyCollection<>),
    nameof(ReadOnlyCollection<int>.Contains),
    JsMethod = "contains"
)]
[assembly: MapMethod(
    typeof(ReadOnlyCollection<>),
    nameof(ReadOnlyCollection<int>.IndexOf),
    JsMethod = "indexOf"
)]
[assembly: MapMethod(
    typeof(ReadOnlyCollection<>),
    nameof(ReadOnlyCollection<int>.CopyTo),
    JsMethod = "copyTo"
)]
[assembly: MapMethod(
    typeof(ReadOnlyCollection<>),
    MapMethodAttribute.ConstructorName,
    JsTemplate = "new ReadOnlyList<$T0>($0)",
    RuntimeImports = "ReadOnlyList",
    WhenParameterTypes = new[] { typeof(IList<>) }
)]
[assembly: MapMethod(
    typeof(List<>),
    nameof(List<int>.AsReadOnly),
    JsTemplate = "asReadOnly($this)",
    RuntimeImports = "asReadOnly"
)]
[assembly: MapMethod(
    typeof(Array),
    nameof(Array.AsReadOnly),
    JsTemplate = "ReadOnlyList.fromArray($0)",
    RuntimeImports = "ReadOnlyList"
)]

// ─── ReadOnlyDictionary<K, V> ───────────────────────────────
[assembly: MapProperty(
    typeof(ReadOnlyDictionary<,>),
    nameof(ReadOnlyDictionary<int, int>.Count),
    JsProperty = "count",
    DartProperty = "length"
)]
[assembly: MapProperty(
    typeof(ReadOnlyDictionary<,>),
    nameof(ReadOnlyDictionary<int, int>.Keys),
    JsProperty = "keys",
    DartProperty = "keys"
)]
[assembly: MapProperty(
    typeof(ReadOnlyDictionary<,>),
    nameof(ReadOnlyDictionary<int, int>.Values),
    JsProperty = "values",
    DartProperty = "values"
)]
[assembly: MapProperty(
    typeof(ReadOnlyDictionary<,>),
    nameof(ReadOnlyDictionary<int, int>.Empty),
    JsTemplate = "ReadOnlyDictionary.empty()",
    RuntimeImports = "ReadOnlyDictionary"
)]
[assembly: MapProperty(typeof(ReadOnlyDictionary<,>), "Dictionary", JsProperty = "dictionary")]
[assembly: MapMethod(
    typeof(ReadOnlyDictionary<,>),
    nameof(ReadOnlyDictionary<int, int>.ContainsKey),
    JsMethod = "containsKey",
    DartMethod = "containsKey"
)]
[assembly: MapMethod(
    typeof(ReadOnlyDictionary<,>),
    nameof(ReadOnlyDictionary<int, int>.TryGetValue),
    JsMethod = "tryGetValue"
)]
[assembly: MapMethod(
    typeof(ReadOnlyDictionary<,>),
    "GetValueOrDefault",
    JsMethod = "getValueOrDefault",
    WhenArgCount = 2
)]
[assembly: MapMethod(
    typeof(ReadOnlyDictionary<,>),
    MapMethodAttribute.ConstructorName,
    JsTemplate = "new ReadOnlyDictionary<$T0, $T1>($0)",
    RuntimeImports = "ReadOnlyDictionary",
    WhenParameterTypes = new[] { typeof(IDictionary<,>) }
)]
// The compiler normalizes `source.AsReadOnly()` to the static call, so the
// parameter type tells the two overloads apart.
[assembly: MapMethod(
    typeof(CollectionExtensions),
    nameof(CollectionExtensions.AsReadOnly),
    JsTemplate = "new ReadOnlyDictionary<$T0, $T1>($0)",
    RuntimeImports = "ReadOnlyDictionary",
    WhenParameterTypes = new[] { typeof(IDictionary<,>) }
)]
[assembly: MapMethod(
    typeof(CollectionExtensions),
    nameof(CollectionExtensions.AsReadOnly),
    JsTemplate = "new ReadOnlyList<$T0>($0)",
    RuntimeImports = "ReadOnlyList",
    WhenParameterTypes = new[] { typeof(IList<>) }
)]

// ─── ReadOnlyDictionary<K, V> views ─────────────────────────
[assembly: MapProperty(
    typeof(ReadOnlyDictionary<,>.KeyCollection),
    nameof(ReadOnlyDictionary<int, int>.KeyCollection.Count),
    JsProperty = "count",
    DartProperty = "length"
)]
[assembly: MapProperty(
    typeof(ReadOnlyDictionary<,>.ValueCollection),
    nameof(ReadOnlyDictionary<int, int>.ValueCollection.Count),
    JsProperty = "count",
    DartProperty = "length"
)]
[assembly: MapMethod(
    typeof(ReadOnlyDictionary<,>.KeyCollection),
    "Contains",
    JsMethod = "contains",
    DartMethod = "contains"
)]
[assembly: MapMethod(
    typeof(ReadOnlyDictionary<,>.KeyCollection),
    nameof(ReadOnlyDictionary<int, int>.KeyCollection.CopyTo),
    JsMethod = "copyTo"
)]
[assembly: MapMethod(
    typeof(ReadOnlyDictionary<,>.ValueCollection),
    nameof(ReadOnlyDictionary<int, int>.ValueCollection.CopyTo),
    JsMethod = "copyTo"
)]
