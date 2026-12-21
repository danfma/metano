/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import type { ClassType } from "metano-runtime";

export const SetClass$runtimeType: ClassType<SetClass> = {
  kind: "class",
  name: "SetClass",
  fullName: "SampleJsonContracts.SetClass",
  namespace: "SampleJsonContracts",
  get ctor() {
    return SetClass;
  },
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  create: () => new SetClass(),
  test: (v: unknown): v is SetClass => v instanceof SetClass,
};

export class SetClass {
  static readonly $typeName: string = "SampleJsonContracts.SetClass";
  declare readonly n: number;
  declare count: number;

  constructor() {
    this.n = 0;
    this.count = 5;
  }
}
