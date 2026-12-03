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
} from "#/system/temporal-arithmetic.ts";
import { durationFromTicks, durationTicks } from "#/system/temporal-helpers.ts";
import { addTimeSpan, negateTimeSpan, scaleTimeSpan, timeSpanRatio } from "#/system/time-span.ts";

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
});
