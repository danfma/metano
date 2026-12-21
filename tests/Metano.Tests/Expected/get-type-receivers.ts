// receivers/blob.ts
export class Blob {
}

// receivers/circle.ts
import type { ClassType } from "metano-runtime";
import type { IHasArea } from "./i-has-area.js";
import { Shape, Shape$runtimeType } from "./shape.js";

export const Circle$runtimeType: ClassType<Circle> = {
  kind: "class",
  name: "Circle",
  fullName: "Receivers.Circle",
  namespace: "Receivers",
  get ctor() { return Circle; },
  base: () => Shape$runtimeType,
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  create: () => new Circle(),
  test: (v: unknown): v is Circle => v instanceof Circle,
};

export class Circle extends Shape implements IHasArea {
  static override readonly $typeName: string = "Receivers.Circle";

  constructor() {
    super();
  }

  static override get $runtimeType(): ClassType<Circle> {
    return Circle$runtimeType;
  }

  get area(): number {
    return 1;
  }
}

// receivers/color.ts
import { isInt32, type EnumType } from "metano-runtime";

export const Color = {
  Red: 0,
  Green: 1,
} as const;

export type Color = typeof Color[keyof typeof Color];

export const Color$runtimeType: EnumType<Color> = {
  kind: "enum",
  name: "Color",
  fullName: "Receivers.Color",
  namespace: "Receivers",
  values: [0, 1],
  names: ["Red", "Green"],
  isFlags: false,
  default: () => 0,
  test: (v: unknown): v is Color => isInt32(v),
};

// receivers/dto.ts
export interface Dto {
  readonly name: string;
}

// receivers/gadget.ts
import type { ClassType } from "metano-runtime";
import type { IHasArea } from "./i-has-area.js";

export const Gadget$runtimeType: ClassType<Gadget> = {
  kind: "class",
  name: "Gadget",
  fullName: "Receivers.Gadget",
  namespace: "Receivers",
  get ctor() { return Gadget; },
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  create: () => new Gadget(),
  test: (v: unknown): v is Gadget => v instanceof Gadget,
};

export class Gadget implements IHasArea {
  static readonly $typeName: string = "Receivers.Gadget";

  static get $runtimeType(): ClassType<Gadget> {
    return Gadget$runtimeType;
  }

  get area(): number {
    return 2;
  }
}

// receivers/i-has-area.ts
export interface IHasArea {
  readonly area: number;
}

// receivers/index.ts
export { Blob } from "./blob.js";
export { Circle, Circle$runtimeType } from "./circle.js";
export { Color, Color$runtimeType } from "./color.js";
export type { Dto } from "./dto.js";
export { Gadget, Gadget$runtimeType } from "./gadget.js";
export type { IHasArea } from "./i-has-area.js";
export { Point, Point$runtimeType } from "./point.js";
export { Probes } from "./probes.js";
export { Shape, Shape$runtimeType } from "./shape.js";
export { Square, Square$runtimeType } from "./square.js";

// receivers/point.ts
import { HashCode, type ClassType } from "metano-runtime";

export const Point$runtimeType: ClassType<Point> = {
  kind: "class",
  name: "Point",
  fullName: "Receivers.Point",
  namespace: "Receivers",
  get ctor() { return Point; },
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: true,
  default: () => Point.$default(),
  create: () => Point.$default(),
  test: (v: unknown): v is Point => v instanceof Point,
};

export class Point {
  static readonly $typeName: string = "Receivers.Point";
  declare x: number;

  constructor() {
    this.x = 0;
  }

  static get $runtimeType(): ClassType<Point> {
    return Point$runtimeType;
  }

  equals(other: any): boolean {
    return other != null && Object.getPrototypeOf(other) === Object.getPrototypeOf(this) && this.x === other.x;
  }

  hashCode(): number {
    const hc = new HashCode();
    hc.add(this.x);

    return hc.toHashCode();
  }

  static $default(): Point {
    return Object.assign(Object.create(Point.prototype), { x: 0 });
  }
}

// receivers/probes.ts
import { getRuntimeType, Int32Type } from "metano-runtime";
import type { Exception } from "metano-runtime/system/exceptions/exception";
import { Color$runtimeType, type Color } from "./color.js";
import type { IHasArea } from "./i-has-area.js";
import { Point$runtimeType, type Point } from "./point.js";
import type { Shape } from "./shape.js";

export class Probes {
  private constructor() { }

  static ofObject(o: Object): string {
    return getRuntimeType(o).name;
  }

  static ofException(e: Exception): string {
    return getRuntimeType(e).name;
  }

  static ofArea(area: IHasArea): string {
    return getRuntimeType(area).name;
  }

  static ofShape<T extends Shape>(shape: T): string {
    return getRuntimeType(shape).name;
  }

  static ofAnything<T extends {}>(value: T): string {
    return getRuntimeType(value).name;
  }

  static ofPoint(point: Point): string {
    return Point$runtimeType.name;
  }

  static ofColor(color: Color): string {
    return Color$runtimeType.name;
  }

  static ofInt(number: number): string {
    return Int32Type.name;
  }
}

// receivers/shape.ts
import type { ClassType } from "metano-runtime";

export const Shape$runtimeType: ClassType<Shape> = {
  kind: "class",
  name: "Shape",
  fullName: "Receivers.Shape",
  namespace: "Receivers",
  get ctor() { return Shape; },
  interfaces: [],
  typeParameters: [],
  isAbstract: true,
  isValueType: false,
  test: (v: unknown): v is Shape => v instanceof Shape,
};

export abstract class Shape {
  static readonly $typeName: string = "Receivers.Shape";

  static get $runtimeType(): ClassType<Shape> {
    return Shape$runtimeType;
  }
}

// receivers/square.ts
import type { ClassType } from "metano-runtime";
import { Shape, Shape$runtimeType } from "./shape.js";

export const Square$runtimeType: ClassType<Square> = {
  kind: "class",
  name: "Square",
  fullName: "Receivers.Square",
  namespace: "Receivers",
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
  static override readonly $typeName: string = "Receivers.Square";

  constructor() {
    super();
  }

  static override get $runtimeType(): ClassType<Square> {
    return Square$runtimeType;
  }
}
