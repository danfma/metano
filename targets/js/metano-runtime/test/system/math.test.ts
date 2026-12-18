import { describe, expect, test } from "bun:test";
import {
  ArgumentException,
  ArgumentOutOfRangeException,
  OverflowException,
} from "#/system/exceptions/index.ts";

import {
  absInt32,
  clampDecimal,
  clampNumber,
  clampSingle,
  type DecimalRoundable,
  MidpointRounding,
  roundDecimal,
  roundNumber,
} from "#/system/math.ts";

/**
 * Expected values were produced by `Math.Round(value, digits, mode)` on .NET 10. The
 * helper was also compared bit for bit against .NET on ~300k random and midpoint inputs
 * (every mode, digits 0–3 and 15) while it was written. Re-verify against a harness
 * pinned to `net10.0`: .NET 11 changed `Math.Round` to round the exact binary value, so a
 * probe that runs on .NET 11 (as `dotnet run file.cs` can) reports different results.
 */
const dotnetRoundCases: [number, number, MidpointRounding, number][] = [
  [0.5, 0, MidpointRounding.ToEven, 0],
  [0.5, 0, MidpointRounding.AwayFromZero, 1],
  [0.5, 0, MidpointRounding.ToZero, 0],
  [0.5, 0, MidpointRounding.ToNegativeInfinity, 0],
  [0.5, 0, MidpointRounding.ToPositiveInfinity, 1],
  [1.5, 0, MidpointRounding.ToEven, 2],
  [1.5, 0, MidpointRounding.AwayFromZero, 2],
  [1.5, 0, MidpointRounding.ToZero, 1],
  [1.5, 0, MidpointRounding.ToNegativeInfinity, 1],
  [1.5, 0, MidpointRounding.ToPositiveInfinity, 2],
  [2.5, 0, MidpointRounding.ToEven, 2],
  [2.5, 0, MidpointRounding.AwayFromZero, 3],
  [2.5, 0, MidpointRounding.ToZero, 2],
  [2.5, 0, MidpointRounding.ToNegativeInfinity, 2],
  [2.5, 0, MidpointRounding.ToPositiveInfinity, 3],
  [-0.5, 0, MidpointRounding.ToEven, -0],
  [-0.5, 0, MidpointRounding.AwayFromZero, -1],
  [-0.5, 0, MidpointRounding.ToZero, -0],
  [-0.5, 0, MidpointRounding.ToNegativeInfinity, -1],
  [-0.5, 0, MidpointRounding.ToPositiveInfinity, -0],
  [-2.5, 0, MidpointRounding.ToEven, -2],
  [-2.5, 0, MidpointRounding.AwayFromZero, -3],
  [-2.5, 0, MidpointRounding.ToZero, -2],
  [-2.5, 0, MidpointRounding.ToNegativeInfinity, -3],
  [-2.5, 0, MidpointRounding.ToPositiveInfinity, -2],
  [-0.4, 0, MidpointRounding.ToEven, -0],
  [-0.4, 0, MidpointRounding.AwayFromZero, -0],
  [-0.4, 0, MidpointRounding.ToZero, -0],
  [-0.4, 0, MidpointRounding.ToNegativeInfinity, -1],
  [-0.4, 0, MidpointRounding.ToPositiveInfinity, -0],
  [2.675, 2, MidpointRounding.ToEven, 2.68],
  [2.675, 2, MidpointRounding.AwayFromZero, 2.68],
  [2.675, 2, MidpointRounding.ToZero, 2.67],
  [2.675, 2, MidpointRounding.ToNegativeInfinity, 2.67],
  [2.675, 2, MidpointRounding.ToPositiveInfinity, 2.68],
  [1.005, 2, MidpointRounding.ToEven, 1],
  [1.005, 2, MidpointRounding.AwayFromZero, 1],
  [1.005, 2, MidpointRounding.ToZero, 1],
  [1.005, 2, MidpointRounding.ToNegativeInfinity, 1],
  [1.005, 2, MidpointRounding.ToPositiveInfinity, 1.01],
  [2.345, 2, MidpointRounding.ToEven, 2.35],
  [2.345, 2, MidpointRounding.AwayFromZero, 2.35],
  [2.345, 2, MidpointRounding.ToZero, 2.34],
  [2.345, 2, MidpointRounding.ToNegativeInfinity, 2.34],
  [2.345, 2, MidpointRounding.ToPositiveInfinity, 2.35],
  [1234.5678, 2, MidpointRounding.ToEven, 1234.57],
  [1234.5678, 2, MidpointRounding.AwayFromZero, 1234.57],
  [1234.5678, 2, MidpointRounding.ToZero, 1234.56],
  [1234.5678, 2, MidpointRounding.ToNegativeInfinity, 1234.56],
  [1234.5678, 2, MidpointRounding.ToPositiveInfinity, 1234.57],
  [0.49999999999999994, 0, MidpointRounding.ToEven, 0],
  [0.49999999999999994, 0, MidpointRounding.AwayFromZero, 0],
  [0.49999999999999994, 0, MidpointRounding.ToZero, 0],
  [0.49999999999999994, 0, MidpointRounding.ToNegativeInfinity, 0],
  [0.49999999999999994, 0, MidpointRounding.ToPositiveInfinity, 1],
  [4503599627370495.5, 0, MidpointRounding.ToEven, 4503599627370496],
  [4503599627370495.5, 0, MidpointRounding.AwayFromZero, 4503599627370496],
  [4503599627370495.5, 0, MidpointRounding.ToZero, 4503599627370495],
  [4503599627370495.5, 0, MidpointRounding.ToNegativeInfinity, 4503599627370495],
  [4503599627370495.5, 0, MidpointRounding.ToPositiveInfinity, 4503599627370496],
];

describe("roundNumber", () => {
  test.each(
    dotnetRoundCases,
  )("Math.Round(%p, %p, mode %p) is %p", (value, digits, mode, expected) => {
    expect(Object.is(roundNumber(value, digits, mode), expected)).toBe(true);
  });

  test("defaults to zero digits and banker's rounding, like Math.Round(x)", () => {
    expect(roundNumber(0.5)).toBe(0);
    expect(roundNumber(1.5)).toBe(2);
    expect(roundNumber(2.5)).toBe(2);
    expect(roundNumber(-2.5)).toBe(-2);
    expect(roundNumber(3.5)).toBe(4);
  });

  test("rounds to digits with the default mode, like Math.Round(x, digits)", () => {
    expect(roundNumber(2.675, 2)).toBe(2.68);
    expect(roundNumber(0.125, 2)).toBe(0.12);
    expect(roundNumber(0.375, 2)).toBe(0.38);
  });

  test("keeps the sign of a zero result", () => {
    expect(Object.is(roundNumber(-0.4), -0)).toBe(true);
    expect(Object.is(roundNumber(-0.004, 2), -0)).toBe(true);
    expect(Object.is(roundNumber(0.4), 0)).toBe(true);
  });

  test("returns NaN, infinities and magnitudes of 1e16 or more unchanged", () => {
    expect(roundNumber(Number.NaN)).toBeNaN();
    expect(roundNumber(Infinity, 2)).toBe(Infinity);
    expect(roundNumber(-Infinity)).toBe(-Infinity);
    expect(roundNumber(1e16 + 2, 3)).toBe(1e16 + 2);
  });

  test("rejects digit counts and modes that .NET rejects", () => {
    const digitsMessage =
      "Rounding digits must be between 0 and 15, inclusive. (Parameter 'digits')";

    expect(() => roundNumber(1, -1)).toThrow(ArgumentOutOfRangeException);
    expect(() => roundNumber(1, 16)).toThrow(ArgumentOutOfRangeException);
    expect(() => roundNumber(1, 16)).toThrow(digitsMessage);
    expect(() => roundNumber(1, 1.5)).toThrow(ArgumentOutOfRangeException);
    expect(() => roundNumber(1, 0, 5 as MidpointRounding)).toThrow(ArgumentException);

    expect(() => roundNumber(1, 0, 5 as MidpointRounding)).toThrow(
      "The value '5' is not valid for this usage of the type MidpointRounding. (Parameter 'mode')",
    );
  });
});

/**
 * Records the `toDecimalPlaces` call so the tests pin the decimal.js rounding constant
 * each mode selects without the runtime depending on decimal.js.
 */
interface RecordingDecimal extends DecimalRoundable<RecordingDecimal> {
  readonly calls: [number, number][];
}

function createRecordingDecimal(): RecordingDecimal {
  const recording: RecordingDecimal = {
    calls: [],
    toDecimalPlaces(decimalPlaces, rounding) {
      recording.calls.push([decimalPlaces, rounding]);

      return recording;
    },
  };

  return recording;
}

describe("roundDecimal", () => {
  const roundingFor = (digits?: number, mode?: MidpointRounding) =>
    roundDecimal(createRecordingDecimal(), digits, mode).calls;

  test("defaults to zero digits and ROUND_HALF_EVEN, like Math.Round(decimal)", () => {
    expect(roundingFor()).toEqual([[0, 6]]);
    expect(roundingFor(2)).toEqual([[2, 6]]);
  });

  test("maps each MidpointRounding mode to its decimal.js constant", () => {
    expect(roundingFor(1, MidpointRounding.ToEven)).toEqual([[1, 6]]);
    expect(roundingFor(1, MidpointRounding.AwayFromZero)).toEqual([[1, 4]]);
    expect(roundingFor(1, MidpointRounding.ToZero)).toEqual([[1, 1]]);
    expect(roundingFor(1, MidpointRounding.ToNegativeInfinity)).toEqual([[1, 3]]);
    expect(roundingFor(1, MidpointRounding.ToPositiveInfinity)).toEqual([[1, 2]]);
  });

  test("rejects digit counts and modes that .NET rejects", () => {
    expect(() => roundingFor(29)).toThrow(ArgumentOutOfRangeException);

    expect(() => roundingFor(29)).toThrow(
      "Decimal can only round to between 0 and 28 digits of precision. (Parameter 'decimals')",
    );

    expect(() => roundingFor(0, -1 as MidpointRounding)).toThrow(ArgumentException);
  });
});

describe("MidpointRounding modes", () => {
  test("every mode is accepted and the next value is not (the mode count in math.ts)", () => {
    const modes = Object.values(MidpointRounding);

    expect([...modes].sort((a, b) => a - b)).toEqual(modes.map((_, index) => index));

    for (const mode of modes) {
      expect(() => roundNumber(1.5, 0, mode)).not.toThrow();
    }

    expect(() => roundNumber(1.5, 0, modes.length as MidpointRounding)).toThrow(ArgumentException);
  });
});

describe("absInt32", () => {
  test.each([
    [-5, 5],
    [5, 5],
    [0, 0],
    [2147483647, 2147483647],
    [-2147483647, 2147483647],
  ])("Math.Abs(%p) is %p", (value, expected) => {
    expect(absInt32(value)).toBe(expected);
  });

  test("throws .NET's OverflowException for int.MinValue", () => {
    expect(() => absInt32(-2147483648)).toThrow(
      new OverflowException("Negating the minimum value of a twos complement number is invalid."),
    );
  });
});

describe("clampNumber", () => {
  test("keeps a value in range and clamps either side", () => {
    expect(clampNumber(5, 0, 10)).toBe(5);
    expect(clampNumber(-5, 0, 10)).toBe(0);
    expect(clampNumber(15, 0, 10)).toBe(10);
    expect(clampNumber(1.5, 0, 1)).toBe(1);
  });

  test("a NaN value stays NaN", () => {
    expect(clampNumber(Number.NaN, 0, 1)).toBeNaN();
  });

  test("throws .NET's ArgumentException when min is greater than max", () => {
    expect(() => clampNumber(1, 5, 2)).toThrow(ArgumentException);
    expect(() => clampNumber(1, 5, 2)).toThrow("'5' cannot be greater than 2.");
  });
});

describe("clampDecimal", () => {
  test("clamps a Decimal and keeps its kind", async () => {
    const { Decimal } = await import("#/system/decimal.ts");
    const clamped = clampDecimal(new Decimal("1.5"), new Decimal("0"), new Decimal("1"));

    expect(clamped).toBeInstanceOf(Decimal);
    expect(clamped.toString()).toBe("1");
    expect(clampDecimal(new Decimal("0.25"), new Decimal("0"), new Decimal("1")).toString()).toBe(
      "0.25",
    );
  });

  test("throws .NET's ArgumentException when min is greater than max", async () => {
    const { Decimal } = await import("#/system/decimal.ts");

    expect(() => clampDecimal(new Decimal("1"), new Decimal("5"), new Decimal("2"))).toThrow(
      "'5' cannot be greater than 2.",
    );
  });
});

describe("clampSingle", () => {
  test("clamps like clampNumber", () => {
    expect(clampSingle(5, 0, 10)).toBe(5);
    expect(clampSingle(-5, 0, 10)).toBe(0);
    expect(clampSingle(15, 0, 10)).toBe(10);
    expect(clampSingle(Number.NaN, 0, 1)).toBeNaN();
  });

  test("prints the bounds as .NET prints a float", () => {
    expect(() => clampSingle(0, Math.fround(0.1), Math.fround(0.01))).toThrow(
      "'0.1' cannot be greater than 0.01.",
    );
  });

  test("prints a large bound in exponent notation", () => {
    expect(() => clampSingle(0, 1e10, 1)).toThrow("'1E+10' cannot be greater than 1.");
  });

  test("does not throw when the bounds are the same float", () => {
    expect(clampSingle(1, 0.1 + 0.2, 0.3)).toBe(Math.fround(0.3));
  });

  test("returns the float a bound holds, not the number that carries it", () => {
    expect(clampSingle(0, 16_777_217, 16_777_216)).toBe(16_777_216);
    expect(clampSingle(0.2, 0.30000000000000004, 0.3)).toBe(Math.fround(0.3));
  });
});

describe("clamp messages", () => {
  test("format the bounds as .NET does", async () => {
    const { Decimal } = await import("#/system/decimal.ts");

    expect(() => clampDecimal(new Decimal(0), new Decimal("0.0000001"), new Decimal("0.00000001"))).toThrow(
      "'0.0000001' cannot be greater than 0.00000001.",
    );
    expect(() => clampNumber(0, 1.5, 0.5)).toThrow("'1.5' cannot be greater than 0.5.");
  });
});
