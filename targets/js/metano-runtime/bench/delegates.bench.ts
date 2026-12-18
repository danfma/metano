/**
 * Delegate costs (issue #810) against the runtime before FR-124
 * (`legacy-delegates.ts`), over the checked dist. Reports the median of 11 timed
 * runs after 5 warm-up runs.
 *
 * - `subscribe + unsubscribe N`: N handlers added, then removed in subscription
 *   order, the shape of views that subscribe on mount and leave in order. With
 *   `method groups`, each handler is a method group, evaluated again to remove it
 *   (before FR-124, one `.bind` kept and removed by identity).
 * - `tear-off`: one method group, against the plain `.bind` generated code used
 *   before.
 * - `invoke`: one call of a multicast delegate.
 *
 * Usage: `bun run bench:delegates` (Bun) / `bun run bench:delegates:node` (Node.js)
 */
import { delegateAdd, delegateBind, delegateRemove } from "../dist/system/delegates.js";
import * as legacy from "./legacy-delegates.ts";

const WARMUP_RUNS = 5;
const TIMED_RUNS = 11;
const TEAR_OFFS = 100_000;
const INVOCATIONS = 1_000_000;

type Handler = (value: number) => number;

type Delegates = {
  add(target: Handler | null, handler: Handler): Handler | null;
  remove(source: Handler | null, handler: Handler): Handler | null;
};

const current: Delegates = { add: delegateAdd, remove: delegateRemove };

const previous: Delegates = { add: legacy.delegateAdd, remove: legacy.delegateRemove };

const engine = typeof Bun === "undefined" ? `node ${process.versions.node}` : `bun ${Bun.version}`;

let sink = 0;

function median(values: number[]): number {
  const sorted = [...values].sort((a, b) => a - b);

  return sorted[Math.floor(sorted.length / 2)] as number;
}

function timeMs(run: () => number): number {
  for (let warmup = 0; warmup < WARMUP_RUNS; warmup++) {
    sink += run();
  }

  const times: number[] = [];

  for (let timed = 0; timed < TIMED_RUNS; timed++) {
    const start = performance.now();

    sink += run();
    times.push(performance.now() - start);
  }

  return median(times);
}

function handlersOf(count: number): Handler[] {
  return Array.from({ length: count }, (_, index) => (value: number) => value + index);
}

class Listener {
  hear(value: number): number {
    return value;
  }
}

function methodGroupsOf(listeners: Listener[]): Handler[] {
  return listeners.map((listener) => delegateBind(listener, listener.hear));
}

function subscribeAndUnsubscribe(
  delegates: Delegates,
  handlers: Handler[],
  removals: Handler[] = handlers,
): () => number {
  return () => {
    let event: Handler | null = null;

    for (const handler of handlers) {
      event = delegates.add(event, handler);
    }

    for (const handler of removals) {
      event = delegates.remove(event, handler);
    }

    return event === null ? handlers.length : -1;
  };
}

class Counter {
  count = 1;

  read(): number {
    return this.count;
  }
}

/** One tear-off per receiver; the receivers exist before the clock starts. */
function tearOff(bind: (receiver: Counter) => () => number): () => number {
  const receivers = Array.from({ length: TEAR_OFFS }, () => new Counter());
  const kept = new Array<() => number>(TEAR_OFFS);

  return () => {
    for (let index = 0; index < TEAR_OFFS; index++) {
      kept[index] = bind(receivers[index] as Counter);
    }

    return (kept[TEAR_OFFS - 1] as () => number)();
  };
}

function invoke(delegates: Delegates, count: number): () => number {
  const event = handlersOf(count).reduce<Handler | null>(delegates.add, null) as Handler;

  return () => {
    let total = 0;

    for (let index = 0; index < INVOCATIONS; index++) {
      total += event(index);
    }

    return total;
  };
}

function row(name: string, before: number, after: number, unit: string): void {
  console.log(`| ${name} | ${before.toFixed(2)} ${unit} | ${after.toFixed(2)} ${unit} |`);
}

console.log(`${engine}\n`);
console.log("| case | before FR-124 | now |\n|---|---|---|");

for (const count of [1000, 3000]) {
  const handlers = handlersOf(count);
  const before = timeMs(subscribeAndUnsubscribe(previous, handlers));
  const after = timeMs(subscribeAndUnsubscribe(current, handlers));

  row(`subscribe + unsubscribe ${count}`, before, after, "ms");

  const listeners = Array.from({ length: count }, () => new Listener());
  const bound = listeners.map((listener) => listener.hear.bind(listener));
  const boundBefore = timeMs(subscribeAndUnsubscribe(previous, bound));

  const boundAfter = timeMs(
    subscribeAndUnsubscribe(current, methodGroupsOf(listeners), methodGroupsOf(listeners)),
  );

  row(`subscribe + unsubscribe ${count} method groups`, boundBefore, boundAfter, "ms");
}

const nsPerTearOff = 1e6 / TEAR_OFFS;

row(
  "method group tear-off",
  timeMs(tearOff((receiver) => receiver.read.bind(receiver))) * nsPerTearOff,
  timeMs(tearOff((receiver) => delegateBind(receiver, receiver.read))) * nsPerTearOff,
  "ns",
);

const nsPerCall = 1e6 / INVOCATIONS;

for (const count of [2, 10]) {
  const before = timeMs(invoke(previous, count)) * nsPerCall;
  const after = timeMs(invoke(current, count)) * nsPerCall;

  row(`invoke ${count} entries`, before, after, "ns");
}

if (Number.isNaN(sink)) {
  throw new Error("unreachable: keeps the runs observable");
}
