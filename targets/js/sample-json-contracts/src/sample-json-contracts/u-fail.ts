/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";

export const UFail$runtimeType: ClassType<UFail> = {
  kind: "class",
  name: "UFail",
  fullName: "SampleJsonContracts.UFail",
  namespace: "SampleJsonContracts",
  get ctor() {
    return UFail;
  },
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  create: () => new UFail(),
  test: (v: unknown): v is UFail => v instanceof UFail,
};

export class UFail {
  static readonly $typeName: string = "SampleJsonContracts.UFail";

  equals(other: any): boolean {
    return other != null && Object.getPrototypeOf(other) === Object.getPrototypeOf(this);
  }

  hashCode(): number {
    const hc = new HashCode();

    return hc.toHashCode();
  }

  with(overrides?: Partial<UFail>): UFail {
    return copyRecordWith<UFail>(this, overrides);
  }

  protected $printMembers(): string {
    return "";
  }

  toString(): string {
    const members = this.$printMembers();

    return members ? `UFail { ${members} }` : "UFail { }";
  }
}
