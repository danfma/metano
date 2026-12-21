/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import type { ClassType } from "metano-runtime";
import { Shape, Shape$runtimeType } from "./shape.js";

export const Square$runtimeType: ClassType<Square> = {
  kind: "class",
  name: "Square",
  fullName: "SampleRuntimeTypes.Shapes.Square",
  namespace: "SampleRuntimeTypes.Shapes",
  get ctor() {
    return Square;
  },
  base: () => Shape$runtimeType,
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  create: () => new Square(),
  test: (v: unknown): v is Square => v instanceof Square,
};

export class Square extends Shape {
  static override readonly $typeName: string = "SampleRuntimeTypes.Shapes.Square";
  declare readonly side: number;

  constructor() {
    super();
    this.side = 1;
  }

  static override get $runtimeType(): ClassType<Square> {
    return Square$runtimeType;
  }
}
