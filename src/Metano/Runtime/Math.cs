// Declarative BCL → JavaScript mappings for System.Math.
//
// JS exposes a global Math object whose method names happen to be the lowercase
// equivalents of System.Math's PascalCase methods, so the simple-rename form is enough
// for most of the helpers covered here. The receiver is preserved verbatim — the
// IdentifierHandler renders the type reference `Math` as the bare identifier `Math`,
// and the JS global has the same name.
//
// `Math.Round` is the exception: JS `Math.round` rounds a midpoint toward +Infinity and
// takes no digit count, while C# rounds a midpoint to the nearest even number by
// default and accepts a digit count and a `MidpointRounding` mode. Every `double`
// overload lowers to the runtime `roundNumber(value, digits?, mode?)` helper. The
// extractor normalizes `Math.Round(x, mode)` to `Math.Round(x, 0, mode)` first, so the
// argument count alone picks the template. The `decimal` overloads never reach these
// entries: the extractor rewrites them to `decimal.Round` (see Decimal.cs).

using Metano.Annotations;

// The constants (#686): without an entry the name is emitted camel-cased (`Math.pI`).
// JavaScript has no `Math.TAU`.
[assembly: MapProperty(typeof(Math), nameof(Math.PI), JsTemplate = "Math.PI")]
[assembly: MapProperty(typeof(Math), nameof(Math.E), JsTemplate = "Math.E")]
[assembly: MapProperty(typeof(Math), nameof(Math.Tau), JsTemplate = "(2 * Math.PI)")]

[assembly: MapMethod(
    typeof(Math),
    nameof(Math.Round),
    JsTemplate = "roundNumber($0)",
    RuntimeImports = "roundNumber",
    WhenArgCount = 1
)]
[assembly: MapMethod(
    typeof(Math),
    nameof(Math.Round),
    JsTemplate = "roundNumber($0, $1)",
    RuntimeImports = "roundNumber",
    WhenArgCount = 2
)]
[assembly: MapMethod(
    typeof(Math),
    nameof(Math.Round),
    JsTemplate = "roundNumber($0, $1, $2)",
    RuntimeImports = "roundNumber",
    WhenArgCount = 3
)]

// `MidpointRounding` lowers to the runtime mirror of the enum, whose members keep the
// .NET names and numeric values.
[assembly: ExportFromBcl(
    typeof(MidpointRounding),
    ExportedName = "MidpointRounding",
    FromPackage = "metano-runtime"
)]

// The 64-bit overloads (spec 012 FR-035): JS `Math.max` and its siblings throw a
// `TypeError` for a `bigint`, so the `long` / `ulong` overloads of `Math` and the
// matching `long` / `ulong` statics lower to the `metano-runtime` helpers, which
// evaluate each argument once and throw .NET's exceptions. They precede the name-only
// renames below, which the first matching declaration overrides. The
// `out` forms keep their `out` slot unread: the helper returns `[result, out]`.
// `Math.BigMul(long, long)` (an `Int128`) and the bit-twiddling statics stay unmapped.
[assembly: MapMethod(
    typeof(Math),
    nameof(Math.Abs),
    JsTemplate = "absInt64($0)",
    RuntimeImports = "absInt64",
    WhenParameterTypes = [typeof(long)]
)]
[assembly: MapMethod(
    typeof(Math),
    nameof(Math.Max),
    JsTemplate = "maxInt64($0, $1)",
    RuntimeImports = "maxInt64",
    WhenParameterTypes = [typeof(long), typeof(long)]
)]
[assembly: MapMethod(
    typeof(Math),
    nameof(Math.Max),
    JsTemplate = "maxUInt64($0, $1)",
    RuntimeImports = "maxUInt64",
    WhenParameterTypes = [typeof(ulong), typeof(ulong)]
)]
[assembly: MapMethod(
    typeof(Math),
    nameof(Math.Min),
    JsTemplate = "minInt64($0, $1)",
    RuntimeImports = "minInt64",
    WhenParameterTypes = [typeof(long), typeof(long)]
)]
[assembly: MapMethod(
    typeof(Math),
    nameof(Math.Min),
    JsTemplate = "minUInt64($0, $1)",
    RuntimeImports = "minUInt64",
    WhenParameterTypes = [typeof(ulong), typeof(ulong)]
)]
[assembly: MapMethod(
    typeof(Math),
    nameof(Math.Sign),
    JsTemplate = "signInt64($0)",
    RuntimeImports = "signInt64",
    WhenParameterTypes = [typeof(long)]
)]
[assembly: MapMethod(
    typeof(Math),
    nameof(Math.Clamp),
    JsTemplate = "clampInt64($0, $1, $2)",
    RuntimeImports = "clampInt64",
    WhenParameterTypes = [typeof(long), typeof(long), typeof(long)]
)]
[assembly: MapMethod(
    typeof(Math),
    nameof(Math.Clamp),
    JsTemplate = "clampUInt64($0, $1, $2)",
    RuntimeImports = "clampUInt64",
    WhenParameterTypes = [typeof(ulong), typeof(ulong), typeof(ulong)]
)]
[assembly: MapMethod(
    typeof(Math),
    nameof(Math.DivRem),
    JsTemplate = "divRemInt64($0, $1)",
    RuntimeImports = "divRemInt64",
    WhenParameterTypes = [typeof(long), typeof(long)]
)]
[assembly: MapMethod(
    typeof(Math),
    nameof(Math.DivRem),
    JsTemplate = "divRemUInt64($0, $1)",
    RuntimeImports = "divRemUInt64",
    WhenParameterTypes = [typeof(ulong), typeof(ulong)]
)]
[assembly: MapMethod(
    typeof(Math),
    nameof(Math.DivRem),
    JsTemplate = "divRemInt64($0, $1)",
    RuntimeImports = "divRemInt64",
    WhenParameterTypes = [typeof(long), typeof(long), typeof(long)]
)]
[assembly: MapMethod(
    typeof(Math),
    nameof(Math.BigMul),
    JsTemplate = "bigMulInt64($0, $1)",
    RuntimeImports = "bigMulInt64",
    WhenParameterTypes = [typeof(long), typeof(long), typeof(long)]
)]
[assembly: MapMethod(
    typeof(Math),
    nameof(Math.BigMul),
    JsTemplate = "bigMulUInt64($0, $1)",
    RuntimeImports = "bigMulUInt64",
    WhenParameterTypes = [typeof(ulong), typeof(ulong), typeof(ulong)]
)]
// The `nint` / `nuint` overloads (DECIDED-2: nint follows every rule of the
// spec) bind the `IntPtr` / `UIntPtr` statics, whose stable type names never
// match the `long` / `ulong` templates above — without these the call falls
// through to the JS renames, which throw on a `bigint`.
[assembly: MapMethod(
    typeof(Math),
    nameof(Math.Abs),
    JsTemplate = "absInt64($0)",
    RuntimeImports = "absInt64",
    WhenParameterTypes = [typeof(IntPtr)]
)]
[assembly: MapMethod(
    typeof(Math),
    nameof(Math.Max),
    JsTemplate = "maxInt64($0, $1)",
    RuntimeImports = "maxInt64",
    WhenParameterTypes = [typeof(IntPtr), typeof(IntPtr)]
)]
[assembly: MapMethod(
    typeof(Math),
    nameof(Math.Max),
    JsTemplate = "maxUInt64($0, $1)",
    RuntimeImports = "maxUInt64",
    WhenParameterTypes = [typeof(UIntPtr), typeof(UIntPtr)]
)]
[assembly: MapMethod(
    typeof(Math),
    nameof(Math.Min),
    JsTemplate = "minInt64($0, $1)",
    RuntimeImports = "minInt64",
    WhenParameterTypes = [typeof(IntPtr), typeof(IntPtr)]
)]
[assembly: MapMethod(
    typeof(Math),
    nameof(Math.Min),
    JsTemplate = "minUInt64($0, $1)",
    RuntimeImports = "minUInt64",
    WhenParameterTypes = [typeof(UIntPtr), typeof(UIntPtr)]
)]
[assembly: MapMethod(
    typeof(Math),
    nameof(Math.Sign),
    JsTemplate = "signInt64($0)",
    RuntimeImports = "signInt64",
    WhenParameterTypes = [typeof(IntPtr)]
)]
[assembly: MapMethod(
    typeof(Math),
    nameof(Math.Clamp),
    JsTemplate = "clampInt64($0, $1, $2)",
    RuntimeImports = "clampInt64",
    WhenParameterTypes = [typeof(IntPtr), typeof(IntPtr), typeof(IntPtr)]
)]
[assembly: MapMethod(
    typeof(Math),
    nameof(Math.Clamp),
    JsTemplate = "clampUInt64($0, $1, $2)",
    RuntimeImports = "clampUInt64",
    WhenParameterTypes = [typeof(UIntPtr), typeof(UIntPtr), typeof(UIntPtr)]
)]
[assembly: MapMethod(
    typeof(Math),
    nameof(Math.DivRem),
    JsTemplate = "divRemInt64($0, $1)",
    RuntimeImports = "divRemInt64",
    WhenParameterTypes = [typeof(IntPtr), typeof(IntPtr)]
)]
[assembly: MapMethod(
    typeof(Math),
    nameof(Math.DivRem),
    JsTemplate = "divRemUInt64($0, $1)",
    RuntimeImports = "divRemUInt64",
    WhenParameterTypes = [typeof(UIntPtr), typeof(UIntPtr)]
)]
[assembly: MapMethod(
    typeof(long),
    nameof(long.Abs),
    JsTemplate = "absInt64($0)",
    RuntimeImports = "absInt64",
    WhenParameterTypes = [typeof(long)]
)]
[assembly: MapMethod(
    typeof(long),
    nameof(long.Max),
    JsTemplate = "maxInt64($0, $1)",
    RuntimeImports = "maxInt64",
    WhenParameterTypes = [typeof(long), typeof(long)]
)]
[assembly: MapMethod(
    typeof(long),
    nameof(long.Min),
    JsTemplate = "minInt64($0, $1)",
    RuntimeImports = "minInt64",
    WhenParameterTypes = [typeof(long), typeof(long)]
)]
[assembly: MapMethod(
    typeof(long),
    nameof(long.Sign),
    JsTemplate = "signInt64($0)",
    RuntimeImports = "signInt64",
    WhenParameterTypes = [typeof(long)]
)]
[assembly: MapMethod(
    typeof(long),
    nameof(long.Clamp),
    JsTemplate = "clampInt64($0, $1, $2)",
    RuntimeImports = "clampInt64",
    WhenParameterTypes = [typeof(long), typeof(long), typeof(long)]
)]
// The `nint` / `nuint` statics (`IntPtr` / `UIntPtr`; spec 012 FR-005, #771, #560) are the
// `long` / `ulong` ones over the same `bigint`: each lowers to the 64-bit helper.
[assembly: MapMethod(
    typeof(IntPtr),
    nameof(IntPtr.Clamp),
    JsTemplate = "clampInt64($0, $1, $2)",
    RuntimeImports = "clampInt64",
    WhenParameterTypes = [typeof(IntPtr), typeof(IntPtr), typeof(IntPtr)]
)]
[assembly: MapMethod(
    typeof(UIntPtr),
    nameof(UIntPtr.Clamp),
    JsTemplate = "clampUInt64($0, $1, $2)",
    RuntimeImports = "clampUInt64",
    WhenParameterTypes = [typeof(UIntPtr), typeof(UIntPtr), typeof(UIntPtr)]
)]
[assembly: MapMethod(
    typeof(IntPtr),
    nameof(IntPtr.Abs),
    JsTemplate = "absInt64($0)",
    RuntimeImports = "absInt64",
    WhenParameterTypes = [typeof(IntPtr)]
)]
[assembly: MapMethod(
    typeof(IntPtr),
    nameof(IntPtr.Max),
    JsTemplate = "maxInt64($0, $1)",
    RuntimeImports = "maxInt64",
    WhenParameterTypes = [typeof(IntPtr), typeof(IntPtr)]
)]
[assembly: MapMethod(
    typeof(IntPtr),
    nameof(IntPtr.Min),
    JsTemplate = "minInt64($0, $1)",
    RuntimeImports = "minInt64",
    WhenParameterTypes = [typeof(IntPtr), typeof(IntPtr)]
)]
[assembly: MapMethod(
    typeof(IntPtr),
    nameof(IntPtr.Sign),
    JsTemplate = "signInt64($0)",
    RuntimeImports = "signInt64",
    WhenParameterTypes = [typeof(IntPtr)]
)]
[assembly: MapMethod(
    typeof(IntPtr),
    nameof(IntPtr.DivRem),
    JsTemplate = "divRemInt64($0, $1)",
    RuntimeImports = "divRemInt64",
    WhenParameterTypes = [typeof(IntPtr), typeof(IntPtr)]
)]
[assembly: MapMethod(
    typeof(UIntPtr),
    nameof(UIntPtr.Max),
    JsTemplate = "maxUInt64($0, $1)",
    RuntimeImports = "maxUInt64",
    WhenParameterTypes = [typeof(UIntPtr), typeof(UIntPtr)]
)]
[assembly: MapMethod(
    typeof(UIntPtr),
    nameof(UIntPtr.Min),
    JsTemplate = "minUInt64($0, $1)",
    RuntimeImports = "minUInt64",
    WhenParameterTypes = [typeof(UIntPtr), typeof(UIntPtr)]
)]
[assembly: MapMethod(
    typeof(UIntPtr),
    nameof(UIntPtr.Sign),
    JsTemplate = "signInt64($0)",
    RuntimeImports = "signInt64",
    WhenParameterTypes = [typeof(UIntPtr)]
)]
[assembly: MapMethod(
    typeof(UIntPtr),
    nameof(UIntPtr.DivRem),
    JsTemplate = "divRemUInt64($0, $1)",
    RuntimeImports = "divRemUInt64",
    WhenParameterTypes = [typeof(UIntPtr), typeof(UIntPtr)]
)]
[assembly: MapMethod(
    typeof(long),
    nameof(long.DivRem),
    JsTemplate = "divRemInt64($0, $1)",
    RuntimeImports = "divRemInt64",
    WhenParameterTypes = [typeof(long), typeof(long)]
)]
[assembly: MapMethod(
    typeof(ulong),
    nameof(ulong.Max),
    JsTemplate = "maxUInt64($0, $1)",
    RuntimeImports = "maxUInt64",
    WhenParameterTypes = [typeof(ulong), typeof(ulong)]
)]
[assembly: MapMethod(
    typeof(ulong),
    nameof(ulong.Min),
    JsTemplate = "minUInt64($0, $1)",
    RuntimeImports = "minUInt64",
    WhenParameterTypes = [typeof(ulong), typeof(ulong)]
)]
[assembly: MapMethod(
    typeof(ulong),
    nameof(ulong.Sign),
    JsTemplate = "signInt64($0)",
    RuntimeImports = "signInt64",
    WhenParameterTypes = [typeof(ulong)]
)]
[assembly: MapMethod(
    typeof(ulong),
    nameof(ulong.Clamp),
    JsTemplate = "clampUInt64($0, $1, $2)",
    RuntimeImports = "clampUInt64",
    WhenParameterTypes = [typeof(ulong), typeof(ulong), typeof(ulong)]
)]
[assembly: MapMethod(
    typeof(ulong),
    nameof(ulong.DivRem),
    JsTemplate = "divRemUInt64($0, $1)",
    RuntimeImports = "divRemUInt64",
    WhenParameterTypes = [typeof(ulong), typeof(ulong)]
)]

// `Math.Abs(int.MinValue)` throws OverflowException on .NET, where JS `Math.abs` returns
// 2147483648 (#695).
[assembly: MapMethod(
    typeof(Math),
    nameof(Math.Abs),
    JsTemplate = "absInt32($0)",
    RuntimeImports = "absInt32",
    WhenParameterTypes = [typeof(int)]
)]

// `Math.Clamp` (#750): JavaScript has no `Math.clamp`. The `long` / `ulong` / `nint` / `nuint`
// overloads are mapped above; `decimal` keeps its `Decimal`, `float` prints its bounds as a
// `float`, and every other overload is a `number`. All throw .NET's `ArgumentException` when
// `min > max`. Keep the unfiltered fallback last: the first declaration whose filter matches
// wins.
[assembly: MapMethod(
    typeof(Math),
    nameof(Math.Clamp),
    JsTemplate = "clampDecimal($0, $1, $2)",
    RuntimeImports = "clampDecimal",
    WhenParameterTypes = [typeof(decimal), typeof(decimal), typeof(decimal)]
)]
[assembly: MapMethod(
    typeof(Math),
    nameof(Math.Clamp),
    JsTemplate = "clampSingle($0, $1, $2)",
    RuntimeImports = "clampSingle",
    WhenParameterTypes = [typeof(float), typeof(float), typeof(float)]
)]
[assembly: MapMethod(
    typeof(Math),
    nameof(Math.Clamp),
    JsTemplate = "clampNumber($0, $1, $2)",
    RuntimeImports = "clampNumber"
)]

// The `INumber<T>.Clamp` statics (`int.Clamp`, `double.Clamp`, ...) lower like `Math.Clamp`;
// `long` / `ulong` are mapped above, and `decimal.Clamp` must not reach decimal.js's own
// `clamp`, which has no `min > max` check.
[assembly: MapMethod(
    typeof(byte),
    nameof(byte.Clamp),
    JsTemplate = "clampNumber($0, $1, $2)",
    RuntimeImports = "clampNumber"
)]
[assembly: MapMethod(
    typeof(sbyte),
    nameof(sbyte.Clamp),
    JsTemplate = "clampNumber($0, $1, $2)",
    RuntimeImports = "clampNumber"
)]
[assembly: MapMethod(
    typeof(short),
    nameof(short.Clamp),
    JsTemplate = "clampNumber($0, $1, $2)",
    RuntimeImports = "clampNumber"
)]
[assembly: MapMethod(
    typeof(ushort),
    nameof(ushort.Clamp),
    JsTemplate = "clampNumber($0, $1, $2)",
    RuntimeImports = "clampNumber"
)]
[assembly: MapMethod(
    typeof(int),
    nameof(int.Clamp),
    JsTemplate = "clampNumber($0, $1, $2)",
    RuntimeImports = "clampNumber"
)]
[assembly: MapMethod(
    typeof(uint),
    nameof(uint.Clamp),
    JsTemplate = "clampNumber($0, $1, $2)",
    RuntimeImports = "clampNumber"
)]
[assembly: MapMethod(
    typeof(float),
    nameof(float.Clamp),
    JsTemplate = "clampSingle($0, $1, $2)",
    RuntimeImports = "clampSingle"
)]
[assembly: MapMethod(
    typeof(double),
    nameof(double.Clamp),
    JsTemplate = "clampNumber($0, $1, $2)",
    RuntimeImports = "clampNumber"
)]
[assembly: MapMethod(
    typeof(decimal),
    nameof(decimal.Clamp),
    JsTemplate = "clampDecimal($0, $1, $2)",
    RuntimeImports = "clampDecimal"
)]

[assembly: MapMethod(typeof(Math), nameof(Math.Floor), JsMethod = "floor")]
[assembly: MapMethod(typeof(Math), nameof(Math.Ceiling), JsMethod = "ceil")]
[assembly: MapMethod(typeof(Math), nameof(Math.Truncate), JsMethod = "trunc")]
[assembly: MapMethod(typeof(Math), nameof(Math.Abs), JsMethod = "abs")]
[assembly: MapMethod(typeof(Math), nameof(Math.Min), JsMethod = "min")]
[assembly: MapMethod(typeof(Math), nameof(Math.Max), JsMethod = "max")]
[assembly: MapMethod(typeof(Math), nameof(Math.Sqrt), JsMethod = "sqrt")]
[assembly: MapMethod(typeof(Math), nameof(Math.Pow), JsMethod = "pow")]
