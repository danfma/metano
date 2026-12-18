// Declarative BCL → JavaScript mappings for the instance members of `long` and `ulong`,
// which are `bigint` values (spec 012 FR-037, FR-040).
//
// ToString(format) / ToString(format, provider): `formatInt64` implements .NET's
// invariant-culture standard formats; the provider is ignored (#308) and, as in every
// provider overload, not evaluated. ToString(provider) is the native `toString()`, which
// would otherwise read the provider as a radix; ToString() keeps the native call.
//
// CompareTo(long) / Equals(long): `compareInt64` returns `-1`, `0` or `1`, as C# does;
// `===` compares two `bigint` values exactly. `Equals(object)` goes through
// `objectEquals`, as `object.Equals(a, b)` does, since a `bigint` has no `equals` method.

using Metano.Annotations;

[assembly: MapMethod(
    typeof(long),
    nameof(long.ToString),
    JsTemplate = "formatInt64($this, $0)",
    RuntimeImports = "formatInt64",
    WhenParameterTypes = [typeof(string)]
)]
[assembly: MapMethod(
    typeof(long),
    nameof(long.ToString),
    JsTemplate = "formatInt64($this, $0)",
    RuntimeImports = "formatInt64",
    WhenParameterTypes = [typeof(string), typeof(IFormatProvider)]
)]
[assembly: MapMethod(
    typeof(long),
    nameof(long.CompareTo),
    JsTemplate = "compareInt64($this, $0)",
    RuntimeImports = "compareInt64",
    WhenParameterTypes = [typeof(long)]
)]
[assembly: MapMethod(
    typeof(long),
    nameof(long.Equals),
    JsTemplate = "($this === $0)",
    WhenParameterTypes = [typeof(long)]
)]
[assembly: MapMethod(
    typeof(ulong),
    nameof(ulong.ToString),
    JsTemplate = "formatInt64($this, $0)",
    RuntimeImports = "formatInt64",
    WhenParameterTypes = [typeof(string)]
)]
[assembly: MapMethod(
    typeof(ulong),
    nameof(ulong.ToString),
    JsTemplate = "formatInt64($this, $0)",
    RuntimeImports = "formatInt64",
    WhenParameterTypes = [typeof(string), typeof(IFormatProvider)]
)]
[assembly: MapMethod(
    typeof(ulong),
    nameof(ulong.CompareTo),
    JsTemplate = "compareInt64($this, $0)",
    RuntimeImports = "compareInt64",
    WhenParameterTypes = [typeof(ulong)]
)]
[assembly: MapMethod(
    typeof(ulong),
    nameof(ulong.Equals),
    JsTemplate = "($this === $0)",
    WhenParameterTypes = [typeof(ulong)]
)]
[assembly: MapMethod(
    typeof(long),
    nameof(long.Equals),
    JsTemplate = "objectEquals($this, $0)",
    RuntimeImports = "objectEquals",
    WhenParameterTypes = [typeof(object)]
)]
[assembly: MapMethod(
    typeof(ulong),
    nameof(ulong.Equals),
    JsTemplate = "objectEquals($this, $0)",
    RuntimeImports = "objectEquals",
    WhenParameterTypes = [typeof(object)]
)]

// Array.LongLength (spec 012 FR-036): the `number` length as a `bigint`.
[assembly: MapProperty(
    typeof(Array),
    nameof(Array.LongLength),
    JsTemplate = "BigInt($this.length)"
)]
[assembly: MapMethod(
    typeof(long),
    nameof(long.ToString),
    JsTemplate = "$this.toString()",
    WhenParameterTypes = [typeof(IFormatProvider)]
)]
[assembly: MapMethod(
    typeof(ulong),
    nameof(ulong.ToString),
    JsTemplate = "$this.toString()",
    WhenParameterTypes = [typeof(IFormatProvider)]
)]

// `nint` / `nuint` (spec 012 FR-005, DECIDED-2, #560): 64-bit `bigint` values (#529), so
// every instance member mapped above for `long` / `ulong` is mapped here to the same template:
// `ToString(format)` formats as `long` / `ulong` do (baseline FR-051), `ToString(provider)`
// is the native `toString()`, `CompareTo` returns `-1`, `0` or `1` and `Equals` compares
// exactly. `Equals(object)` cannot tell a boxed `nint` from a boxed `long` of the same
// value, which share one JS representation: .NET returns false there.
[assembly: MapMethod(
    typeof(nint),
    nameof(nint.ToString),
    JsTemplate = "formatInt64($this, $0)",
    RuntimeImports = "formatInt64",
    WhenParameterTypes = [typeof(string)]
)]
[assembly: MapMethod(
    typeof(nint),
    nameof(nint.ToString),
    JsTemplate = "formatInt64($this, $0)",
    RuntimeImports = "formatInt64",
    WhenParameterTypes = [typeof(string), typeof(IFormatProvider)]
)]
[assembly: MapMethod(
    typeof(nuint),
    nameof(nuint.ToString),
    JsTemplate = "formatInt64($this, $0)",
    RuntimeImports = "formatInt64",
    WhenParameterTypes = [typeof(string)]
)]
[assembly: MapMethod(
    typeof(nuint),
    nameof(nuint.ToString),
    JsTemplate = "formatInt64($this, $0)",
    RuntimeImports = "formatInt64",
    WhenParameterTypes = [typeof(string), typeof(IFormatProvider)]
)]
[assembly: MapMethod(
    typeof(nint),
    nameof(nint.ToString),
    JsTemplate = "$this.toString()",
    WhenParameterTypes = [typeof(IFormatProvider)]
)]
[assembly: MapMethod(
    typeof(nuint),
    nameof(nuint.ToString),
    JsTemplate = "$this.toString()",
    WhenParameterTypes = [typeof(IFormatProvider)]
)]
[assembly: MapMethod(
    typeof(nint),
    nameof(nint.CompareTo),
    JsTemplate = "compareInt64($this, $0)",
    RuntimeImports = "compareInt64",
    WhenParameterTypes = [typeof(nint)]
)]
[assembly: MapMethod(
    typeof(nuint),
    nameof(nuint.CompareTo),
    JsTemplate = "compareInt64($this, $0)",
    RuntimeImports = "compareInt64",
    WhenParameterTypes = [typeof(nuint)]
)]
[assembly: MapMethod(
    typeof(nint),
    nameof(nint.Equals),
    JsTemplate = "($this === $0)",
    WhenParameterTypes = [typeof(nint)]
)]
[assembly: MapMethod(
    typeof(nuint),
    nameof(nuint.Equals),
    JsTemplate = "($this === $0)",
    WhenParameterTypes = [typeof(nuint)]
)]
[assembly: MapMethod(
    typeof(nint),
    nameof(nint.Equals),
    JsTemplate = "objectEquals($this, $0)",
    RuntimeImports = "objectEquals",
    WhenParameterTypes = [typeof(object)]
)]
[assembly: MapMethod(
    typeof(nuint),
    nameof(nuint.Equals),
    JsTemplate = "objectEquals($this, $0)",
    RuntimeImports = "objectEquals",
    WhenParameterTypes = [typeof(object)]
)]
