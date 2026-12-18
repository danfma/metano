/**
 * Runtime constructors for `System.TimeSpan` (#673). A `TimeSpan` lowers to a
 * `Temporal.Duration` without calendar units (see `durationFromTicks`); these functions
 * build one from the component and unit arguments .NET's constructors and `FromX` factories
 * take, with their range and argument checks. `new Temporal.Duration(0, 5, 0)` would read its
 * arguments as years, months and weeks, which is why a `TimeSpan` never goes through it.
 */

import type { Temporal } from "@js-temporal/polyfill";
import { ArgumentException } from "./exceptions/argument-exception.ts";
import { ArgumentOutOfRangeException } from "./exceptions/argument-out-of-range-exception.ts";
import { OverflowException } from "./exceptions/overflow-exception.ts";
import { roundNumber } from "./math.ts";
import { durationFromTicks, durationTicks } from "./temporal-helpers.ts";

/** An amount of a time unit: a `number` (the `double` and `int` overloads) or a `bigint` (`long`). */
export type TimeSpanAmount = number | bigint;

const TICKS_PER_MICROSECOND = 10n;
const TICKS_PER_MILLISECOND = 10_000n;
const TICKS_PER_SECOND = 10_000_000n;
const TICKS_PER_MINUTE = 600_000_000n;
const TICKS_PER_HOUR = 36_000_000_000n;
const TICKS_PER_DAY = 864_000_000_000n;

/** `TimeSpan.MaxValue.Ticks` and `TimeSpan.MinValue.Ticks`. */
const MAX_TICKS = 9_223_372_036_854_775_807n;
// BigInt("-…"), not a negative literal: bun keeps `-…n` in every bundle (spec 011 FR-043).
const MIN_TICKS = /* @__PURE__ */ BigInt("-9223372036854775808");

/** `TimeSpan.TotalMilliseconds` clamps to `TimeSpan.MaxValue` ticks / 10,000, truncated. */
const MAX_TOTAL_MILLISECONDS = 922_337_203_685_477;

/** The most microseconds the component constructor accepts (`TimeSpan.MaxValue` in microseconds). */
const MAX_MICROSECONDS = 922_337_203_685_477_580n;

const TIME_SPAN_OVERFLOW_MESSAGE = "TimeSpan overflowed because the duration is too long.";

const NOT_A_NUMBER_MESSAGE = "TimeSpan does not accept floating point Not-a-Number values.";

/** `TimeSpan.Zero`. */
export const timeSpanZero: Temporal.Duration = /* @__PURE__ */ durationFromTicks(0n);

/**
 * `new TimeSpan(hours, minutes, seconds)`, `new TimeSpan(days, hours, minutes, seconds)`,
 * the overloads with milliseconds and microseconds, and the factories that combine units
 * (`TimeSpan.FromHours(hours, minutes)`): the duration of the sum of the components, each of
 * which may be negative.
 *
 * @throws ArgumentOutOfRangeException when the sum is beyond `TimeSpan.MaxValue` or
 *   `TimeSpan.MinValue`.
 */
export function timeSpanFromParts(
  days: TimeSpanAmount,
  hours: TimeSpanAmount,
  minutes: TimeSpanAmount,
  seconds: TimeSpanAmount,
  milliseconds: TimeSpanAmount = 0,
  microseconds: TimeSpanAmount = 0,
): Temporal.Duration {
  const totalSeconds =
    BigInt(days) * 86_400n + BigInt(hours) * 3_600n + BigInt(minutes) * 60n + BigInt(seconds);
  const totalMicroseconds =
    (totalSeconds * 1_000n + BigInt(milliseconds)) * 1_000n + BigInt(microseconds);

  if (totalMicroseconds > MAX_MICROSECONDS || totalMicroseconds < -MAX_MICROSECONDS) {
    throw new ArgumentOutOfRangeException(null, undefined, TIME_SPAN_OVERFLOW_MESSAGE);
  }

  return durationFromTicks(totalMicroseconds * TICKS_PER_MICROSECOND);
}

/**
 * `ticksPerUnit` ticks per unit times `amount`. A `bigint` (a `long` overload) is exact and
 * throws `ArgumentOutOfRangeException` past the `TimeSpan` range; a `number` (the `double`
 * overload, or an `int` one) is scaled in floating point and truncated toward zero, as .NET
 * does, and throws `ArgumentException` for NaN and `OverflowException` past the range.
 */
function timeSpanFromUnit(amount: TimeSpanAmount, ticksPerUnit: bigint): Temporal.Duration {
  if (typeof amount === "bigint") {
    const exact = amount * ticksPerUnit;

    if (exact > MAX_TICKS || exact < MIN_TICKS) {
      throw new ArgumentOutOfRangeException(null, undefined, TIME_SPAN_OVERFLOW_MESSAGE);
    }

    return durationFromTicks(exact);
  }

  if (Number.isNaN(amount)) {
    throw new ArgumentException(NOT_A_NUMBER_MESSAGE);
  }

  const scaled = Math.trunc(amount * Number(ticksPerUnit));

  if (!(scaled >= Number(MIN_TICKS) && scaled < Number(MAX_TICKS))) {
    throw new OverflowException(TIME_SPAN_OVERFLOW_MESSAGE);
  }

  return durationFromTicks(BigInt(scaled));
}

/** `TimeSpan.FromDays(value)`. */
export function timeSpanFromDays(days: TimeSpanAmount): Temporal.Duration {
  return timeSpanFromUnit(days, TICKS_PER_DAY);
}

/** `TimeSpan.FromHours(value)`. */
export function timeSpanFromHours(hours: TimeSpanAmount): Temporal.Duration {
  return timeSpanFromUnit(hours, TICKS_PER_HOUR);
}

/** `TimeSpan.FromMinutes(value)`. */
export function timeSpanFromMinutes(minutes: TimeSpanAmount): Temporal.Duration {
  return timeSpanFromUnit(minutes, TICKS_PER_MINUTE);
}

/** `TimeSpan.FromSeconds(value)`. */
export function timeSpanFromSeconds(seconds: TimeSpanAmount): Temporal.Duration {
  return timeSpanFromUnit(seconds, TICKS_PER_SECOND);
}

/** `TimeSpan.FromMilliseconds(value)`. */
export function timeSpanFromMilliseconds(milliseconds: TimeSpanAmount): Temporal.Duration {
  return timeSpanFromUnit(milliseconds, TICKS_PER_MILLISECOND);
}

/** `TimeSpan.FromMicroseconds(value)`. */
export function timeSpanFromMicroseconds(microseconds: TimeSpanAmount): Temporal.Duration {
  return timeSpanFromUnit(microseconds, TICKS_PER_MICROSECOND);
}

/**
 * `TimeSpan.TotalMilliseconds`: the ticks divided by 10,000, clamped to the whole
 * milliseconds of `TimeSpan.MinValue` and `TimeSpan.MaxValue`, as .NET does.
 */
export function timeSpanTotalMilliseconds(value: Temporal.Duration): number {
  const milliseconds = Number(durationTicks(value)) / Number(TICKS_PER_MILLISECOND);

  return Math.min(Math.max(milliseconds, -MAX_TOTAL_MILLISECONDS), MAX_TOTAL_MILLISECONDS);
}

/** Exact Add/Subtract, with the signed 64-bit TimeSpan range check. */
export function addTimeSpan(
  left: Temporal.Duration,
  right: Temporal.Duration,
  subtract = false,
): Temporal.Duration {
  const ticks = durationTicks(left) + (subtract ? -durationTicks(right) : durationTicks(right));

  return arithmeticTimeSpan(ticks);
}

export function negateTimeSpan(value: Temporal.Duration): Temporal.Duration {
  return arithmeticTimeSpan(-durationTicks(value));
}

export function absoluteTimeSpan(value: Temporal.Duration): Temporal.Duration {
  const ticks = durationTicks(value);

  return arithmeticTimeSpan(ticks < 0n ? -ticks : ticks);
}

/** Multiply/Divide round to the nearest even tick, as Math.Round does in .NET. */
export function scaleTimeSpan(
  value: Temporal.Duration,
  factor: number,
  divide = false,
): Temporal.Duration {
  if (Number.isNaN(factor)) {
    throw new ArgumentException(
      "TimeSpan does not accept floating point Not-a-Number values.",
      divide ? "divisor" : "factor",
    );
  }

  const ticks = Number(durationTicks(value));
  const scaled = roundNumber(divide ? ticks / factor : ticks * factor);

  if (!Number.isFinite(scaled) || scaled < Number(MIN_TICKS) || scaled > Number(MAX_TICKS)) {
    throw new OverflowException(TIME_SPAN_OVERFLOW_MESSAGE);
  }

  // The rounded double representation of MaxValue is 2^63; .NET returns MaxValue here.
  return durationFromTicks(scaled === Number(MAX_TICKS) ? MAX_TICKS : BigInt(scaled));
}

/** `double * TimeSpan`: {@link scaleTimeSpan} with the operands in C#'s evaluation order. */
export function multiplyByTimeSpan(factor: number, value: Temporal.Duration): Temporal.Duration {
  return scaleTimeSpan(value, factor);
}

export function timeSpanRatio(left: Temporal.Duration, right: Temporal.Duration): number {
  return Number(durationTicks(left)) / Number(durationTicks(right));
}

function arithmeticTimeSpan(ticks: bigint): Temporal.Duration {
  if (ticks < MIN_TICKS || ticks > MAX_TICKS) {
    throw new OverflowException(TIME_SPAN_OVERFLOW_MESSAGE);
  }

  return durationFromTicks(ticks);
}
