import { NotSupportedException } from "./exceptions/not-supported-exception.ts";
import type { RuntimeType } from "./reflection/runtime-type.ts";

/** Sized generic arrays follow default(T), without aliasing mutable struct or tuple slots. */
export function arrayWithDefaults<T>(length: number, type: RuntimeType<T>): T[] {
  const values = new Array<T>(length);

  if (length === 0) {
    return values;
  }

  if (type.kind === "unknown" || type.kind === "opaque") {
    throw new NotSupportedException("Array element type has no reified default.");
  }

  if (type.kind === "tuple" || (type.kind === "class" && type.isValueType)) {
    if (type.default === undefined) {
      throw new NotSupportedException("Array element type has no reified default.");
    }

    for (let index = 0; index < length; index++) {
      values[index] = (type.default() ?? null) as T;
    }

    return values;
  }

  return values.fill((type.default?.() ?? null) as T);
}
