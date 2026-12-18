import { describe, expect, test } from "bun:test";
import {
  parseFloat32,
  tryParseBoolean,
  tryParseFloat32,
  tryParseFloat64,
  tryParseInt32,
} from "#/system/number-parsing.ts";

describe("tryParseInt32", () => {
  test("parses a signed integer surrounded by whitespace", () => {
    expect(tryParseInt32(" -42\t")).toEqual([true, -42]);
    expect(tryParseInt32("+7")).toEqual([true, 7]);
  });

  test("accepts the Int32 bounds", () => {
    expect(tryParseInt32("2147483647")).toEqual([true, 2147483647]);
    expect(tryParseInt32("-2147483648")).toEqual([true, -2147483648]);
  });

  test("rejects values out of range", () => {
    expect(tryParseInt32("2147483648")).toEqual([false, 0]);
  });

  test("rejects fractions, separators, empty and null text", () => {
    expect(tryParseInt32("1.5")).toEqual([false, 0]);
    expect(tryParseInt32("1,000")).toEqual([false, 0]);
    expect(tryParseInt32("")).toEqual([false, 0]);
    expect(tryParseInt32(null)).toEqual([false, 0]);
  });

  test("parses negative zero as zero", () => {
    expect(Object.is(tryParseInt32("-0")[1], 0)).toBe(true);
  });
});

describe("tryParseFloat64", () => {
  test("parses decimals, exponents and thousands separators", () => {
    expect(tryParseFloat64("3.25")).toEqual([true, 3.25]);
    expect(tryParseFloat64("-1e3")).toEqual([true, -1000]);
    expect(tryParseFloat64("1,234.5")).toEqual([true, 1234.5]);
    expect(tryParseFloat64(".5")).toEqual([true, 0.5]);
  });

  test("parses the special values in any letter case", () => {
    expect(tryParseFloat64("NaN")[1]).toBeNaN();
    expect(tryParseFloat64("-infinity")).toEqual([true, Number.NEGATIVE_INFINITY]);
    expect(tryParseFloat64("∞")).toEqual([true, Number.POSITIVE_INFINITY]);
  });

  test("overflows to infinity", () => {
    expect(tryParseFloat64("1e400")).toEqual([true, Number.POSITIVE_INFINITY]);
  });

  test("ignores trailing NUL characters", () => {
    expect(tryParseFloat64("2.5\0")).toEqual([true, 2.5]);
  });

  test("rejects object property names", () => {
    expect(tryParseFloat64("constructor")).toEqual([false, 0]);
    expect(tryParseFloat64("__proto__")).toEqual([false, 0]);
  });

  test("rejects malformed text", () => {
    expect(tryParseFloat64("abc")).toEqual([false, 0]);
    expect(tryParseFloat64("1.2.3")).toEqual([false, 0]);
    expect(tryParseFloat64("0x10")).toEqual([false, 0]);
    expect(tryParseFloat64(" ")).toEqual([false, 0]);
  });
});

/** `float.Parse` / `float.TryParse` on .NET 10 return the single nearest the text. */
describe("parseFloat32", () => {
  test("rounds to single precision", () => {
    expect(parseFloat32("0.1")).toBe(0.10000000149011612);
    expect(tryParseFloat32("16777217")).toEqual([true, 16777216]);
    expect(tryParseFloat32("1e39")).toEqual([true, Infinity]);
    expect(tryParseFloat32("x")).toEqual([false, 0]);
  });

  // Each text is nearest to a `double` exactly halfway between two singles, so
  // rounding through that `double` would round twice.
  const overflowTie = (1n << 128n) - (1n << 103n);

  test.each([
    ["1.00000005960464477539062500000001", 1.0000001192092896],
    ["1.000000059604644775390625", 1],
    ["1.00000005960464477539062499999999", 1],
    ["1.00000017881393432617187499999999", 1.0000001192092896],
    ["-1.00000005960464477539062500000001", -1.0000001192092896],
    ["100000005960464477539062500000001e-32", 1.0000001192092896],
    ["1,000.000030517578125000000001", 1000.00006103515625],
    [String(overflowTie - 1n), 3.4028234663852886e38],
    [String(overflowTie), Infinity],
  ])("rounds %s to single precision once", (text, expected) => {
    expect(parseFloat32(text)).toBe(expected);
    expect(tryParseFloat32(text)).toEqual([true, expected]);
  });
});

describe("tryParseBoolean", () => {
  test("parses true and false in any letter case", () => {
    expect(tryParseBoolean(" TRUE ")).toEqual([true, true]);
    expect(tryParseBoolean("False")).toEqual([true, false]);
  });

  test("rejects anything else", () => {
    expect(tryParseBoolean("yes")).toEqual([false, false]);
    expect(tryParseBoolean(null)).toEqual([false, false]);
  });
});
