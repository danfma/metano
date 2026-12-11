// Declarative BCL → JavaScript mappings for the comparers.
//
// System.StringComparer (#687): the ordinal comparers are the `StringComparer` runtime
// singletons, which a Dictionary<string, V>, a HashSet<string> or a sort takes as its
// comparer. The culture-sensitive comparers (CurrentCulture, InvariantCulture, ...) have no
// counterpart and stay unmapped.

using Metano.Annotations;

[assembly: MapProperty(
    typeof(StringComparer),
    nameof(StringComparer.Ordinal),
    JsTemplate = "StringComparer.ordinal",
    RuntimeImports = "StringComparer"
)]
[assembly: MapProperty(
    typeof(StringComparer),
    nameof(StringComparer.OrdinalIgnoreCase),
    JsTemplate = "StringComparer.ordinalIgnoreCase",
    RuntimeImports = "StringComparer"
)]

// IComparable<T>.CompareTo / IComparable.CompareTo called through the interface or a type
// parameter (#769): the receiver may be a string or a number, which have no `compareTo` in
// JavaScript, so the call goes through `comparableCompareTo`. A string compares as
// string.CompareTo (culture-sensitive); any other value in Comparer<T>.Default's order,
// which calls an object's own `compareTo`. A call on a concrete type keeps that type's
// mapping (or its own `compareTo`).

[assembly: MapMethod(
    typeof(IComparable<>),
    nameof(IComparable<int>.CompareTo),
    JsTemplate = "comparableCompareTo($this, $0)",
    RuntimeImports = "comparableCompareTo"
)]
[assembly: MapMethod(
    typeof(IComparable),
    nameof(IComparable.CompareTo),
    JsTemplate = "comparableCompareTo($this, $0)",
    RuntimeImports = "comparableCompareTo"
)]

// `Comparer<T>.Default` and `Comparer<T>.Create(comparison)` (#845): the runtime's default
// comparer, the order `Sort` and the sorted collections already use, and a comparer that
// wraps the comparison. In a type position `Comparer<T>` is the runtime `IComparer<T>`, as
// `EqualityComparer<T>` is `IEqualityComparer<T>`.

[assembly: MapProperty(
    typeof(Comparer<>),
    nameof(Comparer<int>.Default),
    JsTemplate = "defaultComparerFor()",
    RuntimeImports = "defaultComparerFor"
)]
[assembly: MapMethod(
    typeof(Comparer<>),
    nameof(Comparer<int>.Create),
    JsTemplate = "createComparer($0)",
    RuntimeImports = "createComparer"
)]
