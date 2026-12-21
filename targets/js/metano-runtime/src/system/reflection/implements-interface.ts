import { ownRuntimeType } from "./constructor-descriptor.ts";
import type { InterfaceType } from "./runtime-type.ts";

type TagSlots = { readonly [tag: symbol]: boolean | undefined };

const tags = new WeakMap<InterfaceType<unknown>, symbol>();

/**
 * C# `value is IFoo`. A class instance is matched in O(1) through a boolean tag the interface
 * leaves on the instance's prototype, the first time the pair (prototype, interface) is asked
 * (a cold miss, which reads the `$interfaces` lists of full names of the constructor chain, or
 * the `interfaces` of its descriptors); a plain object is matched against the interface's
 * `[PlainObject]` implementers. Primitives never implement a user interface.
 *
 * The tag is a symbol key on the prototype that is defined on demand, never a class member the
 * compiler emits: a computed-symbol member would make a bundler keep every class that has one,
 * and a registration at module scope would make `sideEffects: false` untruthful. Only the
 * prototype of a Metano class is tagged (one whose chain lists interfaces or has a descriptor):
 * a built-in, third-party or foreign-realm prototype is never written to, and a frozen or
 * proxied one is left alone.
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

  const prototype: object | null = Object.getPrototypeOf(value);

  if (prototype === null || prototype === Object.prototype) {
    return hasPlainImplementer(value, iface);
  }

  // A `false` read through the chain may be the base class's: only the instance's own
  // prototype can answer it, since a derived class may implement more than its base.
  if (cached === false && Object.hasOwn(prototype, tag)) {
    return false;
  }

  // The class is the prototype's, never the instance's: an own `constructor` property of the
  // instance must not decide what the class implements.
  const found = constructorImplements(
    (prototype as { readonly constructor?: unknown }).constructor,
    iface,
  );

  if (found.isMetanoClass) {
    Reflect.defineProperty(prototype, tag, { value: found.matches, configurable: true });
  }

  return found.matches;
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
  const known = tags.get(iface);

  if (known !== undefined) {
    return known;
  }

  const tag = Symbol.for(`metano:iface:${iface.fullName}`);

  tags.set(iface, tag);

  return tag;
}

/**
 * Whether the constructor chain lists `iface`, and whether any constructor of it is a Metano
 * class. The union of the whole chain answers: a derived class lists the interfaces it
 * inherits, but a class of another compilation, whose list may be shorter, can sit between.
 * Each constructor is read by its own `$interfaces` (the full names of every user interface
 * it implements), else by its descriptor's `interfaces`.
 */
function constructorImplements(
  ctor: unknown,
  iface: InterfaceType<unknown>,
): { readonly matches: boolean; readonly isMetanoClass: boolean } {
  let isMetanoClass = false;

  for (
    let current: unknown = ctor;
    typeof current === "function";
    current = Object.getPrototypeOf(current)
  ) {
    if (Object.hasOwn(current, "$interfaces")) {
      isMetanoClass = true;

      const names = (current as unknown as { readonly $interfaces: ReadonlyArray<string> })
        .$interfaces;

      if (names.includes(iface.fullName)) {
        return { matches: true, isMetanoClass };
      }

      continue;
    }

    const descriptor = ownRuntimeType(current);

    if (descriptor?.kind === "class") {
      isMetanoClass = true;

      if (listsInterface(descriptor.interfaces, iface)) {
        return { matches: true, isMetanoClass };
      }
    }
  }

  return { matches: false, isMetanoClass };
}

function hasPlainImplementer(value: object, iface: InterfaceType<unknown>): boolean {
  return iface.plainImplementers.some((plain) => plain().test(value));
}
