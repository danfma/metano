/**
 * Deep value-equality and standalone hashing helpers for arbitrary JavaScript values.
 * Mirror the C# .NET semantics: structural equality for compounds, NaN-equals-NaN for
 * floats, custom `equals(other)` / `hashCode()` methods on user types take precedence.
 *
 * The compiler also calls into {@link valueEquals} from synthesized record
 * `equals` methods whenever a constructor parameter has a non-primitive type that
 * exposes a value-equality contract (Decimal, Temporal types, nested records, …).
 * The previous lowering used `===` for every field which silently diverged from C#
 * semantics for value-wrapper types — see #202. It also lowers C# `==` / `!=` over
 * records to {@link valueEquals}, and every C# `GetHashCode()` call to
 * {@link valueHashCode} (#254).
 */
import type { DelegateEquatable } from "./delegate-equality.ts";
import { HashCode } from "./hash-code.ts";
import { hashInt64 } from "./int64-hash.ts";

/**
 * Returns true when `a` and `b` are deeply equal. Comparison rules, in order:
 *
 * 1. Reference identity (`a === b`) wins immediately.
 * 2. `null` and `undefined` are equal to themselves but not to anything else.
 * 3. Different `typeof` → not equal.
 * 4. `NaN` equals `NaN` (unlike the `===` operator).
 * 5. Other primitives use `===`. A function equals another when it declares so: the
 *    `$equals` a bound method or a multicast delegate carries.
 * 6. Objects with a custom `equals(other)` method delegate to it (record classes).
 *    A `Temporal.Duration` (a `TimeSpan`), which has none, compares by its length, or
 *    field by field when it carries calendar units; it never equals a non-duration.
 * 7. `Array`s compare element-wise in order.
 * 8. `Map`s compare by size, then by key→value pairs (order-independent on the keys).
 * 9. `Set`s compare by size, then by membership (order-independent).
 * 10. `Date`s compare by `getTime()`.
 * 11. Plain objects compare structurally on their own enumerable string keys.
 *
 * Cycles in the input graph are NOT detected — pass cyclic structures at your own risk
 * (the same caveat as `JSON.stringify`). For real-world record/value-object data this
 * has not been a problem.
 */
export function equals(a: unknown, b: unknown): boolean {
  if (a === b) return true;
  if (a == null || b == null) return false;
  if (typeof a !== typeof b) return false;

  // NaN equals NaN — needed because NaN === NaN is false in JS but the C# equivalent
  // (double.NaN.Equals(double.NaN)) returns true.
  if (typeof a === "number") {
    return Number.isNaN(a) && Number.isNaN(b as number);
  }

  // Other primitives are settled by the `===` check above; a function equals another
  // only through its `$equals`.
  if (typeof a !== "object") return !!(a as DelegateEquatable).$equals?.(b);

  if (hasBoxBrand(a) || hasBoxBrand(b)) return boxesEqual(a, b);

  // Custom equals contract from record/value classes.
  if ("equals" in a && typeof (a as { equals?: unknown }).equals === "function") {
    return (a as { equals(other: unknown): boolean }).equals(b);
  }

  if (isDuration(a) || isDuration(b)) {
    return isDuration(a) && isDuration(b) && durationsEqual(a, b);
  }

  if (Array.isArray(a)) {
    if (!Array.isArray(b)) return false;
    if (a.length !== b.length) return false;
    for (let i = 0; i < a.length; i++) {
      if (!equals(a[i], b[i])) return false;
    }
    return true;
  }
  if (Array.isArray(b)) return false;

  if (a instanceof Map) {
    if (!(b instanceof Map)) return false;
    if (a.size !== b.size) return false;
    for (const [key, value] of a) {
      if (!b.has(key)) return false;
      if (!equals(value, b.get(key))) return false;
    }
    return true;
  }
  if (b instanceof Map) return false;

  if (a instanceof Set) {
    if (!(b instanceof Set)) return false;
    if (a.size !== b.size) return false;
    for (const value of a) {
      if (!b.has(value)) return false;
    }
    return true;
  }
  if (b instanceof Set) return false;

  if (a instanceof Date) {
    if (!(b instanceof Date)) return false;
    return a.getTime() === b.getTime();
  }
  if (b instanceof Date) return false;

  // Structural compare on enumerable string keys. Symbol-keyed properties are ignored,
  // matching JSON.stringify and the typical "value object" model.
  const aObj = a as Record<string, unknown>;
  const bObj = b as Record<string, unknown>;
  const aKeys = Object.keys(aObj);
  const bKeys = Object.keys(bObj);
  if (aKeys.length !== bKeys.length) return false;
  for (const key of aKeys) {
    if (!Object.hasOwn(bObj, key)) return false;
    if (!equals(aObj[key], bObj[key])) return false;
  }
  return true;
}

/**
 * Computes a deep hash code for an arbitrary value. The result is consistent with
 * `equals(a, b)` — values that compare equal under `equals` produce the same hash.
 *
 * Rules:
 * 1. `null` / `undefined` → 0.
 * 2. Objects with a custom `hashCode()` method delegate to it; a `Boxed` value hashes its
 *    raw value (spec 011 FR-051).
 * 3. A `bigint` answers `hashInt64`, the fold of its two 32-bit words that .NET's
 *    `long` / `ulong` `GetHashCode` computes (FR-046). A `BigInteger` is a `bigint` too
 *    and hashes the same way, which is not .NET's `BigInteger` hash. Every other
 *    primitive goes through `HashCode.combine`.
 * 4. Arrays hash size + each element in order.
 * 5. `Map` and `Set` hash with an order-independent XOR fold so two Maps/Sets with the
 *    same content but different insertion order get the same hash.
 * 6. `Date`s hash their epoch milliseconds.
 * 7. Plain objects hash their enumerable string keys + values, with the keys sorted so
 *    insertion order doesn't affect the result.
 *
 * Cycle handling matches `equals` — undefined behavior on cyclic graphs.
 */
export function hashCode(value: unknown): number {
  if (value == null) return 0;

  if (typeof value === "object") {
    // A box hashes as its raw value, as .NET's boxed enum does
    // (`Color.Green.GetHashCode() == ((object)Color.Green).GetHashCode()`); equality
    // still requires the same type, so boxes of two enums with one value only collide.
    if (hasBoxBrand(value)) {
      return hashCode(value.value);
    }

    if (isDuration(value)) {
      return durationHashCode(value);
    }

    // Custom hashCode contract from record/value classes.
    if ("hashCode" in value && typeof (value as { hashCode?: unknown }).hashCode === "function") {
      return (value as { hashCode(): number }).hashCode();
    }

    if (Array.isArray(value)) {
      const hc = new HashCode();
      hc.add(value.length);
      for (const item of value) hc.add(hashCode(item));
      return hc.toHashCode();
    }

    if (value instanceof Map) {
      // Order-independent: XOR each (key, value) pair hash. XOR is commutative so the
      // result doesn't depend on insertion order, matching how Map equality works.
      let acc = 0;
      for (const [k, v] of value) {
        acc ^= HashCode.combine2(hashCode(k), hashCode(v));
      }
      return acc;
    }

    if (value instanceof Set) {
      let acc = 0;
      for (const item of value) {
        acc ^= hashCode(item);
      }
      return acc;
    }

    if (value instanceof Date) {
      return hashCode(value.getTime());
    }

    // Plain object: hash sorted keys + values for stable insertion-order independence.
    const obj = value as Record<string, unknown>;
    const keys = Object.keys(obj).sort();
    const hc = new HashCode();
    for (const key of keys) {
      hc.add(key);
      hc.add(hashCode(obj[key]));
    }
    return hc.toHashCode();
  }

  // A 64-bit integer (or BigInteger) hashes as .NET's GetHashCode does —
  // the raw 32-bit fold of its two words (FR-046), not the accumulator mix.
  if (typeof value === "bigint") return hashInt64(value);

  // Primitives.
  return HashCode.combine(value);
}

/**
 * Alias the compiler emits inside synthesized record `equals` methods.
 * Same contract as {@link equals}; the rename keeps the call
 * sites readable next to the surrounding `equals(other)` method
 * declaration (a bare `equals(this.x, other.x)` would shadow into a
 * recursive method-call ambiguity for human readers).
 */
export const valueEquals = equals;

/**
 * C#'s static `object.Equals(a, b)`: true when both are null or `a.Equals(b)`, where
 * `Equals` is what the value's type defines. Unlike {@link equals}, it never compares a
 * class instance by structure, since a C# class that does not override `Equals`
 * compares by reference:
 *
 * 1. Reference identity (`a === b`) wins immediately; `null` / `undefined` equal only
 *    themselves.
 * 2. `NaN` equals `NaN`; other primitives use `===`.
 * 3. A `Boxed` value equals only a box of the same type (by `fullName`) with an equal
 *    value, never a raw value (spec 011 FR-051).
 * 3b. Objects with an `equals(other)` method delegate to it (records, user overrides,
 *    `Decimal`, Temporal types).
 * 4. Plain object literals (`[PlainObject]` records, anonymous types) compare by shape
 *    through {@link equals}, as their C# types compare by value.
 * 5. Everything else (class instances, arrays, `Map`s, `Set`s) compares by reference,
 *    as C# arrays, lists, dictionaries and sets do.
 */
export function objectEquals(a: unknown, b: unknown): boolean {
  if (a === b) return true;
  if (a == null || b == null) return false;

  if (typeof a === "number") {
    return typeof b === "number" && Number.isNaN(a) && Number.isNaN(b);
  }

  if (typeof a !== "object") return !!(a as DelegateEquatable).$equals?.(b);

  if (hasBoxBrand(a) || hasBoxBrand(b)) return boxesEqual(a, b);

  if (hasEqualsMethod(a)) return a.equals(b);

  return isPlainObject(a) && isPlainObject(b) && equals(a, b);
}

/**
 * The element structure of a C# tuple, as the compiler emits it for
 * {@link tupleEquals}'s `shape` argument: one entry per positional element, `null`
 * for an element that is not a tuple, a nested `TupleShape` for an element that is
 * itself a tuple (possibly nullable — `null` elements compare equal there). An
 * empty array marks a nested tuple without tuple elements of its own.
 */
export type TupleShape = readonly (TupleShape | null)[];

/**
 * C#'s `ValueTuple.Equals(other)` over the positional arrays C# tuples lower to: same
 * length, and each element pair equal under {@link objectEquals} (C# compares each
 * element with `EqualityComparer<T>.Default`, so a class element compares by reference).
 *
 * At runtime a nested tuple and a C# array are both JS arrays, which `objectEquals`
 * cannot tell apart — so a call whose static tuple type has tuple elements passes the
 * compiler-computed `shape`, and those elements compare element-wise (recursively)
 * instead of by reference. A nullable tuple (or nullable tuple element) is the value
 * or `null` here, so both operands are null-guarded: both `null` equal, one `null`
 * unequal, otherwise element-wise — C#'s `Nullable<T>.Equals` and `object.Equals`
 * answers for nullable tuples.
 */
export function tupleEquals(tuple: unknown, other: unknown, shape?: TupleShape): boolean {
  if (tuple == null || other == null) {
    return tuple == null && other == null;
  }

  if (!Array.isArray(tuple) || !Array.isArray(other) || tuple.length !== other.length) {
    return false;
  }

  return tuple.every((element, index) => {
    const elementShape = shape?.[index];

    return elementShape == null
      ? objectEquals(element, other[index])
      : tupleEquals(element, other[index], elementShape);
  });
}

/** The `Temporal.Duration` members {@link equals} and {@link hashCode} read. */
type Duration = {
  readonly years: number;
  readonly months: number;
  readonly weeks: number;
  readonly days: number;
  readonly hours: number;
  readonly minutes: number;
  readonly seconds: number;
  readonly milliseconds: number;
  readonly microseconds: number;
  readonly nanoseconds: number;
  total(unit: "nanoseconds"): number;
  readonly constructor: { compare(left: Duration, right: Duration): number };
};

/** A `Temporal.Duration` (a C# `TimeSpan`), recognized without loading the polyfill. */
function isDuration(value: unknown): value is Duration {
  return Object.prototype.toString.call(value) === "[object Temporal.Duration]";
}

/**
 * Whether a duration carries calendar units, which Temporal cannot total or compare
 * without a reference date. A `TimeSpan` never does; one read from ISO text (`"P1W"`)
 * can.
 */
function hasCalendarUnits(duration: Duration): boolean {
  return duration.years !== 0 || duration.months !== 0 || duration.weeks !== 0;
}

const DURATION_FIELDS = [
  "years",
  "months",
  "weeks",
  "days",
  "hours",
  "minutes",
  "seconds",
  "milliseconds",
  "microseconds",
  "nanoseconds",
] as const;

/**
 * Two durations are equal when they last as long (`PT5M` equals `PT300S`), as two
 * `TimeSpan`s are; one with calendar units compares field by field instead.
 */
function durationsEqual(a: Duration, b: Duration): boolean {
  if (hasCalendarUnits(a) || hasCalendarUnits(b)) {
    return DURATION_FIELDS.every((field) => a[field] === b[field]);
  }

  return a.constructor.compare(a, b) === 0;
}

/** Hashes the quantity {@link durationsEqual} compares: the length, or the fields. */
function durationHashCode(duration: Duration): number {
  if (hasCalendarUnits(duration)) {
    const hc = new HashCode();

    for (const field of DURATION_FIELDS) hc.add(duration[field]);

    return hc.toHashCode();
  }

  return HashCode.combine(duration.total("nanoseconds"));
}

/** The part of a `Boxed` (spec 011 FR-050) the equality helpers read. */
interface BoxBrand {
  readonly value: unknown;
  readonly type: { readonly fullName: string };
}

/**
 * Whether `value` is a box, by the brand `isBoxed` reads (`$boxed === true` and an object
 * `type`). The check is inline so that value equality imports no `system/reflection` module:
 * a program without a boxing conversion bundles no box code (FR-051).
 */
function hasBoxBrand(value: unknown): value is BoxBrand {
  const candidate = value as { readonly $boxed?: unknown; readonly type?: unknown } | null;

  return (
    candidate?.$boxed === true && typeof candidate.type === "object" && candidate.type !== null
  );
}

/**
 * .NET's `Equals` on two boxes (spec 011 FR-051): both are boxes of the same type, compared by
 * `fullName` rather than descriptor identity, and their raw values are equal. A box never equals
 * a raw value, and the rule is symmetric and transitive.
 */
function boxesEqual(a: unknown, b: unknown): boolean {
  return (
    hasBoxBrand(a) && hasBoxBrand(b) && a.type.fullName === b.type.fullName && a.value === b.value
  );
}

function hasEqualsMethod(value: object): value is { equals(other: unknown): boolean } {
  return "equals" in value && typeof (value as { equals?: unknown }).equals === "function";
}

function isPlainObject(value: unknown): value is Record<string, unknown> {
  if (typeof value !== "object" || value === null) return false;

  const prototype: unknown = Object.getPrototypeOf(value);

  return prototype === Object.prototype || prototype === null;
}

/**
 * Alias the compiler emits for every C# `GetHashCode()` call. Same contract as
 * {@link hashCode}; the distinct name keeps a call site from colliding with a
 * local or a method the user named `hashCode` (records declare one).
 */
export const valueHashCode = hashCode;

/**
 * .NET's `EqualityComparer<T>.Default.Equals` for a value whose static type is open
 * (a type parameter, `object`, an interface, a class): the same reference, or both
 * nullish, is equal; numbers are equal when `===` or both `NaN`; a value with an
 * `equals` method (records, structs, `Decimal`, user overrides) compares through it; a
 * `Temporal.Duration` (a `TimeSpan`) by its length; a `Date` by its time; an array
 * element by element. A C# tuple is an array at run time, so a tuple behind `object` or
 * `T` compares by value as on .NET; a C# array there also compares element-wise, where
 * .NET compares the reference (the run time cannot tell the two apart). Everything else
 * (a class without `Equals`, a `Map`, a `Set`) compares by reference.
 */
export function defaultEquals(a: unknown, b: unknown): boolean {
  if (a === b) return true;
  if (a == null || b == null) return a == null && b == null;

  if (typeof a === "number") return typeof b === "number" && Number.isNaN(a) && Number.isNaN(b);
  if (typeof a !== "object" || typeof b !== "object")
    return !!(a as DelegateEquatable).$equals?.(b);

  if (hasBoxBrand(a) || hasBoxBrand(b)) return boxesEqual(a, b);

  if ("equals" in a && typeof (a as { equals?: unknown }).equals === "function") {
    return (a as { equals(other: unknown): boolean }).equals(b);
  }

  if (isDuration(a) || isDuration(b)) {
    return isDuration(a) && isDuration(b) && durationsEqual(a, b);
  }

  if (a instanceof Date) return b instanceof Date && a.getTime() === b.getTime();

  if (Array.isArray(a) || Array.isArray(b)) {
    return arraysEqualByDefault(a, b);
  }

  return false;
}

/** Two arrays of the same length whose elements are pairwise {@link defaultEquals}. */
function arraysEqualByDefault(a: unknown, b: unknown): boolean {
  if (!Array.isArray(a) || !Array.isArray(b) || a.length !== b.length) {
    return false;
  }

  return a.every((item, index) => defaultEquals(item, b[index]));
}
