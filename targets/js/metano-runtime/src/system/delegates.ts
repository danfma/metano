/**
 * Multicast delegate support for C# delegate and event lowering.
 *
 * A delegate is a plain function. Combining two delegates yields another
 * function that carries its invocation list: it calls every entry in order and
 * returns the value of the last one. As in .NET, a delegate is immutable:
 * {@link delegateAdd} and {@link delegateRemove} never change their operands.
 *
 * .NET compares delegates by target and method, and multicast delegates by
 * invocation list. JavaScript compares functions by identity, so both helpers
 * that create functions hand out one instance per equal delegate:
 * {@link delegateBind} per (receiver, method) pair and {@link delegateAdd} /
 * {@link delegateRemove} per invocation list. `===` then answers what .NET's
 * `==` answers.
 *
 * Limits: two evaluations of a lambda expression are two functions and never
 * equal (.NET may cache the instance of one lambda site); a method bound to a
 * primitive receiver is a new function each time; and two copies of the runtime
 * read each other's invocation lists but each hands out its own instances.
 *
 * A delegate that is never combined stays a plain function. The table of
 * combinations keeps one small node per distinct prefix of a combined
 * invocation list for as long as its handlers live.
 */

import { internWeakly } from "./weak-intern.ts";

// Registered, so that two copies of the runtime read each other's delegates.
const INVOCATION_LIST = /* @__PURE__ */ Symbol.for("metano.delegate.invocationList");

type AnyFunc = (...args: never[]) => unknown;

type MulticastDelegate<T extends AnyFunc> = T & {
  readonly [INVOCATION_LIST]: readonly T[];
};

/**
 * One step of an invocation list. The multicast delegate is held weakly, so an
 * unused combination is collected, and the entries are weak keys, so this
 * table keeps no handler alive.
 */
interface CombinationNode {
  readonly next: WeakMap<AnyFunc, CombinationNode>;
  delegate?: WeakRef<AnyFunc>;
}

const combinations = /* @__PURE__ */ new WeakMap<AnyFunc, CombinationNode>();

const boundMethods = /* @__PURE__ */ new WeakMap<object, WeakMap<AnyFunc, WeakRef<AnyFunc>>>();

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

  return handlers.length === 1 ? first : multicastOf(handlers);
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

  return multicastOf([...invocationListOf(target), ...invocationListOf(handler)]);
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

  return delegateOf([...list.slice(0, start), ...list.slice(start + removed.length)]);
}

/**
 * A C# method group on an instance (`receiver.Method` as a delegate): `method`
 * bound to `receiver`, the same function for the same pair.
 */
export function delegateBind<T extends AnyFunc>(receiver: unknown, method: T): T {
  if (!isWeakKey(receiver)) {
    return method.bind(receiver) as T;
  }

  return internWeakly(boundMethodsOf(receiver), method, () => method.bind(receiver) as T) as T;
}

function boundMethodsOf(receiver: object): WeakMap<AnyFunc, WeakRef<AnyFunc>> {
  const existing = boundMethods.get(receiver);

  if (existing !== undefined) {
    return existing;
  }

  const created = new WeakMap<AnyFunc, WeakRef<AnyFunc>>();
  boundMethods.set(receiver, created);

  return created;
}

function isWeakKey(value: unknown): value is object {
  return value !== null && (typeof value === "object" || typeof value === "function");
}

function invocationListOf<T extends AnyFunc>(delegate: T): readonly T[] {
  return isDelegate(delegate) ? delegate[INVOCATION_LIST] : [delegate];
}

function delegateOf<T extends AnyFunc>(handlers: T[]): T | null {
  if (handlers.length <= 1) {
    return handlers[0] ?? null;
  }

  return multicastOf(handlers);
}

/** The one multicast delegate of an invocation list of two entries or more. */
function multicastOf<T extends AnyFunc>(handlers: T[]): T {
  const node = combinationNodeOf(handlers);
  const existing = node.delegate?.deref();

  if (existing !== undefined) {
    return existing as T;
  }

  const delegate = multicast(handlers);
  node.delegate = new WeakRef(delegate);

  return delegate;
}

function multicast<T extends AnyFunc>(handlers: T[]): T {
  const delegate = function (this: unknown, ...args: never[]): unknown {
    return handlers.reduce<unknown>((_, handler) => handler.apply(this, args), undefined);
  };

  // Overload dispatch tells delegates apart by their arity.
  Object.defineProperty(delegate, "length", { value: handlers[0]?.length ?? 0 });
  Object.defineProperty(delegate, INVOCATION_LIST, { value: Object.freeze(handlers) });

  return delegate as unknown as T;
}

function combinationNodeOf(handlers: readonly AnyFunc[]): CombinationNode {
  return handlers.reduce<CombinationNode>(successorOf, { next: combinations });
}

function successorOf(node: CombinationNode, handler: AnyFunc): CombinationNode {
  const existing = node.next.get(handler);

  if (existing !== undefined) {
    return existing;
  }

  const created: CombinationNode = { next: new WeakMap() };
  node.next.set(handler, created);

  return created;
}

/** The start of the last contiguous occurrence of `sublist` in `list`, or -1. */
function lastOccurrenceOf(list: readonly AnyFunc[], sublist: readonly AnyFunc[]): number {
  for (let start = list.length - sublist.length; start >= 0; start--) {
    if (sublist.every((handler, offset) => list[start + offset] === handler)) {
      return start;
    }
  }

  return -1;
}
