import type { ClassType, RuntimeType } from "./runtime-type.ts";

/** A class value, abstract or not: what `instanceof` tests and what a descriptor names. */
export type Constructor = abstract new (...args: never[]) => unknown;

const registered = new WeakMap<Constructor, () => RuntimeType>();

/**
 * Declares the descriptor of `ctor`, so `GetType()` on its instances answers it. Idempotent: the
 * latest registration wins. Transpiled code uses it in three places: lazily at `GetType()` sites
 * for referenced library classes, via {@link registeredClassType} at downstream descriptor reads of
 * referenced library classes, and once on first `new` in the constructor of a concrete
 * library-derived class when the compilation links or registers it (in a compilation that asks
 * `GetType()` of a value, for any class the compilation explicitly questions or marks
 * `[EmitRuntimeType]`, or in a program — not a library — for every reached non-exception class),
 * keeping module load side-effect free.
 */
export function registerRuntimeType(ctor: Constructor, getDescriptor: () => RuntimeType): void {
  registered.set(ctor, getDescriptor);
}

/**
 * Registers `descriptor` on `descriptor.ctor` and returns `descriptor`: a downstream package's
 * read of a referenced library class's descriptor (`typeof(Lib.Command)`, a reified type argument,
 * a folded struct `GetType()`, or a questioned collection slot) binds the library constructor to
 * its descriptor before any `GetType()` meets an instance, without the library class itself naming
 * its descriptor. A read of the descriptor the constructor already answers writes and allocates
 * nothing.
 *
 * `descriptor` must be the class's own, open descriptor: a specialization shares the constructor,
 * so registering one would make `GetType()` answer it for every instance. A module-scope read
 * (a static or module field initialized with `typeof(Lib.Foo)`) registers at module load.
 */
export function registeredClassType<T>(descriptor: ClassType<T>): ClassType<T> {
  if (registered.get(descriptor.ctor)?.() !== descriptor) {
    bindDescriptor(descriptor);
  }

  return descriptor;
}

/**
 * Apart from {@link registeredClassType} so that its repeated reads build no closure: a function
 * that captures its parameter allocates a context on every call, taken branch or not.
 */
function bindDescriptor<T>(descriptor: ClassType<T>): void {
  registerRuntimeType(descriptor.ctor, () => descriptor);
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
