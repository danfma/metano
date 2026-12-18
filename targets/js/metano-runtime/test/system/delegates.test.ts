import { describe, expect, test } from "bun:test";
import { bindReceiver } from "#/system/bind-receiver.ts";
import { elementHashCode } from "#/system/collections/default-comparer.ts";
import { HashSet } from "#/system/collections/hash-set.ts";
import { List } from "#/system/collections/list.ts";
import {
  createDelegate,
  delegateAdd,
  delegateBind,
  delegateEquals,
  delegateRemove,
  isDelegate,
} from "#/system/delegates.ts";
import { defaultEquals, equals, objectEquals } from "#/system/equality.ts";

describe("isDelegate", () => {
  test("returns false for a plain function", () => {
    const fn = (x: number) => x * 2;
    expect(isDelegate(fn)).toBe(false);
  });

  test("returns false for null", () => {
    expect(isDelegate(null)).toBe(false);
  });

  test("returns true for a delegate created via createDelegate", () => {
    const fn = createDelegate(
      (x: number) => x * 2,
      (x: number) => x * 3,
    );

    expect(isDelegate(fn)).toBe(true);
  });
});

describe("createDelegate", () => {
  test("a single handler is the delegate itself", () => {
    const handler = () => {};

    expect(createDelegate(handler)).toBe(handler);
  });

  test("flattens the invocation list of each handler", () => {
    const a = () => {};
    const b = () => {};
    const c = () => {};

    const nested = createDelegate(delegateAdd(a, b), c);

    expect(delegateEquals(nested, createDelegate(a, b, c))).toBe(true);
    expect(delegateEquals(delegateRemove(nested, a), delegateAdd(b, c))).toBe(true);
  });

  test("calls all handlers and returns the last result", () => {
    const results: string[] = [];

    const d = createDelegate(
      (msg: string) => {
        results.push(`A:${msg}`);
        return 1;
      },
      (msg: string) => {
        results.push(`B:${msg}`);
        return 2;
      },
    );

    const ret = d("hello");
    expect(results).toEqual(["A:hello", "B:hello"]);
    expect(ret).toBe(2); // last handler's return value
  });
});

describe("delegateAdd", () => {
  test("first add on null returns the handler as-is (no wrapping)", () => {
    const handler = (x: number) => x;
    const result = delegateAdd(null, handler);

    expect(result).toBe(handler);
    expect(isDelegate(result)).toBe(false);
  });

  test("second add promotes to multicast", () => {
    const a = (x: number) => x;
    const b = (x: number) => x * 2;

    const result = delegateAdd(delegateAdd(null, a), b);
    expect(isDelegate(result)).toBe(true);
  });

  test("multicast delegate calls all handlers in order", () => {
    const log: number[] = [];

    const a = (x: number) => {
      log.push(x);
    };

    const b = (x: number) => {
      log.push(x * 10);
    };

    const c = (x: number) => {
      log.push(x * 100);
    };

    let d: typeof a | null = null;
    d = delegateAdd(d, a);
    d = delegateAdd(d, b);
    d = delegateAdd(d, c);
    d!(5);

    expect(log).toEqual([5, 50, 500]);
  });

  test("adding to a delegate does not change it", () => {
    const log: string[] = [];
    const a = () => log.push("a");
    const b = () => log.push("b");
    const c = () => log.push("c");
    const both = delegateAdd(a, b);

    const all = delegateAdd(both, c);
    both();

    expect(all).not.toBe(both);
    expect(log).toEqual(["a", "b"]);
  });

  test("a null handler yields the target", () => {
    const handler = () => {};

    expect(delegateAdd(handler, null)).toBe(handler);
    expect(delegateAdd(null, null)).toBeNull();
    expect(delegateAdd(undefined, handler)).toBe(handler);
  });

  test("combining flattens the invocation list of each operand", () => {
    const a = () => {};
    const b = () => {};
    const c = () => {};

    const left = delegateAdd(delegateAdd(a, b), c);
    const right = delegateAdd(a, delegateAdd(b, c));

    expect(delegateEquals(left, right)).toBe(true);
  });

  test("every combination is a new delegate", () => {
    const a = () => {};
    const b = () => {};

    expect(delegateAdd(a, b)).not.toBe(delegateAdd(a, b));
  });

  test("forwards this and keeps the arity of the first entry", () => {
    const seen: unknown[] = [];

    function record(this: unknown, value: number): void {
      seen.push(this, value);
    }

    const both = delegateAdd(record, record);
    const receiver = {};
    both.call(receiver, 1);

    expect(seen).toEqual([receiver, 1, receiver, 1]);
    expect(both.length).toBe(1);
  });

  test("a handler that unsubscribes does not change the running invocation", () => {
    const log: string[] = [];
    let handler: (() => void) | null = null;
    const second = () => log.push("2");

    const first = () => {
      log.push("1");
      handler = delegateRemove(handler, second);
    };

    handler = delegateAdd(first, second);

    handler();

    expect(log).toEqual(["1", "2"]);
    expect(handler).toBe(first);
  });
});

describe("delegateRemove", () => {
  test("removing from null returns null", () => {
    const handler = () => {};
    expect(delegateRemove(null, handler)).toBeNull();
  });

  test("removing the only plain function returns null", () => {
    const handler = (x: number) => x;
    expect(delegateRemove(handler, handler)).toBeNull();
  });

  test("removing a non-matching plain function returns the original", () => {
    const a = (x: number) => x;
    const b = (x: number) => x * 2;
    expect(delegateRemove(a, b)).toBe(a);
  });

  test("removing last handler from multicast returns null", () => {
    const a = () => {};
    let d: (() => void) | null = delegateAdd(null, a);
    d = delegateRemove(d, a);

    expect(d).toBeNull();
  });

  test("removes the last contiguous occurrence of the whole invocation list", () => {
    const log: string[] = [];
    const a = () => log.push("a");
    const b = () => log.push("b");
    const c = () => log.push("c");
    const list = createDelegate(a, b, c, a, b);

    delegateRemove(list, delegateAdd(a, b))?.();

    expect(log).toEqual(["a", "b", "c"]);
  });

  test("a sublist that is not contiguous is not removed", () => {
    const a = () => {};
    const b = () => {};
    const c = () => {};
    const list = createDelegate(a, b, c);

    expect(delegateRemove(list, delegateAdd(a, c))).toBe(list);
  });

  test("removing a whole invocation list leaves null", () => {
    const a = () => {};
    const b = () => {};

    expect(delegateRemove(delegateAdd(a, b), delegateAdd(a, b))).toBeNull();
  });

  test("removing null returns the source", () => {
    const a = () => {};

    expect(delegateRemove(a, null)).toBe(a);
  });

  test("removing down to one handler depromotes to plain function", () => {
    const a = () => {};
    const b = () => {};

    let d: (() => void) | null = null;
    d = delegateAdd(d, a);
    d = delegateAdd(d, b);
    expect(isDelegate(d)).toBe(true);

    d = delegateRemove(d, b);
    expect(d).toBe(a); // depromoted back to the original function
    expect(isDelegate(d)).toBe(false);
  });
});

describe("delegateBind", () => {
  const makeCounter = () => ({
    count: 0,
    increment() {
      this.count++;
    },
    reset() {
      this.count = 0;
    },
  });

  test("binds the method to the receiver", () => {
    const counter = makeCounter();
    const bound = delegateBind(counter, counter.increment);

    bound();

    expect(counter.count).toBe(1);
  });

  test("one receiver and method are equal delegates, so -= finds them", () => {
    const counter = makeCounter();
    const first = delegateBind(counter, counter.increment);
    const second = delegateBind(counter, counter.increment);

    expect(first).not.toBe(second);
    expect(delegateEquals(first, second)).toBe(true);
    expect(delegateRemove(first, second)).toBeNull();
  });

  test("another receiver, method or lambda is not equal", () => {
    const counter = makeCounter();
    const bound = delegateBind(counter, counter.increment);
    const other = { ...counter };

    expect(delegateEquals(bound, delegateBind(other, counter.increment))).toBe(false);
    expect(delegateEquals(bound, delegateBind(counter, counter.reset))).toBe(false);
    expect(delegateEquals(bound, () => {})).toBe(false);
    expect(delegateEquals(() => {}, bound)).toBe(false);
    expect(delegateEquals(bound, null)).toBe(false);
  });

  test("a string receiver compares by value", () => {
    const contains = delegateBind("abc", "abc".includes);

    expect(contains("b")).toBe(true);
    expect(delegateEquals(contains, delegateBind("abc", "abc".includes))).toBe(true);
  });

  test("a number receiver is a new target on each conversion", () => {
    const first = delegateBind(1, Number.prototype.toString);
    const second = delegateBind(1, Number.prototype.toString);

    expect(delegateEquals(first, second)).toBe(false);
  });

  test("equal delegates hash alike, and those of other receivers apart", () => {
    const first = makeCounter();
    const second = makeCounter();
    const bound = (receiver: typeof first) => delegateBind(receiver, first.increment);
    const combined = (receiver: typeof first) => delegateAdd(bound(receiver), bound(receiver));
    const wrapped = (receiver: typeof first) => bindReceiver(bound(receiver) as never);

    for (const make of [bound, combined, wrapped]) {
      expect(elementHashCode(make(first))).toBe(elementHashCode(make(first)));
      expect(elementHashCode(make(first))).not.toBe(elementHashCode(make(second)));
    }
  });
});

describe("delegateEquals", () => {
  test("compares multicast delegates entry by entry", () => {
    const a = () => {};
    const b = () => {};

    expect(delegateEquals(delegateAdd(a, b), delegateAdd(a, b))).toBe(true);
    expect(delegateEquals(delegateAdd(a, b), delegateAdd(b, a))).toBe(false);
    expect(delegateEquals(delegateAdd(a, a), a)).toBe(false);
    expect(delegateEquals(a, delegateAdd(a, a))).toBe(false);
  });

  test("null and undefined are equal", () => {
    expect(delegateEquals(null, undefined)).toBe(true);
  });

  test("value equality and the collections compare delegates the same way", () => {
    const target = { run() {} };
    const a = () => {};
    const bound = () => delegateBind(target, target.run);
    const combined = () => delegateAdd(a, bound());

    for (const make of [bound, combined]) {
      const list = new List<() => void>();
      const set = new HashSet<() => void>();
      list.add(make());
      set.add(make());

      expect(equals(make(), make())).toBe(true);
      expect(objectEquals(make(), make())).toBe(true);
      expect(defaultEquals(make(), make())).toBe(true);
      expect(list.contains(make())).toBe(true);
      expect(set.contains(make())).toBe(true);
      expect(set.add(make())).toBe(false);
      expect(list.remove(make())).toBe(true);
    }
  });
});

describe("event simulation (full round-trip)", () => {
  test("simulates a C# event with add/remove/invoke", () => {
    const log: string[] = [];

    // Simulates: event EventHandler<string>? OnMessage;
    let onMessage: ((sender: unknown, msg: string) => void) | null = null;

    // += handler1
    const handler1 = (_: unknown, msg: string) => log.push(`H1:${msg}`);
    onMessage = delegateAdd(onMessage, handler1);

    // += handler2
    const handler2 = (_: unknown, msg: string) => log.push(`H2:${msg}`);
    onMessage = delegateAdd(onMessage, handler2);

    // Invoke
    onMessage?.(null, "hello");
    expect(log).toEqual(["H1:hello", "H2:hello"]);

    // -= handler1
    log.length = 0;
    onMessage = delegateRemove(onMessage, handler1);
    onMessage?.(null, "world");
    expect(log).toEqual(["H2:world"]);

    // -= handler2 (last one)
    onMessage = delegateRemove(onMessage, handler2);
    expect(onMessage).toBeNull();
  });
});
