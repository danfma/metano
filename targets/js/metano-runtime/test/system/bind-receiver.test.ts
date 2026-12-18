import { describe, expect, test } from "bun:test";
import { bindReceiver } from "#/system/bind-receiver.ts";
import { delegateAdd, delegateBind, delegateEquals, delegateRemove } from "#/system/delegates.ts";

describe("bindReceiver", () => {
  test("passes the runtime this as the first argument", () => {
    const receiver = { name: "button" };
    const bound = bindReceiver((self: typeof receiver, suffix: string) => self.name + suffix);

    expect(bound.call(receiver, "!")).toBe("button!");
  });

  test("two wrappers of one function are equal delegates, so it can be removed", () => {
    const listener = (_: object) => {};
    const other = () => {};
    const combined = delegateAdd(bindReceiver(listener), other);

    expect(bindReceiver(listener)).not.toBe(bindReceiver(listener));
    expect(delegateEquals(bindReceiver(listener), bindReceiver(listener))).toBe(true);
    expect(delegateRemove(combined, bindReceiver(listener))).toBe(other);
  });

  test("a wrapped method group compares by its target and method", () => {
    const view = { click(_: object) {} };
    const wrapped = () => bindReceiver(delegateBind(view, view.click));

    expect(delegateEquals(wrapped(), wrapped())).toBe(true);
    expect(delegateEquals(wrapped(), delegateBind(view, view.click))).toBe(false);
  });
});
