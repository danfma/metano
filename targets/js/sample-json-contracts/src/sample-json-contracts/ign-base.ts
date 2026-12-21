/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";

export const IgnBase$runtimeType: ClassType<IgnBase> = {
  kind: "class",
  name: "IgnBase",
  fullName: "SampleJsonContracts.IgnBase",
  namespace: "SampleJsonContracts",
  get ctor() {
    return IgnBase;
  },
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is IgnBase => v instanceof IgnBase,
};

export class IgnBase {
  static readonly $typeName: string = "SampleJsonContracts.IgnBase";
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

  with(overrides?: Partial<IgnBase>): IgnBase {
    return copyRecordWith<IgnBase>(this, overrides);
  }

  protected $printMembers(): string {
    return `V = ${this.v}`;
  }

  toString(): string {
    return `IgnBase { ${this.$printMembers()} }`;
  }
}
