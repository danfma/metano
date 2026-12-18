// Declarative BCL → JavaScript mappings for `System.Collections.Frozen.FrozenDictionary`
// (spec 001 FR-125): the `metano-runtime` `FrozenDictionary` class, a
// snapshot with the comparer given to its factory (contracts/runtime-collections.md).
// `GetAlternateLookup`, `TryGetAlternateLookup`, `GetValueRefOrNullRef` and
// `CopyTo(Span<…>)` have no runtime counterpart and are reported (MS0001).

using System.Collections.Frozen;
using Metano.Annotations;

// ─── Members ────────────────────────────────────────────────
[assembly: MapProperty(
    typeof(FrozenDictionary<,>),
    nameof(FrozenDictionary<int, int>.Count),
    JsProperty = "count",
    DartProperty = "length"
)]
[assembly: MapProperty(
    typeof(FrozenDictionary<,>),
    nameof(FrozenDictionary<int, int>.Comparer),
    JsProperty = "comparer"
)]
[assembly: MapProperty(
    typeof(FrozenDictionary<,>),
    nameof(FrozenDictionary<int, int>.Keys),
    JsProperty = "keys",
    DartProperty = "keys"
)]
[assembly: MapProperty(
    typeof(FrozenDictionary<,>),
    nameof(FrozenDictionary<int, int>.Values),
    JsProperty = "values",
    DartProperty = "values"
)]
[assembly: MapProperty(
    typeof(FrozenDictionary<,>),
    nameof(FrozenDictionary<int, int>.Empty),
    JsTemplate = "FrozenDictionary.empty()",
    RuntimeImports = "FrozenDictionary"
)]
[assembly: MapMethod(
    typeof(FrozenDictionary<,>),
    nameof(FrozenDictionary<int, int>.ContainsKey),
    JsMethod = "containsKey",
    DartMethod = "containsKey"
)]
[assembly: MapMethod(
    typeof(FrozenDictionary<,>),
    nameof(FrozenDictionary<int, int>.TryGetValue),
    JsMethod = "tryGetValue"
)]
[assembly: MapMethod(
    typeof(FrozenDictionary<,>),
    "GetValueOrDefault",
    JsMethod = "getValueOrDefault",
    WhenArgCount = 2
)]
[assembly: MapMethod(
    typeof(FrozenDictionary<,>),
    nameof(FrozenDictionary<int, int>.CopyTo),
    JsMethod = "copyTo",
    WhenArgCount = 2
)]

// ─── Create ─────────────────────────────────────────────────
[assembly: MapMethod(
    typeof(FrozenDictionary),
    nameof(FrozenDictionary.Create),
    JsTemplate = "FrozenDictionary.from($0)",
    RuntimeImports = "FrozenDictionary",
    WhenParameterTypes = new[] { typeof(ReadOnlySpan<>) }
)]
[assembly: MapMethod(
    typeof(FrozenDictionary),
    nameof(FrozenDictionary.Create),
    JsTemplate = "FrozenDictionary.from($1, $0)",
    RuntimeImports = "FrozenDictionary",
    WhenParameterTypes = new[] { typeof(IEqualityComparer<>), typeof(ReadOnlySpan<>) }
)]

// ─── ToFrozenDictionary ─────────────────────────────────────
// Each overload ends in an optional comparer, so each has a rule without it and one with
// it, for the extension call (`$this`) and for the static call (the source is `$0`).
[assembly: MapMethod(
    typeof(FrozenDictionary),
    nameof(FrozenDictionary.ToFrozenDictionary),
    JsTemplate = "FrozenDictionary.from($this)",
    RuntimeImports = "FrozenDictionary",
    WhenParameterTypes = new[] { typeof(IEqualityComparer<>) },
    WhenArgCount = 0
)]
[assembly: MapMethod(
    typeof(FrozenDictionary),
    nameof(FrozenDictionary.ToFrozenDictionary),
    JsTemplate = "FrozenDictionary.from($this, $0)",
    RuntimeImports = "FrozenDictionary",
    WhenParameterTypes = new[] { typeof(IEqualityComparer<>) },
    WhenArgCount = 1
)]
[assembly: MapMethod(
    typeof(FrozenDictionary),
    nameof(FrozenDictionary.ToFrozenDictionary),
    JsTemplate = "FrozenDictionary.fromKeys($this, $0)",
    RuntimeImports = "FrozenDictionary",
    WhenParameterTypes = new[] { typeof(Func<,>), typeof(IEqualityComparer<>) },
    WhenArgCount = 1
)]
[assembly: MapMethod(
    typeof(FrozenDictionary),
    nameof(FrozenDictionary.ToFrozenDictionary),
    JsTemplate = "FrozenDictionary.fromKeys($this, $0, $1)",
    RuntimeImports = "FrozenDictionary",
    WhenParameterTypes = new[] { typeof(Func<,>), typeof(IEqualityComparer<>) },
    WhenArgCount = 2
)]
[assembly: MapMethod(
    typeof(FrozenDictionary),
    nameof(FrozenDictionary.ToFrozenDictionary),
    JsTemplate = "FrozenDictionary.fromSelectors($this, $0, $1)",
    RuntimeImports = "FrozenDictionary",
    WhenParameterTypes = new[] { typeof(Func<,>), typeof(Func<,>), typeof(IEqualityComparer<>) },
    WhenArgCount = 2
)]
[assembly: MapMethod(
    typeof(FrozenDictionary),
    nameof(FrozenDictionary.ToFrozenDictionary),
    JsTemplate = "FrozenDictionary.fromSelectors($this, $0, $1, $2)",
    RuntimeImports = "FrozenDictionary",
    WhenParameterTypes = new[] { typeof(Func<,>), typeof(Func<,>), typeof(IEqualityComparer<>) },
    WhenArgCount = 3
)]
[assembly: MapMethod(
    typeof(FrozenDictionary),
    nameof(FrozenDictionary.ToFrozenDictionary),
    JsTemplate = "FrozenDictionary.from($0)",
    RuntimeImports = "FrozenDictionary",
    WhenParameterTypes = new[] { typeof(IEnumerable<>), typeof(IEqualityComparer<>) },
    WhenArgCount = 1
)]
[assembly: MapMethod(
    typeof(FrozenDictionary),
    nameof(FrozenDictionary.ToFrozenDictionary),
    JsTemplate = "FrozenDictionary.from($0, $1)",
    RuntimeImports = "FrozenDictionary",
    WhenParameterTypes = new[] { typeof(IEnumerable<>), typeof(IEqualityComparer<>) },
    WhenArgCount = 2
)]
[assembly: MapMethod(
    typeof(FrozenDictionary),
    nameof(FrozenDictionary.ToFrozenDictionary),
    JsTemplate = "FrozenDictionary.fromKeys($0, $1)",
    RuntimeImports = "FrozenDictionary",
    WhenParameterTypes = new[]
    {
        typeof(IEnumerable<>),
        typeof(Func<,>),
        typeof(IEqualityComparer<>),
    },
    WhenArgCount = 2
)]
[assembly: MapMethod(
    typeof(FrozenDictionary),
    nameof(FrozenDictionary.ToFrozenDictionary),
    JsTemplate = "FrozenDictionary.fromKeys($0, $1, $2)",
    RuntimeImports = "FrozenDictionary",
    WhenParameterTypes = new[]
    {
        typeof(IEnumerable<>),
        typeof(Func<,>),
        typeof(IEqualityComparer<>),
    },
    WhenArgCount = 3
)]
[assembly: MapMethod(
    typeof(FrozenDictionary),
    nameof(FrozenDictionary.ToFrozenDictionary),
    JsTemplate = "FrozenDictionary.fromSelectors($0, $1, $2)",
    RuntimeImports = "FrozenDictionary",
    WhenParameterTypes = new[]
    {
        typeof(IEnumerable<>),
        typeof(Func<,>),
        typeof(Func<,>),
        typeof(IEqualityComparer<>),
    },
    WhenArgCount = 3
)]
[assembly: MapMethod(
    typeof(FrozenDictionary),
    nameof(FrozenDictionary.ToFrozenDictionary),
    JsTemplate = "FrozenDictionary.fromSelectors($0, $1, $2, $3)",
    RuntimeImports = "FrozenDictionary",
    WhenParameterTypes = new[]
    {
        typeof(IEnumerable<>),
        typeof(Func<,>),
        typeof(Func<,>),
        typeof(IEqualityComparer<>),
    },
    WhenArgCount = 4
)]
