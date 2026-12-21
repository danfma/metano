/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import type { ClassType } from "metano-runtime";

export abstract class OBase {
  static readonly $typeName: string = "SampleJsonContracts.OBase";
  declare readonly base: number;
  abstract readonly name: string;

  constructor() {
    this.base = 0;
  }
}

export const OBase$runtimeType: ClassType<OBase> = {
  kind: "class",
  name: "OBase",
  fullName: "SampleJsonContracts.OBase",
  namespace: "SampleJsonContracts",
  ctor: OBase,
  interfaces: [],
  typeParameters: [],
  isAbstract: true,
  isValueType: false,
  test: (v: unknown): v is OBase => v instanceof OBase,
};
