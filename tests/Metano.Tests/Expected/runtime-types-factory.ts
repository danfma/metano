// geometry/blob.ts
export class Blob {
  static readonly $typeName: string = "Geometry.Blob";

  get size(): number {
    return 1;
  }
}

// geometry/circle.ts
import type { ClassType } from "metano-runtime";
import { IHasArea$runtimeType, type IHasArea } from "./i-has-area.js";
import { Shape, Shape$runtimeType } from "./shape.js";

export const Circle$runtimeType: ClassType<Circle> = {
  kind: "class",
  name: "Circle",
  fullName: "Geometry.Circle",
  namespace: "Geometry",
  get ctor() { return Circle; },
  base: () => Shape$runtimeType,
  interfaces: [
    () => IHasArea$runtimeType,
  ],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  create: () => new Circle(),
  test: (v: unknown): v is Circle => v instanceof Circle,
};

export class Circle extends Shape implements IHasArea {
  static override readonly $typeName: string = "Geometry.Circle";
  static readonly $interfaces: readonly string[] = ["Geometry.IHasArea"];

  constructor() {
    super();
  }

  static override get $runtimeType(): ClassType<Circle> {
    return Circle$runtimeType;
  }

  get area(): number {
    return 3;
  }
}

// geometry/i-has-area.ts
import { implementsInterface, type InterfaceType } from "metano-runtime";

export interface IHasArea {
  readonly area: number;
}

export const IHasArea$runtimeType: InterfaceType<IHasArea> = {
  kind: "interface",
  name: "IHasArea",
  fullName: "Geometry.IHasArea",
  namespace: "Geometry",
  baseInterfaces: [],
  plainImplementers: [],
  test: (v: unknown): v is IHasArea => implementsInterface(v, IHasArea$runtimeType),
};

// geometry/index.ts
export { Blob } from "./blob.js";
export { Circle, Circle$runtimeType } from "./circle.js";
export { IHasArea$runtimeType } from "./i-has-area.js";
export type { IHasArea } from "./i-has-area.js";
export { Program } from "./program.js";
export { Shape, Shape$runtimeType } from "./shape.js";
export { Shapes } from "./shapes.js";
export { Square, Square$runtimeType } from "./square.js";

// geometry/program.ts
import { castTo, formatBoolean, getRuntimeType, isType } from "metano-runtime";
import { Circle, Circle$runtimeType } from "./circle.js";
import { IHasArea$runtimeType } from "./i-has-area.js";
import type { Shape } from "./shape.js";
import { Shapes } from "./shapes.js";
import { Square } from "./square.js";

export class Program {
  static readonly $typeName: string = "Geometry.Program";

  private constructor() { }

  static describe(kind: string): string {
    let $s;
    const s = Shapes.create(kind);
    const n = getRuntimeType(s).name;
    const same = getRuntimeType(s) === Circle$runtimeType;
    const a = isType(s, IHasArea$runtimeType);
    const c = s instanceof Circle ? s : null;
    const k = ($s = s, $s instanceof Circle ? 1 : $s instanceof Square ? 2 : 0);

    return `${n ?? ""} ${formatBoolean(same)} ${formatBoolean(a)} ${formatBoolean(c != null)} ${k}`;
  }

  static areaOf(s: Shape): number {
    return castTo<Circle>(s, Circle).area;
  }
}

// geometry/shape.ts
import type { ClassType } from "metano-runtime";

export const Shape$runtimeType: ClassType<Shape> = {
  kind: "class",
  name: "Shape",
  fullName: "Geometry.Shape",
  namespace: "Geometry",
  get ctor() { return Shape; },
  interfaces: [],
  typeParameters: [],
  isAbstract: true,
  isValueType: false,
  test: (v: unknown): v is Shape => v instanceof Shape,
};

export abstract class Shape {
  static readonly $typeName: string = "Geometry.Shape";

  static get $runtimeType(): ClassType<Shape> {
    return Shape$runtimeType;
  }
}

// geometry/shapes.ts
import { Circle } from "./circle.js";
import type { Shape } from "./shape.js";
import { Square } from "./square.js";

export class Shapes {
  static readonly $typeName: string = "Geometry.Shapes";

  private constructor() { }

  static create(kind: string): Shape {
    return kind === "c" ? new Circle() : new Square();
  }
}

// geometry/square.ts
import type { ClassType } from "metano-runtime";
import { Shape, Shape$runtimeType } from "./shape.js";

export const Square$runtimeType: ClassType<Square> = {
  kind: "class",
  name: "Square",
  fullName: "Geometry.Square",
  namespace: "Geometry",
  get ctor() { return Square; },
  base: () => Shape$runtimeType,
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  create: () => new Square(),
  test: (v: unknown): v is Square => v instanceof Square,
};

export class Square extends Shape {
  static override readonly $typeName: string = "Geometry.Square";

  constructor() {
    super();
  }

  static override get $runtimeType(): ClassType<Square> {
    return Square$runtimeType;
  }
}
