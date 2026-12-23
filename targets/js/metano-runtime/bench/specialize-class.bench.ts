/**
 * Prototype specialization (issue #724) against the per-instance type-argument slot generated
 * code uses today, over the checked dist. Reports the best of 15 timed runs after 5 warm-up
 * runs, and the bytes an instance costs. Each case runs in its own process: a loop shared by
 * several cases goes megamorphic and times that instead.
 *
 * - `construct`: one `new`. `inline` closes the class at each construction, `hoisted` once
 *   before the loop, `two types` alternates two closed types at one site.
 * - `read`: one member read of the class's type argument, at one site that meets instances of
 *   1, 4 or 50 closed types in turn.
 *
 * Usage: `bun run bench:specialize` (Bun) / `bun run bench:specialize:node` (Node.js)
 */
import { spawnSync } from "node:child_process";
import { Int32Type, StringType } from "../dist/system/reflection/primitive-types.js";
import { specializeClass, typeArgumentOf } from "../dist/system/reflection/specialize-class.js";
import type { RuntimeType } from "../dist/system/reflection/runtime-type.js";

const WARMUP_RUNS = 5;
const TIMED_RUNS = 15;
const OPERATIONS = 1_000_000;
const INSTANCES_KEPT = 1024;
const INSTANCES_WEIGHED = 200_000;

const engine = typeof Bun === "undefined" ? `node ${process.versions.node}` : `bun ${Bun.version}`;

const collectGarbage: () => void =
  typeof Bun === "undefined" ? (globalThis.gc ?? (() => {})) : () => Bun.gc(true);

class Plain {
  value = 1;
}

class Slotted {
  declare readonly $typeArguments$Slotted: readonly RuntimeType[];
  value = 1;

  constructor(typeArguments: readonly RuntimeType[]) {
    Object.defineProperty(this, "$typeArguments$Slotted", {
      value: typeArguments,
      enumerable: false,
    });
  }

  itemType(): RuntimeType {
    return this.$typeArguments$Slotted[0] as RuntimeType;
  }
}

class Specialized {
  value = 1;

  itemType(): RuntimeType {
    return typeArgumentOf(this, Specialized, 0);
  }
}

const kept = new Array<object>(INSTANCES_KEPT);

let sink = 0;

/** The best time of one operation, in nanoseconds. */
function nanoseconds(run: (operations: number) => void): number {
  for (let warmup = 0; warmup < WARMUP_RUNS; warmup++) {
    run(OPERATIONS);
  }

  let best = Number.POSITIVE_INFINITY;

  for (let timed = 0; timed < TIMED_RUNS; timed++) {
    const start = performance.now();

    run(OPERATIONS);
    best = Math.min(best, performance.now() - start);
  }

  return (best * 1e6) / OPERATIONS;
}

function construct(create: (index: number) => object): (operations: number) => void {
  return (operations) => {
    for (let index = 0; index < operations; index++) {
      kept[index & (INSTANCES_KEPT - 1)] = create(index);
    }
  };
}

type Reader = { itemType(): RuntimeType };

/** One instance per closed type, `types` of them, read in turn at one site. */
function read(
  types: number,
  create: (type: RuntimeType) => Reader,
): (operations: number) => void {
  const instances = Array.from({ length: types }, (_, position) =>
    create(position === 0 ? Int32Type : { ...Int32Type, name: `Int32_${position}` }),
  );

  return (operations) => {
    let next = 0;

    for (let index = 0; index < operations; index++) {
      sink += (instances[next] as Reader).itemType() === Int32Type ? 1 : 0;
      next = next + 1 === types ? 0 : next + 1;
    }
  };
}

function readCases(types: number): Record<string, () => string> {
  const label = types === 1 ? "1 type" : `${types} types`;

  return {
    [`read, ${label}, slot (Metano < 6)`]: () =>
      inNanoseconds(read(types, (type) => new Slotted([type]))),
    [`read, ${label}, typeArgumentOf`]: () =>
      inNanoseconds(
        read(types, (type) => new (specializeClass(Specialized, [type]))() as Specialized),
      ),
  };
}

function bytesPerInstance(create: () => object): number {
  const instances = new Array<object | undefined>(INSTANCES_WEIGHED).fill(undefined);

  collectGarbage();

  const before = process.memoryUsage().heapUsed;

  for (let index = 0; index < INSTANCES_WEIGHED; index++) {
    instances[index] = create();
  }

  collectGarbage();

  const after = process.memoryUsage().heapUsed;

  sink += instances.length;

  return Math.round((after - before) / INSTANCES_WEIGHED);
}

const Hoisted = specializeClass(Specialized, [Int32Type]);

/** One measurement per case: its value and unit. */
const CASES: Record<string, () => string> = {
  "construct, plain": () => inNanoseconds(construct(() => new Plain())),
  "construct, slot (Metano < 6)": () => inNanoseconds(construct(() => new Slotted([Int32Type]))),
  "construct, specialized inline": () =>
    inNanoseconds(construct(() => new (specializeClass(Specialized, [Int32Type]))())),
  "construct, specialized hoisted": () => inNanoseconds(construct(() => new Hoisted())),
  "construct, specialized two types": () =>
    inNanoseconds(
      construct(
        (index) =>
          new (specializeClass(Specialized, [(index & 1) === 0 ? Int32Type : StringType]))(),
      ),
    ),
  ...readCases(1),
  ...readCases(4),
  ...readCases(50),
  "bytes, plain": () => inBytes(() => new Plain()),
  "bytes, slot (Metano < 6)": () => inBytes(() => new Slotted([Int32Type])),
  "bytes, specialized": () => inBytes(() => new (specializeClass(Specialized, [Int32Type]))()),
};

function inNanoseconds(run: (operations: number) => void): string {
  return `${nanoseconds(run).toFixed(1)} ns`;
}

function inBytes(create: () => object): string {
  return `${bytesPerInstance(create)} B`;
}

function measureEachCase(): void {
  console.log(`${engine}\n`);
  console.log("| case | cost |\n|---|---|");

  for (const name of Object.keys(CASES)) {
    const script = process.argv[1] as string;

    const run = spawnSync(process.execPath, [...process.execArgv, script, name], {
      encoding: "utf8",
    });

    if (run.status !== 0) {
      throw new Error(run.stderr);
    }

    console.log(`| ${name} | ${run.stdout.trim()} |`);
  }
}

const requested = process.argv[2];

if (requested === undefined) {
  measureEachCase();
} else {
  console.log((CASES[requested] as () => string)());
}

if (Number.isNaN(sink) || kept.length === 0) {
  throw new Error("unreachable: keeps the runs observable");
}
