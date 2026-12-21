/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";
import { IBase, IBase$runtimeType } from "./i-base.js";

export const IS$runtimeType: ClassType<IS> = {
  kind: "class",
  name: "IS",
  fullName: "SampleJsonContracts.IS",
  namespace: "SampleJsonContracts",
  get ctor() {
    return IS;
  },
  base: () => IBase$runtimeType,
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is IS => v instanceof IS,
};

export class IS extends IBase {
  static override readonly $typeName: string = "SampleJsonContracts.IS";
  declare readonly y: number;

  constructor(y: number) {
    super();
    this.y = y;
  }

  override equals(other: any): boolean {
    return super.equals(other) && this.y === other.y;
  }

  override hashCode(): number {
    const hc = new HashCode();
    hc.add(super.hashCode());
    hc.add(this.y);

    return hc.toHashCode();
  }

  override with(overrides?: Partial<IS>): IS {
    return copyRecordWith<IS>(this, overrides);
  }

  protected override $printMembers(): string {
    const base = super.$printMembers?.() ?? "";

    return `${base ? `${base}, ` : ""}Y = ${this.y}`;
  }

  override toString(): string {
    return `IS { ${this.$printMembers()} }`;
  }
}
