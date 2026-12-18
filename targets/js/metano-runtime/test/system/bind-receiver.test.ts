import { describe, expect, test } from "bun:test";
import { bindReceiver } from "#/system/bind-receiver.ts";
import { delegateAdd, delegateRemove } from "#/system/delegates.ts";

describe("bindReceiver", () => {
  test("passes the runtime this as the first argument", () => {
    const receiver = { name: "button" };
    const bound = bindReceiver((self: typeof receiver, suffix: string) => self.name + suffix);

    expect(bound.call(receiver, "!")).toBe("button!");
  });

  test("wrapping one function again yields the same delegate, so it can be removed", () => {
    const listener = (_: object) => {};
    const other = () => {};
    const combined = delegateAdd(bindReceiver(listener), other);

    expect(bindReceiver(listener)).toBe(bindReceiver(listener));
    expect(delegateRemove(combined, bindReceiver(listener))).toBe(other);
  });
});
