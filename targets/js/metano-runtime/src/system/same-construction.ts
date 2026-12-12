import type { RuntimeType } from "./reflection/runtime-type.ts";

/** The parts of a descriptor a construction compare reads; absent on kinds without them. */
interface Construction {
  readonly kind: string;
  readonly ctor?: unknown;
  readonly collection?: string;
  readonly containerArity?: number;
  readonly typeArguments?: ReadonlyArray<RuntimeType>;
  readonly elements?: ReadonlyArray<RuntimeType>;
  readonly inner?: () => RuntimeType;
}

/**
 * Whether `actual` and `expected` name the same construction: the same descriptor, or two
 * built separately whose parts match in turn (a nullable's inner type, a tuple's elements,
 * the type arguments of one collection kind or generic class). A class nested in generic
 * types also matches when either side reads `UnknownType` at a container position: a site
 * where a container's type parameter has no descriptor specializes over `UnknownType`
 * (`Outer<A>.Inner<Int32>` read where `A` is not reified), a distinct memoized identity that
 * still stands for the closed construction (#915). Every other position compares exactly,
 * so FR-008's wildcard on a top-level argument stays with the callers.
 */
export function isSameConstruction(actual: RuntimeType, expected: RuntimeType): boolean {
  if (actual === expected) {
    return true;
  }

  const left = actual as Construction;
  const right = expected as Construction;
  const parts = partsOf(left);
  const others = partsOf(right);
  const wildcards = left.containerArity ?? 0;

  return (
    left.kind === right.kind &&
    left.ctor === right.ctor &&
    left.collection === right.collection &&
    parts !== undefined &&
    parts.length === others?.length &&
    parts.every((part, position) => {
      const other = others[position] as RuntimeType;

      return (
        (position < wildcards && (part.kind === "unknown" || other.kind === "unknown")) ||
        isSameConstruction(part, other)
      );
    })
  );
}

function partsOf(type: Construction): ReadonlyArray<RuntimeType> | undefined {
  return type.inner !== undefined ? [type.inner()] : (type.typeArguments ?? type.elements);
}
