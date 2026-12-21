/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";

export const UBaseH$runtimeType: ClassType<UBaseH> = {
  kind: "class",
  name: "UBaseH",
  fullName: "SampleJsonContracts.UBaseH",
  namespace: "SampleJsonContracts",
  get ctor() {
    return UBaseH;
  },
  interfaces: [],
  typeParameters: [],
  isAbstract: true,
  isValueType: false,
  test: (v: unknown): v is UBaseH => v instanceof UBaseH,
};

export abstract class UBaseH {
  static readonly $typeName: string = "SampleJsonContracts.UBaseH";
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

  with(overrides?: Partial<UBaseH>): UBaseH {
    return copyRecordWith<UBaseH>(this, overrides);
  }

  protected $printMembers(): string {
    return `A = ${this.a}`;
  }

  toString(): string {
    return `UBaseH { ${this.$printMembers()} }`;
  }
}
