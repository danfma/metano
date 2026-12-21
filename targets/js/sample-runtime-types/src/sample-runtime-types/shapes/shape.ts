/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import type { ClassType } from "metano-runtime";

export abstract class Shape {
  static readonly $typeName: string = "SampleRuntimeTypes.Shapes.Shape";

  static get $runtimeType(): ClassType<Shape> {
    return Shape$runtimeType;
  }
}

export const Shape$runtimeType: ClassType<Shape> = {
  kind: "class",
  name: "Shape",
  fullName: "SampleRuntimeTypes.Shapes.Shape",
  namespace: "SampleRuntimeTypes.Shapes",
  ctor: Shape,
  interfaces: [],
  typeParameters: [],
  isAbstract: true,
  isValueType: false,
  test: (v: unknown): v is Shape => v instanceof Shape,
};
