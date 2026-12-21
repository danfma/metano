import { hasPlainPrototype, ownRuntimeType } from "./constructor-descriptor.ts";
import type { InterfaceType } from "./runtime-type.ts";

type Described = abstract new (...args: never[]) => unknown;

type TagSlots = { readonly [tag: symbol]: boolean | undefined };

const tags = new WeakMap<InterfaceType<unknown>, symbol>();

/**
 * C# `value is IFoo`. A class instance is matched in O(1) through a boolean tag the interface
 * leaves on the instance's prototype, the first time the pair (constructor, interface) is asked
 * (a cold miss, which reads the constructor's own `$interfaces` list of full names, or its
 * descriptor's `interfaces`); a plain object is matched against the interface's `[PlainObject]`
 * implementers. Primitives never implement a user interface.
 *
 * The tag is a symbol key on the prototype that is defined on demand, never a class member the
 * compiler emits: a computed-symbol member would make a bundler keep every class that has one,
 * and a registration at module scope would make `sideEffects: false` untruthful.
 */
export function implementsInterface(value: unknown, iface: InterfaceType<unknown>): boolean {
  if (value === null || typeof value !== "object") {
    return false;
  }

  const tag = tagOf(iface);
  const cached = (value as TagSlots)[tag];

  if (cached === true) {
    return true;
  }

  const prototype = Object.getPrototypeOf(value);

  if (prototype === null || prototype === Object.prototype) {
    return hasPlainImplementer(value, iface);
  }

  // A `false` read through the chain may be the base class's: only the instance's own
  // prototype can answer it, since a derived class may implement more than its base.
  if (cached === false && Object.hasOwn(prototype, tag)) {
    return false;
  }

  const found = constructorImplements(
    (value as { readonly constructor?: unknown }).constructor,
    iface,
  );

  if (Object.isExtensible(prototype)) {
    Object.defineProperty(prototype, tag, { value: found, configurable: true });
  }

  return found;
}

/** Whether `thunks`, or the interfaces they extend (transitively), include `target` by identity. */
export function listsInterface(
  thunks: ReadonlyArray<() => InterfaceType<unknown>>,
  target: InterfaceType<unknown>,
): boolean {
  return thunks.some((thunk) => {
    const candidate = thunk();

    return candidate === target || listsInterface(candidate.baseInterfaces, target);
  });
}

function tagOf(iface: InterfaceType<unknown>): symbol {
  let tag = tags.get(iface);

  if (tag === undefined) {
    tag = Symbol.for(`metano:iface:${iface.fullName}`);
    tags.set(iface, tag);
  }

  return tag;
}

/**
 * Whether the nearest constructor of the chain that describes itself lists `iface`: by its own
 * `$interfaces` (the full names of every user interface it implements, the ones it inherits
 * included), else by its descriptor's `interfaces`.
 */
function constructorImplements(ctor: unknown, iface: InterfaceType<unknown>): boolean {
  for (
    let current: unknown = ctor;
    typeof current === "function";
    current = Object.getPrototypeOf(current)
  ) {
    if (Object.hasOwn(current, "$interfaces")) {
      const names = (current as unknown as { readonly $interfaces: ReadonlyArray<string> })
        .$interfaces;

      return names.includes(iface.fullName);
    }

    const descriptor = ownRuntimeType(current as Described);

    if (descriptor?.kind === "class") {
      return listsInterface(descriptor.interfaces, iface);
    }
  }

  return false;
}

function hasPlainImplementer(value: object, iface: InterfaceType<unknown>): boolean {
  return hasPlainPrototype(value) && iface.plainImplementers.some((plain) => plain().test(value));
}
