/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { isType, type ClassType, type RuntimeType } from "metano-runtime";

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
  slot: "$typeArguments$TypedBox",
  isAbstract: false,
  isValueType: false,
  create: (typeArguments) =>
    new TypedBox(typeArguments as readonly [RuntimeType<unknown>] | undefined),
  test: (v: unknown): v is TypedBox<unknown> => v instanceof TypedBox,
};

export class TypedBox<T> {
  static readonly $typeName: string = "SampleRuntimeTypes.Shapes.TypedBox`1";
  declare readonly $typeArguments$TypedBox: readonly [RuntimeType<T>];

  constructor($typeArgs?: readonly [RuntimeType<T>]) {
    Object.defineProperty(this, "$typeArguments$TypedBox", { value: $typeArgs, enumerable: false });
  }

  static get $runtimeType(): ClassType<TypedBox<unknown>> {
    return TypedBox$runtimeType;
  }

  matches(value: Object): boolean {
    return isType(value, this.$typeArguments$TypedBox[0]);
  }
}
