import { describe, expect, spyOn, test } from "bun:test";
import { ArgumentOutOfRangeException } from "#/system/exceptions/index.ts";
import { taskDelay, taskDelayTimeSpan } from "#/system/task-delay.ts";
import { timeSpanFromMilliseconds } from "#/system/time-span.ts";

/** Whether the promise settles before a timer scheduled after it fires. */
const settlesSoon = (promise: Promise<void>): Promise<boolean> =>
  Promise.race([
    promise.then(() => true),
    new Promise<boolean>((resolve) => setTimeout(() => resolve(false), 20)),
  ]);

/** Records every timer instead of waiting for it. */
const recordTimers = () => {
  const delays: number[] = [];
  const pending: (() => void)[] = [];

  const spy = spyOn(globalThis, "setTimeout").mockImplementation(((
    run: () => void,
    milliseconds: number,
  ) => {
    delays.push(milliseconds);
    pending.push(run);

    return 0;
  }) as unknown as typeof setTimeout);

  return { delays, fire: () => pending.shift()?.(), restore: () => spy.mockRestore() };
};

describe("taskDelay", () => {
  test("settles at once for zero", async () => {
    expect(await settlesSoon(taskDelay(0))).toBe(true);
  });

  test("settles after the delay", async () => {
    const started = performance.now();

    await taskDelay(30);

    expect(performance.now() - started).toBeGreaterThanOrEqual(25);
  });

  test("never settles for -1, the infinite timeout", async () => {
    expect(await settlesSoon(taskDelay(-1))).toBe(false);
  });

  const millisecondsDelayMessage =
    "The value needs to be either -1 (signifying an infinite timeout), 0 or a positive integer. (Parameter 'millisecondsDelay')";

  test.each([-2, -2147483648])("throws at once for %d", (milliseconds) => {
    expect(() => taskDelay(milliseconds)).toThrow(ArgumentOutOfRangeException);
    expect(() => taskDelay(milliseconds)).toThrow(millisecondsDelayMessage);
  });
});

describe("taskDelayTimeSpan", () => {
  const delayMessage =
    "The value needs to translate in milliseconds to -1 (signifying an infinite timeout), 0, or a positive integer less than or equal to the maximum allowed timer duration. (Parameter 'delay')";

  test.each([0, -0.5])("settles at once for %d milliseconds", async (milliseconds) => {
    expect(await settlesSoon(taskDelayTimeSpan(timeSpanFromMilliseconds(milliseconds)))).toBe(true);
  });

  test.each([-1, -1.9])("never settles for %d milliseconds", async (milliseconds) => {
    expect(await settlesSoon(taskDelayTimeSpan(timeSpanFromMilliseconds(milliseconds)))).toBe(false);
  });

  test.each([-2, 4_294_967_295])("throws at once for %d milliseconds", (milliseconds) => {
    const delay = timeSpanFromMilliseconds(milliseconds);

    expect(() => taskDelayTimeSpan(delay)).toThrow(ArgumentOutOfRangeException);
    expect(() => taskDelayTimeSpan(delay)).toThrow(delayMessage);
  });

  test("waits longer than one timer can hold in consecutive timers", async () => {
    const longestTimeout = 2_147_483_647;
    const timers = recordTimers();

    try {
      const delayed = taskDelayTimeSpan(timeSpanFromMilliseconds(longestTimeout + 5));

      timers.fire();

      expect(Bun.peek.status(delayed)).toBe("pending");

      timers.fire();
      await delayed;

      expect(timers.delays).toEqual([longestTimeout, 5]);
    } finally {
      timers.restore();
    }
  });
});
