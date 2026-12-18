import { describe, expect, test } from "bun:test";
import { compareNumber } from "#/system/number-members.ts";

describe("compareNumber", () => {
  test.each([
    [1, 2, -1],
    [2, 2, 0],
    [3, 2, 1],
    [-0, 0, 0],
    [Number.NaN, 1, -1],
    [1, Number.NaN, 1],
    [Number.NaN, Number.NaN, 0],
    [Number.NEGATIVE_INFINITY, Number.MIN_SAFE_INTEGER, -1],
  ])("compares %p with %p as %p", (value, other, expected) => {
    expect(compareNumber(value, other)).toBe(expected);
  });
});
