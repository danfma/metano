import type { NullableType, RuntimeType } from "./runtime-type.ts";
import { UnknownType } from "./well-known-types.ts";

let memo: WeakMap<RuntimeType<never>, NullableType<unknown>> | undefined;

/**
 * `T?`: the descriptor of the inner type or `null`. Memoized, so `nullableType(x) === nullableType(x)`.
 * A caller that passed no descriptor for `T` gets `UnknownType`: the call runs, and every value
 * passes.
 */
export function nullableType<T>(inner: RuntimeType<T>): NullableType<T> {
  // Generated code calls without the hidden descriptor at a reduced extension call and at an
  // internal member of another package, so the parameter is `undefined` there.
  if (inner === undefined) {
    return UnknownType as unknown as NullableType<T>;
  }

  memo ??= new WeakMap();

  const known = memo.get(inner as RuntimeType<never>);

  if (known !== undefined) {
    return known as NullableType<T>;
  }

  const created: NullableType<T> = {
    kind: "nullable",
    name: `Nullable<${inner.name}>`,
    fullName: `System.Nullable<${inner.fullName}>`,
    namespace: "System",
    inner: () => inner,
    test: (value: unknown): value is T | null => value === null || inner.test(value),
  };

  memo.set(inner as RuntimeType<never>, created as NullableType<unknown>);

  return created;
}
