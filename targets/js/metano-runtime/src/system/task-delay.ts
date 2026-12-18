import type { Temporal } from "@js-temporal/polyfill";
import { ArgumentOutOfRangeException } from "./exceptions/index.ts";
import { durationTicks } from "./temporal-helpers.ts";

const TICKS_PER_MILLISECOND = 10_000n;

/** `Timeout.Infinite`: the delay that never elapses. */
const INFINITE_DELAY = -1;

/** The longest delay a .NET timer accepts: `uint.MaxValue - 1` milliseconds. */
const LONGEST_DOTNET_TIMER_DELAY = 4_294_967_294;

/** The longest delay one `setTimeout` keeps; it fires a longer one at once. */
const LONGEST_SET_TIMEOUT_DELAY = 2_147_483_647;

const MILLISECONDS_MESSAGE =
  "The value needs to be either -1 (signifying an infinite timeout), 0 or a positive integer.";

const TIME_SPAN_MESSAGE =
  "The value needs to translate in milliseconds to -1 (signifying an infinite timeout), 0, " +
  "or a positive integer less than or equal to the maximum allowed timer duration.";

/** `Task.Delay(millisecondsDelay)`. As on .NET, a delay it rejects throws at the call. */
export function taskDelay(millisecondsDelay: number): Promise<void> {
  if (millisecondsDelay < INFINITE_DELAY) {
    throw new ArgumentOutOfRangeException("millisecondsDelay", null, MILLISECONDS_MESSAGE);
  }

  return settleAfter(millisecondsDelay);
}

/** `Task.Delay(delay)`: the `TimeSpan` counts in whole milliseconds, truncated toward zero. */
export function taskDelayTimeSpan(delay: Temporal.Duration): Promise<void> {
  const milliseconds = Number(durationTicks(delay) / TICKS_PER_MILLISECOND);

  if (milliseconds < INFINITE_DELAY || milliseconds > LONGEST_DOTNET_TIMER_DELAY) {
    throw new ArgumentOutOfRangeException("delay", null, TIME_SPAN_MESSAGE);
  }

  return settleAfter(milliseconds);
}

/** The task of an accepted delay. */
function settleAfter(milliseconds: number): Promise<void> {
  if (milliseconds === INFINITE_DELAY) {
    return new Promise<void>(() => undefined);
  }

  if (milliseconds === 0) {
    return Promise.resolve();
  }

  return new Promise<void>((resolve) => schedule(milliseconds, resolve));
}

/** Waits `milliseconds`, in consecutive timers when one cannot hold them. */
function schedule(milliseconds: number, done: () => void): void {
  const slice = Math.min(milliseconds, LONGEST_SET_TIMEOUT_DELAY);
  const next = () => (slice === milliseconds ? done() : schedule(milliseconds - slice, done));

  setTimeout(next, slice);
}
