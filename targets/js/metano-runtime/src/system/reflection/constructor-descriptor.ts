import type { RuntimeType } from "./runtime-type.ts";

type Described = abstract new (...args: never[]) => unknown;

const registered = new WeakMap<Described, () => RuntimeType>();

/**
 * Declares the descriptor of `ctor`, so `GetType()` on its instances answers it. Idempotent: the
 * latest registration wins. A transpiled program calls it lazily, only where it asks `GetType()`
 * about a class that has no link of its own (a class of a referenced library), so a module that
 * never asks keeps no descriptor of its classes.
 */
export function registerRuntimeType(ctor: Described, getDescriptor: () => RuntimeType): void {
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

  const registration = registered.get(candidate as unknown as Described);

  if (registration !== undefined) {
    return registration();
  }

  return Object.hasOwn(candidate, "$runtimeType")
    ? (candidate as unknown as { readonly $runtimeType: RuntimeType }).$runtimeType
    : undefined;
}

/** The own descriptor of an object value's constructor, when there is one. */
export function ownRuntimeTypeOf(value: unknown): RuntimeType | undefined {
  return value !== null && typeof value === "object"
    ? ownRuntimeType((value as { readonly constructor?: unknown }).constructor)
    : undefined;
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
