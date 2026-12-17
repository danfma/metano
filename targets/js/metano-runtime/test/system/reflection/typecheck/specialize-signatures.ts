// Compile-time checks of `specialize`'s signatures (#910), run by
// `test/typecheck-fixtures.test.ts` through `tsgo -p tsconfig.typecheck.json`: generated
// code states the closed type, which the open descriptor's `ClassType<Box<unknown>>` does
// not carry, and a call that states none still describes the open descriptor's type.
import type { ClassType, RuntimeType } from "#/system/reflection/runtime-type";
import { specialize } from "#/system/reflection/specialize";
import { Int32Type } from "#/system/reflection/primitive-types";
import { type Equal, expectType } from "../../../typecheck/type-assertions.ts";

interface Box<T> {
  value: T;
}

/** A type argument in both positions of a property: invariant. */
interface Mapping<T> {
  map: ((value: T) => T) | null;
}

declare const openBox: ClassType<Box<unknown>>;
declare const openMapping: ClassType<Mapping<unknown>>;

export function statesTheClosedType(): RuntimeType<Box<number>> {
  return specialize<Box<number>>(openBox, [Int32Type]);
}

export function statesAnInvariantClosedType(): RuntimeType<Mapping<number>> {
  return specialize<Mapping<number>>(openMapping, [Int32Type]);
}

export function describesTheOpenTypeWhenNoneIsStated(): void {
  const descriptor = specialize(openBox, [Int32Type]);

  expectType<Equal<typeof descriptor, ClassType<Box<unknown>>>>();
}

export function rejectsAnUnstatedClosedType(): RuntimeType<Box<number>> {
  // @ts-expect-error -- TypeScript cannot derive the closed type from the arguments.
  return specialize(openBox, [Int32Type]);
}
