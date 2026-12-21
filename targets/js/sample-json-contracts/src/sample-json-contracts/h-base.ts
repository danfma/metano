/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";

export const HBase$runtimeType: ClassType<HBase> = {
  kind: "class",
  name: "HBase",
  fullName: "SampleJsonContracts.HBase",
  namespace: "SampleJsonContracts",
  get ctor() {
    return HBase;
  },
  interfaces: [],
  typeParameters: [],
  isAbstract: true,
  isValueType: false,
  test: (v: unknown): v is HBase => v instanceof HBase,
};

export abstract class HBase {
  static readonly $typeName: string = "SampleJsonContracts.HBase";
  declare readonly a: number;

  constructor(a: number) {
    this.a = a;
  }

  equals(other: any): boolean {
    return (
      other != null &&
      Object.getPrototypeOf(other) === Object.getPrototypeOf(this) &&
      this.a === other.a
    );
  }

  hashCode(): number {
    const hc = new HashCode();
    hc.add(this.a);

    return hc.toHashCode();
  }

  with(overrides?: Partial<HBase>): HBase {
    return copyRecordWith<HBase>(this, overrides);
  }

  protected $printMembers(): string {
    return `A = ${this.a}`;
  }

  toString(): string {
    return `HBase { ${this.$printMembers()} }`;
  }
}
