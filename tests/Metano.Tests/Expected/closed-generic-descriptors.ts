// boxes/box.ts
import type { ClassType } from "metano-runtime";

export const Box$runtimeType: ClassType<Box<unknown>> = {
  kind: "class",
  name: "Box`1",
  fullName: "Boxes.Box`1",
  namespace: "Boxes",
  get ctor() { return Box; },
  interfaces: [],
  typeParameters: ["T"],
  isAbstract: false,
  isValueType: false,
  create: () => new Box(),
  test: (v: unknown): v is Box<unknown> => v instanceof Box,
};

export class Box<T> {
  static readonly $typeName: string = "Boxes.Box`1";
  declare value: T | null;

  constructor() {
    this.value = null;
  }

  static get $runtimeType(): ClassType<Box<unknown>> {
    return Box$runtimeType;
  }
}

// boxes/cell.ts
import { HashCode, defaultEquals, type ClassType, type RuntimeType } from "metano-runtime";

export const Cell$runtimeType: ClassType<Cell<unknown>> = {
  kind: "class",
  name: "Cell`1",
  fullName: "Boxes.Cell`1",
  namespace: "Boxes",
  get ctor() { return Cell; },
  interfaces: [],
  typeParameters: ["T"],
  isAbstract: false,
  isValueType: true,
  default: (typeArguments) => Cell.$default(typeArguments as readonly [RuntimeType<unknown>] | undefined),
  create: (typeArguments) => Cell.$default(typeArguments as readonly [RuntimeType<unknown>] | undefined),
  test: (v: unknown): v is Cell<unknown> => v instanceof Cell,
};

export class Cell<T> {
  static readonly $typeName: string = "Boxes.Cell`1";
  declare readonly value: T;

  constructor() {
    this.value = undefined!;
  }

  static get $runtimeType(): ClassType<Cell<unknown>> {
    return Cell$runtimeType;
  }

  equals(other: any): boolean {
    return other != null && Object.getPrototypeOf(other) === Object.getPrototypeOf(this) && defaultEquals(this.value, other.value);
  }

  hashCode(): number {
    const hc = new HashCode();
    hc.add(this.value);

    return hc.toHashCode();
  }

  static $default<T>($typeArgs?: readonly [RuntimeType<T>]): Cell<T> {
    return Object.assign(Object.create(Cell.prototype), { value: ($typeArgs?.[0]?.default?.() ?? null) });
  }
}

// boxes/gift.ts
import type { ClassType } from "metano-runtime";

export const Gift$runtimeType: ClassType<Gift> = {
  kind: "class",
  name: "Gift",
  fullName: "Boxes.Gift",
  namespace: "Boxes",
  get ctor() { return Gift; },
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  create: () => new Gift(),
  test: (v: unknown): v is Gift => v instanceof Gift,
};

export class Gift {
  static readonly $typeName: string = "Boxes.Gift";

  static get $runtimeType(): ClassType<Gift> {
    return Gift$runtimeType;
  }
}

// boxes/index.ts
export { Box, Box$runtimeType } from "./box.js";
export { Cell, Cell$runtimeType } from "./cell.js";
export { Gift, Gift$runtimeType } from "./gift.js";
export { Pair, Pair$runtimeType } from "./pair.js";
export { Probe } from "./probe.js";

// boxes/pair.ts
import type { ClassType } from "metano-runtime";

export const Pair$runtimeType: ClassType<Pair<unknown, unknown>> = {
  kind: "class",
  name: "Pair`2",
  fullName: "Boxes.Pair`2",
  namespace: "Boxes",
  get ctor() { return Pair; },
  interfaces: [],
  typeParameters: ["TFirst", "TSecond"],
  isAbstract: false,
  isValueType: false,
  create: () => new Pair(),
  test: (v: unknown): v is Pair<unknown, unknown> => v instanceof Pair,
};

export class Pair<TFirst, TSecond> {
  static readonly $typeName: string = "Boxes.Pair`2";
  declare first: TFirst | null;
  declare second: TSecond | null;

  constructor() {
    this.first = null;
    this.second = null;
  }

  static get $runtimeType(): ClassType<Pair<unknown, unknown>> {
    return Pair$runtimeType;
  }
}

// boxes/probe.ts
import { DecimalType, Int32Type, StringType, castTo, getRuntimeType, specialize, type RuntimeType } from "metano-runtime";
import { Box, Box$runtimeType } from "./box.js";
import { Cell$runtimeType, type Cell } from "./cell.js";
import { Gift$runtimeType } from "./gift.js";
import { Pair$runtimeType } from "./pair.js";

export class Probe {
  static readonly $typeName: string = "Boxes.Probe";

  private constructor() { }

  static ofInt(): RuntimeType {
    return specialize(Box$runtimeType, [Int32Type]);
  }

  static ofNested(): RuntimeType {
    return specialize(Box$runtimeType, [specialize(Box$runtimeType, [StringType])]);
  }

  static ofPair(): RuntimeType {
    return specialize(Pair$runtimeType, [Gift$runtimeType, DecimalType]);
  }

  static nameOf(): string {
    return specialize(Box$runtimeType, [Int32Type]).name;
  }

  static ofCell(c: Cell<number>): RuntimeType {
    return specialize(Cell$runtimeType, [Int32Type]);
  }

  static ofOpenCell<T>(c: Cell<T>): RuntimeType {
    return getRuntimeType(c);
  }

  static toBox(o: Object): Box<number> {
    return castTo<Box<number>>(o, Box);
  }

  static asBox(o: Object): Box<number> | null {
    return o instanceof Box ? o : null;
  }
}
