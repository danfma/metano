import type { Temporal } from "@js-temporal/polyfill";
import { ArgumentOutOfRangeException } from "./exceptions/argument-out-of-range-exception.ts";
import { durationFromTicks, durationTicks, plainDateTimeTicks } from "./temporal-helpers.ts";

type CalendarValue = Temporal.PlainDate | Temporal.PlainDateTime | Temporal.ZonedDateTime;
type DateTimeValue = Temporal.PlainDateTime | Temporal.ZonedDateTime;
type CalendarUnit = "days" | "months" | "years";

const TICKS_PER_DAY = 864_000_000_000n;
const TICKS_PER_HOUR = 36_000_000_000n;
const MAX_DATE_TIME_TICKS = 3_155_378_975_999_999_999n;
const UNIX_EPOCH_TICKS = 621_355_968_000_000_000n;
const MAX_INT64 = 9_223_372_036_854_775_807n;
// BigInt("-…"), not a negative literal: bun keeps `-…n` in every bundle (spec 011 FR-043).
const MIN_INT64 = /* @__PURE__ */ BigInt("-9223372036854775808");
const NANOSECONDS_PER_MINUTE = 60_000_000_000;
const DATE_ARITHMETIC_MESSAGE =
  "The added or subtracted value results in an un-representable DateTime.";

/** Calendar arithmetic clamps month ends as .NET does, but never admits year 0 or 10000. */
export function addCalendarUnits<T extends CalendarValue>(
  value: T,
  amount: number,
  unit: CalendarUnit,
): T {
  const limit = unit === "months" ? 120_000 : unit === "years" ? 10_000 : 3_652_058;

  if (!Number.isInteger(amount) || Math.abs(amount) > limit) {
    throw new ArgumentOutOfRangeException(unit === "months" ? "months" : "value");
  }

  try {
    const result = atFixedOffset(value).add({ [unit]: amount }) as T;

    assertDateRange(result);

    return result;
  } catch (error) {
    if (error instanceof RangeError) {
      throw new ArgumentOutOfRangeException("value", undefined, DATE_ARITHMETIC_MESSAGE);
    }

    throw error;
  }
}

/** DateTime.AddUnits truncates the integral and fractional parts separately, in 100 ns ticks. */
export function addDateTimeUnits<T extends DateTimeValue>(
  value: T,
  amount: number,
  ticksPerUnit: number,
): T {
  if (Number.isNaN(amount)) {
    return value;
  }

  const maxUnits = Number(MAX_DATE_TIME_TICKS / BigInt(ticksPerUnit));

  if (!Number.isFinite(amount) || Math.abs(amount) > maxUnits) {
    throw new ArgumentOutOfRangeException("value");
  }

  const integral = Math.trunc(amount);
  const ticks =
    BigInt(integral) * BigInt(ticksPerUnit) +
    BigInt(Math.trunc((amount - integral) * ticksPerUnit));

  return addDateTimeTicks(value, ticks);
}

/** Exact tick arithmetic without constructing an intermediate Temporal.Duration. */
export function addDateTimeTicks<T extends DateTimeValue>(value: T, ticks: bigint): T {
  try {
    const result = atFixedOffset(value).add({
      // Hours are elapsed time even on a zone that kept its name across DST. Splitting
      // before conversion keeps every tick exact beyond Number's integer precision.
      hours: Number(ticks / TICKS_PER_HOUR),
      nanoseconds: Number(ticks % TICKS_PER_HOUR) * 100,
    }) as T;

    assertDateRange(result);

    return result;
  } catch (error) {
    if (error instanceof RangeError) {
      throw new ArgumentOutOfRangeException("value", undefined, DATE_ARITHMETIC_MESSAGE);
    }

    throw error;
  }
}

/**
 * `TimeOnly - TimeOnly`: the time elapsed from `right` forward to `left`, wrapping past
 * midnight, so the result is never negative.
 */
export function subtractTimeOnly(
  left: Temporal.PlainTime,
  right: Temporal.PlainTime,
): Temporal.Duration {
  // .NET subtracts whole ticks, so each operand drops its sub-tick part first.
  const ticks = timeOfDayTicks(left) - timeOfDayTicks(right);

  return durationFromTicks((ticks + TICKS_PER_DAY) % TICKS_PER_DAY);
}

/** TimeOnly.Add(TimeSpan): discard whole days before wrapping the clock. */
export function addTimeOnly(
  value: Temporal.PlainTime,
  span: Temporal.Duration,
): Temporal.PlainTime {
  return value.add({ nanoseconds: Number(durationTicks(span) % TICKS_PER_DAY) * 100 });
}

/** TimeOnly's double overloads multiply then truncate (unlike DateTime.AddUnits). */
export function addTimeOnlyUnits(
  value: Temporal.PlainTime,
  amount: number,
  ticksPerUnit: number,
): Temporal.PlainTime {
  const scaled = amount * ticksPerUnit;
  // .NET 10 floating-point to Int64 conversion saturates, and maps NaN to zero.
  const ticks = toSaturatedInt64(scaled);

  return value.add({ nanoseconds: Number(ticks % TICKS_PER_DAY) * 100 });
}

/**
 * A `DateTimeOffset` keeps its offset through arithmetic. A value that reached the program
 * through interop with a named zone would change offset across DST, so it continues at its
 * current offset.
 */
function atFixedOffset<T extends CalendarValue>(value: T): T {
  if (!("timeZoneId" in value) || keepsItsTimeZone(value)) {
    return value;
  }

  return value.withTimeZone(value.offset) as T;
}

/**
 * A value already in its offset zone has nowhere to move. `UTC` never changes offset and
 * keeps its identifier. An offset with seconds (local mean time, before standard time) has
 * no offset zone to move to.
 */
function keepsItsTimeZone(value: Temporal.ZonedDateTime): boolean {
  if (value.timeZoneId === value.offset || value.timeZoneId === "UTC") {
    return true;
  }

  return value.offsetNanoseconds % NANOSECONDS_PER_MINUTE !== 0;
}

function timeOfDayTicks(value: Temporal.PlainTime): bigint {
  return durationTicks(value.since("00:00"));
}

function toSaturatedInt64(value: number): bigint {
  if (Number.isNaN(value)) {
    return 0n;
  }

  if (!Number.isFinite(value)) {
    return value > 0 ? MAX_INT64 : MIN_INT64;
  }

  const truncated = BigInt(Math.trunc(value));

  return truncated > MAX_INT64 ? MAX_INT64 : truncated < MIN_INT64 ? MIN_INT64 : truncated;
}

function assertDateRange(value: CalendarValue): void {
  if (value.year < 1 || value.year > 9999) {
    throw new ArgumentOutOfRangeException("value", undefined, DATE_ARITHMETIC_MESSAGE);
  }

  if ("epochNanoseconds" in value) {
    const utcTicks = value.epochNanoseconds / 100n + UNIX_EPOCH_TICKS;

    if (utcTicks < 0n || utcTicks > MAX_DATE_TIME_TICKS) {
      throw new ArgumentOutOfRangeException("value", undefined, DATE_ARITHMETIC_MESSAGE);
    }
  }
}

/**
 * `DateTimeOffset ==`: the same instant, whatever the offset, where `ZonedDateTime.equals`
 * also compares the zone. Two absent (`null`) values are equal, as lifted `==` is in C#.
 */
export function dateTimeOffsetEquals(
  left: Temporal.ZonedDateTime | null | undefined,
  right: Temporal.ZonedDateTime | null | undefined,
): boolean {
  if (left == null || right == null) {
    return left == null && right == null;
  }

  return left.epochNanoseconds === right.epochNanoseconds;
}

/** Subtract(DateTime/DateTimeOffset): the latter compares instants, not wall clocks. */
export function dateTimeDifference(left: DateTimeValue, right: DateTimeValue): bigint {
  return "epochNanoseconds" in left && "epochNanoseconds" in right
    ? (left.epochNanoseconds - right.epochNanoseconds) / 100n
    : plainDateTimeTicks(left as Temporal.PlainDateTime) -
        plainDateTimeTicks(right as Temporal.PlainDateTime);
}
