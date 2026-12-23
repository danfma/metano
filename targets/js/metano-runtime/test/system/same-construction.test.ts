import { describe, expect, test } from "bun:test";
import { iReadOnlyListType, listType } from "#/system/collections/descriptors.ts";
import { nullableType } from "#/system/reflection/nullable-type.ts";
import { DecimalDefaultType } from "#/system/reflection/decimal-type-defaults.ts";
import { DecimalType, Int32Type, StringType } from "#/system/reflection/primitive-types.ts";
import type { ClassType } from "#/system/reflection/runtime-type.ts";
import { isSameConstruction } from "#/system/same-construction.ts";
import { specialize } from "#/system/reflection/specialize.ts";
import { tupleType } from "#/system/reflection/tuple-type.ts";
import { UnknownType } from "#/system/reflection/well-known-types.ts";

class Inner {}

class Other {}

const inner: ClassType<Inner> = {
  kind: "class",
  name: "Inner`1",
  fullName: "App.Outer`1+Inner`1",
  namespace: "App",
  ctor: Inner,
  interfaces: [],
  typeParameters: ["T", "U"],
  containerArity: 1,
  isAbstract: false,
  isValueType: false,
  test: (value: unknown): value is Inner => value instanceof Inner,
};

const other: ClassType<Other> = { ...inner, ctor: Other };

describe("isSameConstruction (#915)", () => {
  test("matches an unresolved argument against any closed one", () => {
    const unresolved = specialize(inner, [UnknownType, Int32Type]);
    const closed = specialize(inner, [StringType, Int32Type]);

    expect(isSameConstruction(closed, unresolved)).toBe(true);
  });

  test("tells constructions apart by their resolved arguments", () => {
    const unresolved = specialize(inner, [UnknownType, Int32Type]);
    const closed = specialize(inner, [StringType, StringType]);

    expect(isSameConstruction(closed, unresolved)).toBe(false);
  });

  test("tells constructions of different classes apart", () => {
    const actual = specialize(other, [Int32Type, Int32Type]);
    const expected = specialize(inner, [Int32Type, Int32Type]);

    expect(isSameConstruction(actual, expected)).toBe(false);
  });

  test("does not take an open descriptor for a specialization", () => {
    expect(isSameConstruction(inner, specialize(inner, [UnknownType, Int32Type]))).toBe(false);
  });

  test("compares a class's own arguments exactly", () => {
    const unresolved = specialize(inner, [Int32Type, UnknownType]);
    const closed = specialize(inner, [Int32Type, StringType]);

    expect(isSameConstruction(closed, unresolved)).toBe(false);
  });

  test("reaches an unresolved container argument through nullable and tuple types", () => {
    const unresolved = specialize(inner, [UnknownType, StringType]);
    const closed = specialize(inner, [Int32Type, StringType]);

    expect(isSameConstruction(nullableType(unresolved), nullableType(closed))).toBe(true);

    expect(
      isSameConstruction(tupleType([unresolved, Int32Type]), tupleType([closed, Int32Type])),
    ).toBe(true);
  });

  test("reaches an unresolved container argument through collection descriptors", () => {
    const unresolved = specialize(inner, [UnknownType, StringType]);
    const closed = specialize(inner, [Int32Type, StringType]);

    expect(
      isSameConstruction(iReadOnlyListType(unresolved), iReadOnlyListType(closed)),
    ).toBe(true);

    expect(isSameConstruction(listType(unresolved), iReadOnlyListType(closed))).toBe(false);
  });

  test("compares a collection's own arguments exactly", () => {
    expect(isSameConstruction(listType(UnknownType), listType(Int32Type))).toBe(false);
  });
});

describe("primitive constructions", () => {
  test("two descriptors of one primitive are one construction", () => {
    expect(isSameConstruction(DecimalType, DecimalDefaultType)).toBe(true);
    expect(isSameConstruction(DecimalType, Int32Type)).toBe(false);
  });
});
