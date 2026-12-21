import type { RuntimeType } from "./runtime-type.ts";

/** A class value, abstract or not: what `instanceof` tests and what a descriptor names. */
export type Constructor = abstract new (...args: never[]) => unknown;

const registered = new WeakMap<Constructor, () => RuntimeType>();

/**
 * Declares the descriptor of `ctor`, so `GetType()` on its instances answers it. Idempotent: the
 * latest registration wins. Transpiled code uses it in two places: lazily at `GetType()` sites for
 * referenced library classes, and once on first `new` in the constructor of a concrete
 * library-derived class when the compilation links or registers it (in a program — excluding
 * unasked exceptions — in a library that asks `GetType()` of a value, or for any class the
 * compilation explicitly questions or marks `[EmitRuntimeType]`), keeping module load side-effect
 * free.
 */
export function registerRuntimeType(ctor: Constructor, getDescriptor: () => RuntimeType): void {
  registered.set(ctor, getDescriptor);
}

/**
 * The descriptor a constructor declares itself, found in this order (spec 011 FR-018): its
 * registration ({@link registerRuntimeType}), else its OWN `$runtimeType` property. A static
 * getter is inherited, so a derived class without one would answer its base's descriptor;
 * `Object.hasOwn` keeps that from being mistaken for the derived class's own.
 */
export function ownRuntimeType(candidate: unknown): RuntimeType | undefined {
  if (typeof candidate !== "function") {
    return undefined;
  }

  return (
    registered.get(candidate as unknown as Constructor)?.() ??
    (Object.hasOwn(candidate, "$runtimeType")
      ? (candidate as unknown as { readonly $runtimeType: RuntimeType }).$runtimeType
      : undefined)
  );
}

/**
 * The CLR full name of a transpiled class (`Zoo.Dog`), without its descriptor: the class's own
 * `$typeName`, which the compiler emits on a class whose full name differs from its name, or
 * the full name of its descriptor.
 */
export function ownTypeName(candidate: unknown): string | undefined {
  if (typeof candidate !== "function") {
    return undefined;
  }

  if (Object.hasOwn(candidate, "$typeName")) {
    return (candidate as unknown as { readonly $typeName: string }).$typeName;
  }

  return ownRuntimeType(candidate)?.fullName;
}

/** The CLR full name of an object value's class; see {@link ownTypeName}. */
export function ownTypeNameOf(value: unknown): string | undefined {
  return value !== null && typeof value === "object"
    ? ownTypeName((value as { readonly constructor?: unknown }).constructor)
    : undefined;
}

/** An object literal, `new Object()` or `Object.create(null)`: the shape a `[PlainObject]` has. */
export function hasPlainPrototype(value: object): boolean {
  const prototype = Object.getPrototypeOf(value);

  return prototype === Object.prototype || prototype === null;
}
