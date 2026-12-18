import { describe, expect, test } from "bun:test";
import {
  dateTimeOffset,
  dateTimeOffsetFromDateTime,
  dateTimeOffsetUnixMilliseconds,
  dateTimeOffsetUnixSeconds,
  dateTimeOffsetUtcOffset,
} from "#/system/date-time-offset.ts";
import { ArgumentException, ArgumentOutOfRangeException } from "#/system/exceptions/index.ts";
import { durationTicks, plainDateTime } from "#/system/temporal-helpers.ts";
import { timeSpanFromParts } from "#/system/time-span.ts";

const thirtySeconds = timeSpanFromParts(0, 0, 0, 30);
const nineMinutes = timeSpanFromParts(0, 0, 9, 0);

describe("dateTimeOffset", () => {
  test("keeps the clock time at the offset", () => {
    const value = dateTimeOffset(2024, 1, 2, 3, 4, 5, 678, timeSpanFromParts(0, 5, 30, 0));

    expect(value.toString()).toBe("2024-01-02T03:04:05.678+05:30[+05:30]");
    expect(value.epochMilliseconds).toBe(Date.UTC(2024, 0, 1, 21, 34, 5, 678));
  });

  test("rejects an offset that is not a whole number of minutes", () => {
    expect(() => dateTimeOffset(2024, 1, 2, 3, 4, 5, 0, thirtySeconds)).toThrow(ArgumentException);
  });

  test("rejects an offset beyond fourteen hours", () => {
    expect(() => dateTimeOffset(2024, 1, 2, 3, 4, 5, 0, timeSpanFromParts(0, 14, 1, 0))).toThrow(
      ArgumentOutOfRangeException,
    );
  });

  test("builds from a DateTime and an offset", () => {
    const clock = plainDateTime(2024, 1, 2, 3, 4, 5);

    expect(dateTimeOffsetFromDateTime(clock, nineMinutes).toString()).toBe(
      "2024-01-02T03:04:05+00:09[+00:09]",
    );
  });
});

describe("DateTimeOffset reads", () => {
  const zero = timeSpanFromParts(0, 0, 0, 0);
  const beforeEpoch = dateTimeOffset(1969, 12, 31, 23, 59, 59, 500, zero);

  test("floors the Unix time before 1970", () => {
    expect(dateTimeOffsetUnixSeconds(beforeEpoch)).toBe(BigInt(-1));
    expect(dateTimeOffsetUnixMilliseconds(beforeEpoch)).toBe(BigInt(-500));
  });

  test("floors a fraction of a millisecond before 1970", () => {
    const oneTickBeforeEpoch = beforeEpoch.add({ microseconds: 499_999, nanoseconds: 900 });

    expect(dateTimeOffsetUnixMilliseconds(oneTickBeforeEpoch)).toBe(BigInt(-1));
  });

  test("answers a negative offset as a TimeSpan with signed components", () => {
    const west = dateTimeOffset(2024, 1, 2, 3, 4, 5, 0, timeSpanFromParts(0, 0, -90, 0));
    const offset = dateTimeOffsetUtcOffset(west);

    expect(offset.hours).toBe(-1);
    expect(offset.minutes).toBe(-30);
    expect(durationTicks(offset)).toBe(BigInt(-54_000_000_000));
  });
});
