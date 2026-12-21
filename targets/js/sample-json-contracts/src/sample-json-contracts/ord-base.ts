/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";

export const OrdBase$runtimeType: ClassType<OrdBase> = {
  kind: "class",
  name: "OrdBase",
  fullName: "SampleJsonContracts.OrdBase",
  namespace: "SampleJsonContracts",
  get ctor() {
    return OrdBase;
  },
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is OrdBase => v instanceof OrdBase,
};

export class OrdBase {
  static readonly $typeName: string = "SampleJsonContracts.OrdBase";
  declare readonly second: number;
  declare readonly first: number;
  declare readonly third: number;

  constructor(second: number, first: number, third: number) {
    this.second = second;
    this.first = first;
    this.third = third;
  }

  equals(other: any): boolean {
    return (
      other != null &&
      Object.getPrototypeOf(other) === Object.getPrototypeOf(this) &&
      this.second === other.second &&
      this.first === other.first &&
      this.third === other.third
    );
  }

  hashCode(): number {
    const hc = new HashCode();
    hc.add(this.second);
    hc.add(this.first);
    hc.add(this.third);

    return hc.toHashCode();
  }

  with(overrides?: Partial<OrdBase>): OrdBase {
    return copyRecordWith<OrdBase>(this, overrides);
  }

  toString(): string {
    return `OrdBase { Second = ${this.second}, First = ${this.first}, Third = ${this.third} }`;
  }
}
