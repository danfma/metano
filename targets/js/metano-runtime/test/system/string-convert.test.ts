import { describe, expect, test } from "bun:test";
import { FormatException, OverflowException } from "#/system/exceptions/index.ts";
import {
  convertStringToBoolean,
  convertStringToByte,
  convertStringToDouble,
  convertStringToInt16,
  convertStringToInt32,
  convertStringToSByte,
  convertStringToSingle,
  convertStringToUInt16,
  convertStringToUInt32,
} from "#/system/string-convert.ts";

describe("Convert from a string", () => {
  test.each([
    ["SByte", convertStringToSByte],
    ["Byte", convertStringToByte],
    ["Int16", convertStringToInt16],
    ["UInt16", convertStringToUInt16],
    ["Int32", convertStringToInt32],
    ["UInt32", convertStringToUInt32],
    ["Single", convertStringToSingle],
    ["Double", convertStringToDouble],
  ])("converts null to 0 for %s", (_, convert) => {
    expect(convert(null)).toBe(0);
  });

  test("converts null to false for Boolean", () => {
    expect(convertStringToBoolean(null)).toBe(false);
  });

  test.each([
    ["Int32", convertStringToInt32, " 12 ", 12],
    ["Single", convertStringToSingle, "0.1", Math.fround(0.1)],
    ["Double", convertStringToDouble, "1.5", 1.5],
    ["Boolean", convertStringToBoolean, " FALSE ", false],
  ])("parses text as %s.Parse does", (_, convert, text, expected) => {
    expect(convert(text)).toBe(expected);
  });

  test.each([
    ["Int32", convertStringToInt32, ""],
    ["Double", convertStringToDouble, "abc"],
    ["Boolean", convertStringToBoolean, "1"],
  ])("throws FormatException for text outside the %s grammar", (_, convert, text) => {
    expect(() => convert(text)).toThrow(FormatException);
  });

  test.each([
    ["SByte", convertStringToSByte, "128"],
    ["Byte", convertStringToByte, "256"],
    ["UInt16", convertStringToUInt16, "-1"],
    ["Int32", convertStringToInt32, "2147483648"],
  ])("throws OverflowException outside the %s range", (_, convert, text) => {
    expect(() => convert(text)).toThrow(OverflowException);
  });
});
