/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";

export const SBase$runtimeType: ClassType<SBase> = {
  kind: "class",
  name: "SBase",
  fullName: "SampleJsonContracts.SBase",
  namespace: "SampleJsonContracts",
  get ctor() {
    return SBase;
  },
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is SBase => v instanceof SBase,
};

export class SBase {
  static readonly $typeName: string = "SampleJsonContracts.SBase";
  declare readonly v: number;

  constructor(v: number) {
    this.v = v;
  }

  equals(other: any): boolean {
    return (
      other != null &&
      Object.getPrototypeOf(other) === Object.getPrototypeOf(this) &&
      this.v === other.v
    );
  }

  hashCode(): number {
    const hc = new HashCode();
    hc.add(this.v);

    return hc.toHashCode();
  }

  with(overrides?: Partial<SBase>): SBase {
    return copyRecordWith<SBase>(this, overrides);
  }

  protected $printMembers(): string {
    return `V = ${this.v}`;
  }

  toString(): string {
    return `SBase { ${this.$printMembers()} }`;
  }
}
