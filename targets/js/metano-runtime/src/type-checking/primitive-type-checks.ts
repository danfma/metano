/**
 * Specialized runtime type checks for C# numeric and string types.
 * Used by Metano-generated overload dispatchers to differentiate
 * types that map to the same JS primitive (e.g., int vs double → both number).
 */
import type { Decimal } from "../system/decimal.ts";
import type { UUID } from "../system/uuid.ts";
import { INT64_MAX, INT64_MIN, UINT64_MAX } from "../system/int64-limits.ts";

// ─── String types ───────────────────────────────────────

/** C# `char` → single-character string */
export function isChar(value: unknown): value is string {
  return typeof value === "string" && value.length === 1;
}

/** C# `string` */
export function isString(value: unknown): value is string {
  return typeof value === "string";
}

// ─── Integer types ──────────────────────────────────────

/** C# `byte` (0..255) */
export function isByte(value: unknown): value is number {
  return typeof value === "number" && Number.isInteger(value) && value >= 0 && value <= 255;
}

/** C# `sbyte` (-128..127) */
export function isSByte(value: unknown): value is number {
  return typeof value === "number" && Number.isInteger(value) && value >= -128 && value <= 127;
}

/** C# `short` / `Int16` (-32768..32767) */
export function isInt16(value: unknown): value is number {
  return typeof value === "number" && Number.isInteger(value) && value >= -32768 && value <= 32767;
}

/** C# `ushort` / `UInt16` (0..65535) */
export function isUInt16(value: unknown): value is number {
  return typeof value === "number" && Number.isInteger(value) && value >= 0 && value <= 65535;
}

/** C# `int` / `Int32` (-2147483648..2147483647) */
export function isInt32(value: unknown): value is number {
  return (
    typeof value === "number" &&
    Number.isInteger(value) &&
    value >= -2147483648 &&
    value <= 2147483647
  );
}

/** C# `uint` / `UInt32` (0..4294967295) */
export function isUInt32(value: unknown): value is number {
  return typeof value === "number" && Number.isInteger(value) && value >= 0 && value <= 4294967295;
}

// ─── 64-bit integer checks (bigint) ──────────────────────

/**
 * C# `long` / `Int64`, a `bigint`: the whole `long` range, so values beyond
 * 2^53 keep every digit (spec 012 FR-048).
 */
export function isInt64(value: unknown): value is bigint {
  return typeof value === "bigint" && value >= INT64_MIN && value <= INT64_MAX;
}

/** C# `ulong` / `UInt64`, a `bigint`: the whole `ulong` range (spec 012 FR-048). */
export function isUInt64(value: unknown): value is bigint {
  return typeof value === "bigint" && value >= 0n && value <= UINT64_MAX;
}

// ─── Floating-point types ───────────────────────────────

/** C# `float` / `Single` */
export function isFloat32(value: unknown): value is number {
  return typeof value === "number";
}

/** C# `double` / `Double` */
export function isFloat64(value: unknown): value is number {
  return typeof value === "number";
}

// ─── Other primitive types ──────────────────────────────

/** C# `bool` */
export function isBool(value: unknown): value is boolean {
  return typeof value === "boolean";
}

/** C# `BigInteger` */
export function isBigInt(value: unknown): value is bigint {
  return typeof value === "bigint";
}

// ─── Guid ───────────────────────────────────────────────

/** C# `Guid`: a `UUID`, which is a string at run time (the brand is a compile-time fact). */
export function isGuid(value: unknown): value is UUID {
  return typeof value === "string";
}

// ─── Decimal ────────────────────────────────────────────

/**
 * C# `decimal`: a decimal.js value, recognized by its `Symbol.toStringTag` so decimal.js is
 * never imported (an `instanceof` would also miss a value of another decimal.js clone).
 */
export function isDecimal(value: unknown): value is Decimal {
  return Object.prototype.toString.call(value) === "[object Decimal]";
}
