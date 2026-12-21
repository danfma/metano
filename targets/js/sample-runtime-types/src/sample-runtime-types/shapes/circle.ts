/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import type { ClassType } from "metano-runtime";
import { IHasArea$runtimeType, type IHasArea } from "./i-has-area.js";
import { Shape, Shape$runtimeType } from "./shape.js";

export const Circle$runtimeType: ClassType<Circle> = {
  kind: "class",
  name: "Circle",
  fullName: "SampleRuntimeTypes.Shapes.Circle",
  namespace: "SampleRuntimeTypes.Shapes",
  get ctor() {
    return Circle;
  },
  base: () => Shape$runtimeType,
  interfaces: [() => IHasArea$runtimeType],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  create: () => new Circle(),
  test: (v: unknown): v is Circle => v instanceof Circle,
};

export class Circle extends Shape implements IHasArea {
  static override readonly $typeName: string = "SampleRuntimeTypes.Shapes.Circle";
  static readonly $interfaces: readonly string[] = ["SampleRuntimeTypes.Shapes.IHasArea"];
  declare readonly radius: number;

  constructor() {
    super();
    this.radius = 1;
  }

  static override get $runtimeType(): ClassType<Circle> {
    return Circle$runtimeType;
  }

  get area(): number {
    return 3 * this.radius * this.radius;
  }
}
