/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { publicJsonShape, type ClassType } from "metano-runtime";
import { OBase, OBase$runtimeType } from "./o-base.js";

export const ODer$runtimeType: ClassType<ODer> = {
  kind: "class",
  name: "ODer",
  fullName: "SampleJsonContracts.ODer",
  namespace: "SampleJsonContracts",
  get ctor() {
    return ODer;
  },
  base: () => OBase$runtimeType,
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  create: () => new ODer(),
  test: (v: unknown): v is ODer => v instanceof ODer,
};

export class ODer extends OBase {
  static override readonly $typeName: string = "SampleJsonContracts.ODer";
  declare readonly x: number;
  private declare name$ODer_qoo6r7: string;

  constructor() {
    super();
    this.x = 0;
    this.name$ODer_qoo6r7 = "";
  }

  override get name(): string {
    return this.name$ODer_qoo6r7;
  }

  override set name(value: string) {
    this.name$ODer_qoo6r7 = value;
  }

  toJSON(): unknown {
    return publicJsonShape(this);
  }
}
