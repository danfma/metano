/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";

export const DBase$runtimeType: ClassType<DBase> = {
  kind: "class",
  name: "DBase",
  fullName: "SampleJsonContracts.DBase",
  namespace: "SampleJsonContracts",
  get ctor() {
    return DBase;
  },
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  create: () => new DBase(),
  test: (v: unknown): v is DBase => v instanceof DBase,
};

export class DBase {
  static readonly $typeName: string = "SampleJsonContracts.DBase";

  equals(other: any): boolean {
    return other != null && Object.getPrototypeOf(other) === Object.getPrototypeOf(this);
  }

  hashCode(): number {
    const hc = new HashCode();

    return hc.toHashCode();
  }

  with(overrides?: Partial<DBase>): DBase {
    return copyRecordWith<DBase>(this, overrides);
  }

  protected $printMembers(): string {
    return "";
  }

  toString(): string {
    const members = this.$printMembers();

    return members ? `DBase { ${members} }` : "DBase { }";
  }
}
