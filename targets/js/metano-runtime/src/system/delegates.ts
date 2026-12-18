/**
 * Multicast delegate support for C# delegate and event lowering.
 *
 * A delegate is a plain function. Combining two delegates yields another
 * function that carries its invocation list: it calls every entry in order and
 * returns the value of the last one. As in .NET, a delegate is immutable:
 * {@link delegateAdd} and {@link delegateRemove} never change their operands,
 * and each builds a new one by copying the list.
 *
 * The invocation list is immutable by convention only: nothing here writes to it
 * after its delegate exists, but other code can reach it through the registered
 * symbol `Symbol.for("metano.delegate.invocationList")` and change it. It is not
 * frozen because freezing each copy made subscribing and unsubscribing about
 * 10-15x slower on Bun and 4-7x slower on Node, and more on long lists in Bun.
 *
 * Equal delegates are not always the same function, so compare them with
 * {@link delegateEquals}, not with `===`.
 *
 * Limits: two evaluations of a lambda expression are two functions and never
 * equal (.NET may cache the instance of one lambda site), and a method bound to
 * a number, a boolean or a bigint equals only itself, as .NET boxes a new
 * target on each conversion.
 */

import {
  type AnyFunc,
  delegateEquals,
  delegateEqualsContract,
  INVOCATION_LIST,
  invocationListHashCode,
  type TaggedFunc,
  tagBound,
} from "./delegate-equality.ts";

export { delegateEquals } from "./delegate-equality.ts";

type MulticastDelegate<T extends AnyFunc> = T & {
  readonly [INVOCATION_LIST]: readonly T[];
};

/** Returns true if the function is a multicast delegate. */
export function isDelegate<T extends AnyFunc>(
  fn: T | null | undefined,
): fn is MulticastDelegate<T> {
  return typeof fn === "function" && INVOCATION_LIST in fn;
}

/**
 * The delegate that calls the invocation lists of the handlers in order and
 * returns the last result; a single handler is that delegate itself.
 */
export function createDelegate<T extends AnyFunc>(first: T, ...rest: T[]): T {
  const handlers = [first, ...rest].flatMap(invocationListOf);

  return delegateOf(handlers) as T;
}

/**
 * C# `+=` / `+` / `Delegate.Combine`: the invocation list of `target` followed
 * by the one of `handler`. A `null` operand yields the other one.
 */
export function delegateAdd<T extends AnyFunc>(target: T | null | undefined, handler: T): T;
export function delegateAdd<T extends AnyFunc>(target: T, handler: T | null | undefined): T;
export function delegateAdd<T extends AnyFunc>(
  target: T | null | undefined,
  handler: T | null | undefined,
): T | null;
export function delegateAdd<T extends AnyFunc>(
  target: T | null | undefined,
  handler: T | null | undefined,
): T | null {
  if (handler == null) {
    return target ?? null;
  }

  if (target == null) {
    return handler;
  }

  // `concat` sizes the copy once; a spread or `push` after `slice` is slower.
  return multicast(invocationListOf(target).concat(invocationListOf(handler)));
}

/**
 * C# `-=` / `-` / `Delegate.Remove`: `source` without the LAST contiguous
 * occurrence of the invocation list of `value`; `source` itself when there is
 * none, and `null` when nothing is left.
 */
export function delegateRemove<T extends AnyFunc>(
  source: T | null | undefined,
  value: T | null | undefined,
): T | null {
  if (source == null) {
    return null;
  }

  if (value == null) {
    return source;
  }

  const list = invocationListOf(source);
  const removed = invocationListOf(value);
  const start = lastOccurrenceOf(list, removed);

  if (start < 0) {
    return source;
  }

  const remaining = list.slice();
  remaining.splice(start, removed.length);

  return delegateOf(remaining);
}

/**
 * A C# method group on an instance (`receiver.Method` as a delegate): `method`
 * bound to `receiver`, carrying both so that {@link delegateEquals} and
 * {@link delegateRemove} compare them.
 */
export function delegateBind<T extends AnyFunc>(receiver: unknown, method: T): T {
  const bound = method.bind(receiver) as T;

  if (!isBoxedOnConversion(receiver)) {
    tagBound(bound, receiver, method);
  }

  return bound;
}

// A value type is boxed anew by each conversion, so it has no shared target.
function isBoxedOnConversion(receiver: unknown): boolean {
  return (
    typeof receiver === "number" || typeof receiver === "boolean" || typeof receiver === "bigint"
  );
}

/** The delegate of an invocation list: `null` when empty, the entry when alone. */
function delegateOf<T extends AnyFunc>(handlers: T[]): T | null {
  return handlers.length <= 1 ? (handlers[0] ?? null) : multicast(handlers);
}

function invocationListOf<T extends AnyFunc>(delegate: T): readonly T[] {
  return isDelegate(delegate) ? delegate[INVOCATION_LIST] : [delegate];
}

/** The multicast delegate of an invocation list of two entries or more. */
function multicast<T extends AnyFunc>(handlers: T[]): T {
  const lastIndex = handlers.length - 1;

  const delegate = function (this: unknown): unknown {
    // biome-ignore lint/complexity/noArguments: a rest parameter builds an array on every call
    const args = arguments as unknown as never[];

    for (let index = 0; index < lastIndex; index++) {
      (handlers[index] as T).apply(this, args);
    }

    return (handlers[lastIndex] as T).apply(this, args);
  };

  // Overload dispatch tells delegates apart by their arity.
  Object.defineProperty(delegate, "length", { value: handlers[0]?.length ?? 0 });

  Object.defineProperty(delegate, INVOCATION_LIST, { value: handlers });
  (delegate as unknown as TaggedFunc).$equals = MULTICAST_EQUALS;

  return delegate as unknown as T;
}

const MULTICAST_EQUALS = /* @__PURE__ */ delegateEqualsContract(multicastEquals, (delegate) =>
  invocationListHashCode(delegate[INVOCATION_LIST] as readonly AnyFunc[]),
);

// A multicast delegate has two entries or more, so it equals no single one.
function multicastEquals(this: TaggedFunc, other: unknown): boolean {
  const list = this[INVOCATION_LIST] as readonly AnyFunc[];
  const otherList = (other as TaggedFunc | null | undefined)?.[INVOCATION_LIST];

  // With equal lengths, occurring at the start is entry-by-entry equality.
  return otherList?.length === list.length && occursAt(list, otherList, 0);
}

/** The start of the last contiguous occurrence of `sublist` in `list`, or -1. */
function lastOccurrenceOf(list: readonly AnyFunc[], sublist: readonly AnyFunc[]): number {
  const first = sublist[0] as AnyFunc;

  // The common removal of one plain function, which only equals itself.
  if (sublist.length === 1 && !("$equals" in first)) {
    return list.lastIndexOf(first);
  }

  for (let start = list.length - sublist.length; start >= 0; start--) {
    if (occursAt(list, sublist, start)) {
      return start;
    }
  }

  return -1;
}

function occursAt(list: readonly AnyFunc[], sublist: readonly AnyFunc[], start: number): boolean {
  for (let offset = 0; offset < sublist.length; offset++) {
    if (!delegateEquals(list[start + offset], sublist[offset])) {
      return false;
    }
  }

  return true;
}
