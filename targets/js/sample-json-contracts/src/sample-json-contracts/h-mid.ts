/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";
import { HBase, HBase$runtimeType } from "./h-base.js";

export const HMid$runtimeType: ClassType<HMid> = {
  kind: "class",
  name: "HMid",
  fullName: "SampleJsonContracts.HMid",
  namespace: "SampleJsonContracts",
  get ctor() {
    return HMid;
  },
  base: () => HBase$runtimeType,
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is HMid => v instanceof HMid,
};

export class HMid extends HBase {
  static override readonly $typeName: string = "SampleJsonContracts.HMid";
  declare readonly b: number;

  constructor(a: number, b: number) {
    super(a);
    this.b = b;
  }

  override equals(other: any): boolean {
    return super.equals(other) && this.b === other.b;
  }

  override hashCode(): number {
    const hc = new HashCode();
    hc.add(super.hashCode());
    hc.add(this.b);

    return hc.toHashCode();
  }

  override with(overrides?: Partial<HMid>): HMid {
    return copyRecordWith<HMid>(this, overrides);
  }

  protected override $printMembers(): string {
    const base = super.$printMembers?.() ?? "";

    return `${base ? `${base}, ` : ""}B = ${this.b}`;
  }

  override toString(): string {
    return `HMid { ${this.$printMembers()} }`;
  }
}
