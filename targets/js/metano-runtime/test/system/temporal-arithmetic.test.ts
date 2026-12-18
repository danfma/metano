import { describe, expect, test } from "bun:test";
import { Temporal } from "@js-temporal/polyfill";
import { ArgumentOutOfRangeException, OverflowException } from "#/system/exceptions/index.ts";
import {
  addCalendarUnits,
  addDateTimeTicks,
  addDateTimeUnits,
  addTimeOnly,
  addTimeOnlyUnits,
  dateTimeDifference,
  dateTimeOffsetEquals,
  subtractTimeOnly,
} from "#/system/temporal-arithmetic.ts";
import { durationFromTicks, durationTicks } from "#/system/temporal-helpers.ts";
import {
  addTimeSpan,
  multiplyByTimeSpan,
  negateTimeSpan,
  scaleTimeSpan,
  timeSpanRatio,
} from "#/system/time-span.ts";

describe("Temporal BCL arithmetic", () => {
  test("fractional additions enforce the measured .NET 10 day and hour limits", () => {
    const origin = Temporal.PlainDateTime.from("0001-01-01T00:00");
    expect(addDateTimeUnits(origin, 3652058, 864_000_000_000).toString()).toBe("9999-12-31T00:00:00");
    expect(() => addDateTimeUnits(origin, 3652058.5, 864_000_000_000)).toThrow(ArgumentOutOfRangeException);
    expect(() => addDateTimeUnits(origin, 87649415.5, 36_000_000_000)).toThrow(ArgumentOutOfRangeException);
    expect(() => addDateTimeUnits(origin, 3652059, 864_000_000_000)).toThrow(ArgumentOutOfRangeException);
  });

  test("offset tick arithmetic is elapsed time across both DST transitions", () => {
    for (const iso of ["2024-03-09T12:00-05:00[America/New_York]", "2024-11-02T12:00-04:00[America/New_York]"]) {
      const origin = Temporal.ZonedDateTime.from(iso);
      const result = addDateTimeTicks(origin, 864_000_000_001n);
      expect(result.epochNanoseconds - origin.epochNanoseconds).toBe(86_400_000_000_100n);
    }
  });

  test("instant subtraction accepts Temporal objects from another polyfill copy", () => {
    const left = { epochNanoseconds: 200n } as Temporal.ZonedDateTime;
    const right = { epochNanoseconds: 100n } as Temporal.ZonedDateTime;
    expect(dateTimeDifference(left, right)).toBe(1n);
  });

  test("UTC range validation uses shape rather than a polyfill constructor", () => {
    const foreign = {
      year: 2024,
      epochNanoseconds: -62_135_596_800_000_000_100n,
      add() { return this; },
    } as unknown as Temporal.ZonedDateTime;
    expect(() => addDateTimeTicks(foreign, 0n)).toThrow(ArgumentOutOfRangeException);
  });

  test("calendar additions clamp leap days and month ends", () => {
    expect(addCalendarUnits(Temporal.PlainDate.from("2024-01-31"), 1, "months").toString()).toBe("2024-02-29");
    expect(addCalendarUnits(Temporal.PlainDate.from("2024-02-29"), -1, "years").toString()).toBe("2023-02-28");
  });

  test("calendar additions reject year zero and ten thousand", () => {
    expect(() => addCalendarUnits(Temporal.PlainDate.from("0001-01-01"), -1, "days")).toThrow(ArgumentOutOfRangeException);
    expect(() => addCalendarUnits(Temporal.PlainDate.from("9999-12-31"), 1, "days")).toThrow(ArgumentOutOfRangeException);
  });

  test("date-time additions retain a single tick and truncate fractional units", () => {
    const origin = Temporal.PlainDateTime.from("2024-01-01T00:00");
    expect(addDateTimeTicks(origin, 1n).nanosecond).toBe(100);
    expect(addDateTimeUnits(origin, 0.15, 10).nanosecond).toBe(100);
    expect(addDateTimeUnits(origin, Number.NaN, 10).equals(origin)).toBe(true);
    expect(() => addDateTimeUnits(origin, Number.POSITIVE_INFINITY, 10)).toThrow(
      ArgumentOutOfRangeException,
    );
  });

  test("time-only additions wrap negative and multi-day durations", () => {
    const origin = Temporal.PlainTime.from("00:30");
    expect(addTimeOnlyUnits(origin, -1, 36_000_000_000).toString()).toBe("23:30:00");
    expect(addTimeOnly(origin, durationFromTicks(864_000_000_001n)).nanosecond).toBe(100);
  });

  test("offset subtraction compares instants", () => {
    const left = Temporal.ZonedDateTime.from("2024-03-01T01:00+02:00[+02:00]");
    const right = Temporal.ZonedDateTime.from("2024-02-29T23:00+00:00[+00:00]");
    expect(dateTimeDifference(left, right)).toBe(0n);
  });

  test("TimeSpan addition preserves ticks beyond double precision", () => {
    const left = durationFromTicks(9_007_199_254_740_993n);
    const right = durationFromTicks(9_007_199_254_740_992n);
    expect(durationTicks(addTimeSpan(left, right, true))).toBe(1n);
  });

  test("TimeSpan scaling uses nearest-even rounding", () => {
    expect(durationTicks(scaleTimeSpan(durationFromTicks(15n), 0.5))).toBe(8n);
    expect(durationTicks(scaleTimeSpan(durationFromTicks(13n), 0.5))).toBe(6n);
    expect(timeSpanRatio(durationFromTicks(3n), durationFromTicks(2n))).toBe(1.5);
  });

  test("TimeSpan arithmetic detects signed range overflow", () => {
    expect(() => negateTimeSpan(durationFromTicks(BigInt("-9223372036854775808")))).toThrow(OverflowException);
    expect(() => addTimeSpan(durationFromTicks(9_223_372_036_854_775_807n), durationFromTicks(1n))).toThrow(OverflowException);
  });

  test("named-zone arithmetic keeps the offset across DST, as DateTimeOffset does", () => {
    const origin = Temporal.ZonedDateTime.from("2024-03-09T12:00-05:00[America/New_York]");

    const nextDay = addDateTimeTicks(origin, 864_000_000_000n);
    const nextMonth = addCalendarUnits(origin, 1, "months");

    expect(nextDay.toString()).toBe("2024-03-10T12:00:00-05:00[-05:00]");
    expect(nextMonth.toString()).toBe("2024-04-09T12:00:00-05:00[-05:00]");
  });

  test("UTC and offset zones keep their identifier", () => {
    const utc = Temporal.ZonedDateTime.from("2024-03-09T12:00+00:00[UTC]");
    const offset = Temporal.ZonedDateTime.from("2024-03-09T12:00+05:30[+05:30]");

    expect(addDateTimeTicks(utc, 1n).timeZoneId).toBe("UTC");
    expect(addCalendarUnits(offset, 1, "days").timeZoneId).toBe("+05:30");
  });

  test("a sub-minute offset cannot be fixed and keeps its named zone", () => {
    const beforeStandardTime = Temporal.ZonedDateTime.from("1800-01-01T00:00[America/New_York]");

    const result = addDateTimeTicks(beforeStandardTime, 1n);

    expect(result.timeZoneId).toBe("America/New_York");
  });

  test("offset equality compares instants and treats two absent values as equal", () => {
    const left = Temporal.ZonedDateTime.from("2024-03-01T01:00+02:00[+02:00]");
    const right = Temporal.ZonedDateTime.from("2024-02-29T23:00+00:00[UTC]");

    expect(dateTimeOffsetEquals(left, right)).toBe(true);
    expect(dateTimeOffsetEquals(left, right.add({ nanoseconds: 100 }))).toBe(false);
    expect(dateTimeOffsetEquals(null, null)).toBe(true);
    expect(dateTimeOffsetEquals(left, null)).toBe(false);
    expect(dateTimeOffsetEquals(null, right)).toBe(false);
    expect(dateTimeOffsetEquals(undefined, null)).toBe(true);
    expect(dateTimeOffsetEquals(left, undefined)).toBe(false);
  });

  test("time-only subtraction wraps forward past midnight, to a single tick", () => {
    const early = Temporal.PlainTime.from("01:00");
    const late = Temporal.PlainTime.from("23:00");

    expect(durationTicks(subtractTimeOnly(early, late))).toBe(72_000_000_000n);
    expect(durationTicks(subtractTimeOnly(late, early))).toBe(792_000_000_000n);
    expect(durationTicks(subtractTimeOnly(early, early))).toBe(0n);
    expect(durationTicks(subtractTimeOnly(early.add({ nanoseconds: 100 }), early))).toBe(1n);

    // Sub-tick parts are dropped before subtracting, as .NET holds whole ticks.
    const subTick = early.add({ nanoseconds: 99 });

    expect(durationTicks(subtractTimeOnly(subTick, early.add({ nanoseconds: 100 })))).toBe(
      863_999_999_999n,
    );
  });

  test("a leading factor multiplies a TimeSpan", () => {
    expect(durationTicks(multiplyByTimeSpan(1.5, durationFromTicks(10n)))).toBe(15n);
  });
});
