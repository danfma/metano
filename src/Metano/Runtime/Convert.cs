// Declarative BCL → JavaScript mappings for `System.Convert` into and out of `long`
// and `ulong` (spec 012 FR-039), which are `bigint` values.
//
// Unlike a cast, `Convert` rounds a fraction half to even, always checks the range
// and reports .NET's per-type message (`Value was either too large or too small for an
// Int32.`). Each source type has its own overload, so each declaration names it:
// `double` / `float`, `decimal`, `string` (with an optional base), `object`, `bool`,
// `char`, the narrower integers (a negative one checks against `ulong`) and the two
// 64-bit types themselves. `ToDouble` / `ToSingle` convert as the implicit conversions
// do; `ToDecimal(long)` has no declaration here (a template cannot import decimal.js): the
// core lowers it as the cast (#515).

using Metano.Annotations;

[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToInt64),
    JsTemplate = "convertDoubleToInt64($0)",
    RuntimeImports = "convertDoubleToInt64",
    WhenParameterTypes = [typeof(double)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToInt64),
    JsTemplate = "convertDoubleToInt64($0)",
    RuntimeImports = "convertDoubleToInt64",
    WhenParameterTypes = [typeof(float)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToInt64),
    JsTemplate = "convertDecimalToInt64($0)",
    RuntimeImports = "convertDecimalToInt64",
    WhenParameterTypes = [typeof(decimal)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToInt64),
    JsTemplate = "convertStringToInt64($0)",
    RuntimeImports = "convertStringToInt64",
    WhenParameterTypes = [typeof(string)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToInt64),
    JsTemplate = "convertStringToInt64($0)",
    RuntimeImports = "convertStringToInt64",
    WhenParameterTypes = [typeof(string), typeof(IFormatProvider)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToInt64),
    JsTemplate = "convertStringToInt64($0, $1)",
    RuntimeImports = "convertStringToInt64",
    WhenParameterTypes = [typeof(string), typeof(int)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToInt64),
    JsTemplate = "convertObjectToInt64($0)",
    RuntimeImports = "convertObjectToInt64",
    WhenParameterTypes = [typeof(object)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToInt64),
    JsTemplate = "convertObjectToInt64($0)",
    RuntimeImports = "convertObjectToInt64",
    WhenParameterTypes = [typeof(object), typeof(IFormatProvider)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToInt64),
    JsTemplate = "($0 ? 1n : 0n)",
    WhenParameterTypes = [typeof(bool)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToInt64),
    JsTemplate = "BigInt($0.charCodeAt(0))",
    WhenParameterTypes = [typeof(char)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToInt64),
    JsTemplate = "BigInt($0)",
    WhenParameterTypes = [typeof(byte)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToInt64),
    JsTemplate = "BigInt($0)",
    WhenParameterTypes = [typeof(ushort)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToInt64),
    JsTemplate = "BigInt($0)",
    WhenParameterTypes = [typeof(uint)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToInt64),
    JsTemplate = "BigInt($0)",
    WhenParameterTypes = [typeof(sbyte)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToInt64),
    JsTemplate = "BigInt($0)",
    WhenParameterTypes = [typeof(short)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToInt64),
    JsTemplate = "BigInt($0)",
    WhenParameterTypes = [typeof(int)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToInt64),
    JsTemplate = "$0",
    WhenParameterTypes = [typeof(long)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToInt64),
    JsTemplate = "convertNarrow($0, \"Int64\")",
    RuntimeImports = "convertNarrow",
    WhenParameterTypes = [typeof(ulong)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToUInt64),
    JsTemplate = "convertDoubleToUInt64($0)",
    RuntimeImports = "convertDoubleToUInt64",
    WhenParameterTypes = [typeof(double)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToUInt64),
    JsTemplate = "convertDoubleToUInt64($0)",
    RuntimeImports = "convertDoubleToUInt64",
    WhenParameterTypes = [typeof(float)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToUInt64),
    JsTemplate = "convertDecimalToUInt64($0)",
    RuntimeImports = "convertDecimalToUInt64",
    WhenParameterTypes = [typeof(decimal)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToUInt64),
    JsTemplate = "convertStringToUInt64($0)",
    RuntimeImports = "convertStringToUInt64",
    WhenParameterTypes = [typeof(string)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToUInt64),
    JsTemplate = "convertStringToUInt64($0)",
    RuntimeImports = "convertStringToUInt64",
    WhenParameterTypes = [typeof(string), typeof(IFormatProvider)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToUInt64),
    JsTemplate = "convertStringToUInt64($0, $1)",
    RuntimeImports = "convertStringToUInt64",
    WhenParameterTypes = [typeof(string), typeof(int)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToUInt64),
    JsTemplate = "convertObjectToUInt64($0)",
    RuntimeImports = "convertObjectToUInt64",
    WhenParameterTypes = [typeof(object)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToUInt64),
    JsTemplate = "convertObjectToUInt64($0)",
    RuntimeImports = "convertObjectToUInt64",
    WhenParameterTypes = [typeof(object), typeof(IFormatProvider)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToUInt64),
    JsTemplate = "($0 ? 1n : 0n)",
    WhenParameterTypes = [typeof(bool)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToUInt64),
    JsTemplate = "BigInt($0.charCodeAt(0))",
    WhenParameterTypes = [typeof(char)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToUInt64),
    JsTemplate = "BigInt($0)",
    WhenParameterTypes = [typeof(byte)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToUInt64),
    JsTemplate = "BigInt($0)",
    WhenParameterTypes = [typeof(ushort)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToUInt64),
    JsTemplate = "BigInt($0)",
    WhenParameterTypes = [typeof(uint)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToUInt64),
    JsTemplate = "convertNarrow(BigInt($0), \"UInt64\")",
    RuntimeImports = "convertNarrow",
    WhenParameterTypes = [typeof(sbyte)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToUInt64),
    JsTemplate = "convertNarrow(BigInt($0), \"UInt64\")",
    RuntimeImports = "convertNarrow",
    WhenParameterTypes = [typeof(short)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToUInt64),
    JsTemplate = "convertNarrow(BigInt($0), \"UInt64\")",
    RuntimeImports = "convertNarrow",
    WhenParameterTypes = [typeof(int)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToUInt64),
    JsTemplate = "convertNarrow($0, \"UInt64\")",
    RuntimeImports = "convertNarrow",
    WhenParameterTypes = [typeof(long)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToUInt64),
    JsTemplate = "$0",
    WhenParameterTypes = [typeof(ulong)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToSByte),
    JsTemplate = "Number(convertNarrow($0, \"SByte\"))",
    RuntimeImports = "convertNarrow",
    WhenParameterTypes = [typeof(long)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToSByte),
    JsTemplate = "Number(convertNarrow($0, \"SByte\"))",
    RuntimeImports = "convertNarrow",
    WhenParameterTypes = [typeof(ulong)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToByte),
    JsTemplate = "Number(convertNarrow($0, \"Byte\"))",
    RuntimeImports = "convertNarrow",
    WhenParameterTypes = [typeof(long)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToByte),
    JsTemplate = "Number(convertNarrow($0, \"Byte\"))",
    RuntimeImports = "convertNarrow",
    WhenParameterTypes = [typeof(ulong)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToInt16),
    JsTemplate = "Number(convertNarrow($0, \"Int16\"))",
    RuntimeImports = "convertNarrow",
    WhenParameterTypes = [typeof(long)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToInt16),
    JsTemplate = "Number(convertNarrow($0, \"Int16\"))",
    RuntimeImports = "convertNarrow",
    WhenParameterTypes = [typeof(ulong)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToUInt16),
    JsTemplate = "Number(convertNarrow($0, \"UInt16\"))",
    RuntimeImports = "convertNarrow",
    WhenParameterTypes = [typeof(long)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToUInt16),
    JsTemplate = "Number(convertNarrow($0, \"UInt16\"))",
    RuntimeImports = "convertNarrow",
    WhenParameterTypes = [typeof(ulong)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToInt32),
    JsTemplate = "Number(convertNarrow($0, \"Int32\"))",
    RuntimeImports = "convertNarrow",
    WhenParameterTypes = [typeof(long)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToInt32),
    JsTemplate = "Number(convertNarrow($0, \"Int32\"))",
    RuntimeImports = "convertNarrow",
    WhenParameterTypes = [typeof(ulong)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToUInt32),
    JsTemplate = "Number(convertNarrow($0, \"UInt32\"))",
    RuntimeImports = "convertNarrow",
    WhenParameterTypes = [typeof(long)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToUInt32),
    JsTemplate = "Number(convertNarrow($0, \"UInt32\"))",
    RuntimeImports = "convertNarrow",
    WhenParameterTypes = [typeof(ulong)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToChar),
    JsTemplate = "String.fromCharCode(Number(convertNarrow($0, \"Char\")))",
    RuntimeImports = "convertNarrow",
    WhenParameterTypes = [typeof(long)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToDouble),
    JsTemplate = "Number($0)",
    WhenParameterTypes = [typeof(long)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToSingle),
    JsTemplate = "int64ToSingle($0)",
    RuntimeImports = "int64ToSingle",
    WhenParameterTypes = [typeof(long)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToBoolean),
    JsTemplate = "($0 !== 0n)",
    WhenParameterTypes = [typeof(long)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToChar),
    JsTemplate = "String.fromCharCode(Number(convertNarrow($0, \"Char\")))",
    RuntimeImports = "convertNarrow",
    WhenParameterTypes = [typeof(ulong)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToDouble),
    JsTemplate = "Number($0)",
    WhenParameterTypes = [typeof(ulong)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToSingle),
    JsTemplate = "int64ToSingle($0)",
    RuntimeImports = "int64ToSingle",
    WhenParameterTypes = [typeof(ulong)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToBoolean),
    JsTemplate = "($0 !== 0n)",
    WhenParameterTypes = [typeof(ulong)]
)]

// ─── ToDouble from the numbers that are `number` or `Decimal` (#686) ─────────────────
// `bool` is 0 or 1.
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToDouble),
    JsTemplate = "$0",
    WhenParameterTypes = [typeof(int)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToDouble),
    JsTemplate = "$0",
    WhenParameterTypes = [typeof(uint)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToDouble),
    JsTemplate = "$0",
    WhenParameterTypes = [typeof(short)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToDouble),
    JsTemplate = "$0",
    WhenParameterTypes = [typeof(ushort)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToDouble),
    JsTemplate = "$0",
    WhenParameterTypes = [typeof(byte)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToDouble),
    JsTemplate = "$0",
    WhenParameterTypes = [typeof(sbyte)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToDouble),
    JsTemplate = "$0",
    WhenParameterTypes = [typeof(double)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToDouble),
    JsTemplate = "$0",
    WhenParameterTypes = [typeof(float)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToDouble),
    JsTemplate = "($0 ? 1 : 0)",
    WhenParameterTypes = [typeof(bool)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToDouble),
    JsTemplate = "$0.toNumber()",
    WhenParameterTypes = [typeof(decimal)]
)]

// ─── From a string (#686) ────────────────────────────────────────────────────────────
// Each parses as the target type's `Parse` does, with its exceptions, except that `null`
// converts to `0` (`false` for `ToBoolean`). The `IFormatProvider` argument is dropped: the
// runtime parses in the invariant culture.
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToSByte),
    JsTemplate = "convertStringToSByte($0)",
    RuntimeImports = "convertStringToSByte",
    WhenParameterTypes = [typeof(string)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToSByte),
    JsTemplate = "convertStringToSByte($0)",
    RuntimeImports = "convertStringToSByte",
    WhenParameterTypes = [typeof(string), typeof(IFormatProvider)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToByte),
    JsTemplate = "convertStringToByte($0)",
    RuntimeImports = "convertStringToByte",
    WhenParameterTypes = [typeof(string)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToByte),
    JsTemplate = "convertStringToByte($0)",
    RuntimeImports = "convertStringToByte",
    WhenParameterTypes = [typeof(string), typeof(IFormatProvider)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToInt16),
    JsTemplate = "convertStringToInt16($0)",
    RuntimeImports = "convertStringToInt16",
    WhenParameterTypes = [typeof(string)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToInt16),
    JsTemplate = "convertStringToInt16($0)",
    RuntimeImports = "convertStringToInt16",
    WhenParameterTypes = [typeof(string), typeof(IFormatProvider)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToUInt16),
    JsTemplate = "convertStringToUInt16($0)",
    RuntimeImports = "convertStringToUInt16",
    WhenParameterTypes = [typeof(string)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToUInt16),
    JsTemplate = "convertStringToUInt16($0)",
    RuntimeImports = "convertStringToUInt16",
    WhenParameterTypes = [typeof(string), typeof(IFormatProvider)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToInt32),
    JsTemplate = "convertStringToInt32($0)",
    RuntimeImports = "convertStringToInt32",
    WhenParameterTypes = [typeof(string)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToInt32),
    JsTemplate = "convertStringToInt32($0)",
    RuntimeImports = "convertStringToInt32",
    WhenParameterTypes = [typeof(string), typeof(IFormatProvider)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToUInt32),
    JsTemplate = "convertStringToUInt32($0)",
    RuntimeImports = "convertStringToUInt32",
    WhenParameterTypes = [typeof(string)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToUInt32),
    JsTemplate = "convertStringToUInt32($0)",
    RuntimeImports = "convertStringToUInt32",
    WhenParameterTypes = [typeof(string), typeof(IFormatProvider)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToSingle),
    JsTemplate = "convertStringToSingle($0)",
    RuntimeImports = "convertStringToSingle",
    WhenParameterTypes = [typeof(string)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToSingle),
    JsTemplate = "convertStringToSingle($0)",
    RuntimeImports = "convertStringToSingle",
    WhenParameterTypes = [typeof(string), typeof(IFormatProvider)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToDouble),
    JsTemplate = "convertStringToDouble($0)",
    RuntimeImports = "convertStringToDouble",
    WhenParameterTypes = [typeof(string)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToDouble),
    JsTemplate = "convertStringToDouble($0)",
    RuntimeImports = "convertStringToDouble",
    WhenParameterTypes = [typeof(string), typeof(IFormatProvider)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToBoolean),
    JsTemplate = "convertStringToBoolean($0)",
    RuntimeImports = "convertStringToBoolean",
    WhenParameterTypes = [typeof(string)]
)]
[assembly: MapMethod(
    typeof(Convert),
    nameof(Convert.ToBoolean),
    JsTemplate = "convertStringToBoolean($0)",
    RuntimeImports = "convertStringToBoolean",
    WhenParameterTypes = [typeof(string), typeof(IFormatProvider)]
)]
