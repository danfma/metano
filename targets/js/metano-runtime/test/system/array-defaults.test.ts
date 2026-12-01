import { describe, expect, test } from "bun:test";
import { arrayWithDefaults } from "#/system/array-defaults.ts";
import { NotSupportedException } from "#/system/exceptions/index.ts";
import { Int32Type, StringType, UnknownType } from "#/system/reflection/index.ts";
import type { RuntimeType } from "#/system/reflection/runtime-type.ts";

describe("arrayWithDefaults", () => {
  test("fills primitive and reference defaults", () => {
    expect(arrayWithDefaults<number>(3, Int32Type)).toEqual([0, 0, 0]);
    expect(arrayWithDefaults<string>(2, StringType)).toEqual([null, null]);
    expect(arrayWithDefaults(0, UnknownType)).toEqual([]);
    expect(() => arrayWithDefaults(1, UnknownType)).toThrow(NotSupportedException);
  });

  test("evaluates shareable defaults once", () => {
    let calls = 0;

    const type: RuntimeType<number> = {
      ...Int32Type,
      default: () => ++calls,
    };

    expect(arrayWithDefaults(3, type)).toEqual([1, 1, 1]);
    expect(calls).toBe(1);
  });

  test("gives mutable tuple defaults independent slots", () => {
    const type: RuntimeType<number[]> = {
      kind: "tuple",
      name: "Tuple",
      fullName: "Tuple",
      namespace: "",
      test: (value: unknown): value is number[] => Array.isArray(value),
      elements: [Int32Type],
      default: () => [0],
    };

    const values = arrayWithDefaults(2, type);
    values[0][0] = 7;

    expect(values[1][0]).toBe(0);
  });
});
