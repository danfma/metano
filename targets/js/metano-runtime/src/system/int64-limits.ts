/**
 * The bounds of C#'s 64-bit integers, which the compiler maps to `bigint`. A leaf module,
 * with no import, so the checks that only compare a value against a bound (the type
 * checks, parsing, conversions) do not load the overflow exceptions or the arithmetic of
 * `int64.ts`, which re-exports these constants.
 */

/** `long.MinValue`. */
// BigInt("-…"), not a negative literal: bun keeps `-…n` in every bundle (spec 011 FR-043).
export const INT64_MIN = /* @__PURE__ */ BigInt("-9223372036854775808");

/** `long.MaxValue`. */
export const INT64_MAX = 9223372036854775807n;

/** `ulong.MaxValue`. */
export const UINT64_MAX = 18446744073709551615n;
