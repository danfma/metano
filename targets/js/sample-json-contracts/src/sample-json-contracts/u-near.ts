/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";

export const UNear$runtimeType: ClassType<UNear> = {
  kind: "class",
  name: "UNear",
  fullName: "SampleJsonContracts.UNear",
  namespace: "SampleJsonContracts",
  get ctor() {
    return UNear;
  },
  interfaces: [],
  typeParameters: [],
  isAbstract: true,
  isValueType: false,
  test: (v: unknown): v is UNear => v instanceof UNear,
};

export abstract class UNear {
  static readonly $typeName: string = "SampleJsonContracts.UNear";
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

  with(overrides?: Partial<UNear>): UNear {
    return copyRecordWith<UNear>(this, overrides);
  }

  protected $printMembers(): string {
    return `A = ${this.a}`;
  }

  toString(): string {
    return `UNear { ${this.$printMembers()} }`;
  }
}
