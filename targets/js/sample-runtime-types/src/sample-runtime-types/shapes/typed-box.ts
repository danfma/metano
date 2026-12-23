/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import {
  isType,
  specializeClass,
  typeArgumentOf,
  type ClassType,
  type RuntimeType,
} from "metano-runtime";

export const TypedBox$runtimeType: ClassType<TypedBox<unknown>> = {
  kind: "class",
  name: "TypedBox`1",
  fullName: "SampleRuntimeTypes.Shapes.TypedBox`1",
  namespace: "SampleRuntimeTypes.Shapes",
  get ctor() {
    return TypedBox;
  },
  interfaces: [],
  typeParameters: ["T"],
  carriesTypeArguments: true,
  isAbstract: false,
  isValueType: false,
  create: (typeArguments) =>
    new (specializeClass(TypedBox, typeArguments as readonly [RuntimeType<unknown>] | undefined))(),
  test: (v: unknown): v is TypedBox<unknown> => v instanceof TypedBox,
};

export class TypedBox<T> {
  static readonly $typeName: string = "SampleRuntimeTypes.Shapes.TypedBox`1";

  static get $runtimeType(): ClassType<TypedBox<unknown>> {
    return TypedBox$runtimeType;
  }

  matches(value: Object): boolean {
    return isType(value, typeArgumentOf<T>(this, TypedBox, 0));
  }
}
