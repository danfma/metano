/**
 * What a function carries when it stands for more than itself: a bound method
 * its target and method, a multicast delegate its invocation list. JavaScript
 * compares functions by identity, so such a function also declares `$equals`,
 * which value equality and the collections call, and whose `hash` agrees with
 * it. No C# member name holds a `$`, and a plain member keeps those paths from
 * importing this module.
 *
 * The symbols are registered, so that two copies of the runtime read each
 * other's delegates and agree on equality. Each copy numbers objects for itself,
 * though, so a collection may miss an equal delegate built by the other one.
 */

export const INVOCATION_LIST = /* @__PURE__ */ Symbol.for("metano.delegate.invocationList");

export const BOUND_TARGET = /* @__PURE__ */ Symbol.for("metano.delegate.target");

export const BOUND_METHOD = /* @__PURE__ */ Symbol.for("metano.delegate.method");

export type AnyFunc = (...args: never[]) => unknown;

export type DelegateEquals = {
  (other: unknown): boolean;
  hash(delegate: unknown): number;
};

/** A value that may be a function equal to others. */
export type DelegateEquatable = { $equals?: DelegateEquals };

export type TaggedFunc = AnyFunc &
  DelegateEquatable & {
    [INVOCATION_LIST]?: readonly AnyFunc[];
    [BOUND_TARGET]?: unknown;
    [BOUND_METHOD]?: unknown;
  };

const identities = /* @__PURE__ */ new WeakMap<object, number>();

let lastIdentity = 0;

/**
 * C# `==` / `Equals` over delegate-typed values: equal invocation lists, entry
 * by entry. `null` and `undefined` equal each other and nothing else.
 */
export function delegateEquals(left: unknown, right: unknown): boolean {
  if (left === right) {
    return true;
  }

  if (typeof left !== "function" || typeof right !== "function") {
    return left == null && right == null;
  }

  return (left as TaggedFunc).$equals?.(right) === true;
}

export function delegateEqualsContract(
  equals: (this: TaggedFunc, other: unknown) => boolean,
  hash: (delegate: TaggedFunc) => number,
): DelegateEquals {
  return Object.assign(equals, { hash }) as unknown as DelegateEquals;
}

/** The hash of an invocation list, agreeing with entry-by-entry equality. */
export function invocationListHashCode(list: readonly AnyFunc[]): number {
  return list.reduce((hash, entry) => combine(hash, identityHashOf(entry)), 0);
}

/**
 * Marks `bound` as standing for `method` on `target`, so that another function
 * for the same pair equals it.
 */
export function tagBound(bound: AnyFunc, target: unknown, method: unknown): void {
  const tagged = bound as TaggedFunc;

  tagged[BOUND_TARGET] = target;
  tagged[BOUND_METHOD] = method;
  tagged.$equals = BOUND_EQUALS;
}

const BOUND_EQUALS = /* @__PURE__ */ delegateEqualsContract(boundEquals, boundHashCode);

// A target that is itself a delegate (a wrapped method group) compares as one.
function boundEquals(this: TaggedFunc, other: unknown): boolean {
  const bound = other as TaggedFunc | null | undefined;

  return (
    this[BOUND_METHOD] === bound?.[BOUND_METHOD] &&
    delegateEquals(this[BOUND_TARGET], bound?.[BOUND_TARGET])
  );
}

function boundHashCode(bound: TaggedFunc): number {
  return combine(identityHashOf(bound[BOUND_METHOD]), identityHashOf(bound[BOUND_TARGET]));
}

function combine(hash: number, next: number): number {
  return (Math.imul(hash, 31) + next) | 0;
}

/**
 * The hash of one operand of delegate equality: a delegate's own, a number per
 * other function or object. Primitives all collide, which only a method bound
 * to a string reaches.
 */
function identityHashOf(value: unknown): number {
  if (typeof value === "function") {
    const equals = (value as TaggedFunc).$equals;

    if (equals) {
      return equals.hash(value);
    }
  } else if (typeof value !== "object" || value === null) {
    return 0;
  }

  const known = identities.get(value as object);

  if (known !== undefined) {
    return known;
  }

  lastIdentity += 1;
  identities.set(value as object, lastIdentity);

  return lastIdentity;
}
