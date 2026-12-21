/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import {
  HashCode,
  copyRecordWith,
  formatSingle,
  valueEquals,
  type ClassType,
} from "metano-runtime";

export const SingleBox$runtimeType: ClassType<SingleBox> = {
  kind: "class",
  name: "SingleBox",
  fullName: "SampleJsonContracts.SingleBox",
  namespace: "SampleJsonContracts",
  get ctor() {
    return SingleBox;
  },
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is SingleBox => v instanceof SingleBox,
};

export class SingleBox {
  static readonly $typeName: string = "SampleJsonContracts.SingleBox";
  declare readonly f: number;
  declare readonly g: number | null;

  constructor(f: number, g: number | null) {
    this.f = f;
    this.g = g;
  }

  equals(other: any): boolean {
    return (
      other != null &&
      Object.getPrototypeOf(other) === Object.getPrototypeOf(this) &&
      valueEquals(this.f, other.f) &&
      valueEquals(this.g, other.g)
    );
  }

  hashCode(): number {
    const hc = new HashCode();
    hc.add(this.f);
    hc.add(this.g);

    return hc.toHashCode();
  }

  with(overrides?: Partial<SingleBox>): SingleBox {
    return copyRecordWith<SingleBox>(this, overrides);
  }

  toString(): string {
    return `SingleBox { F = ${formatSingle(this.f)}, G = ${formatSingle(this.g)} }`;
  }
}
