/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";

export const Int64Box$runtimeType: ClassType<Int64Box> = {
  kind: "class",
  name: "Int64Box",
  fullName: "SampleJsonContracts.Int64Box",
  namespace: "SampleJsonContracts",
  get ctor() {
    return Int64Box;
  },
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is Int64Box => v instanceof Int64Box,
};

export class Int64Box {
  static readonly $typeName: string = "SampleJsonContracts.Int64Box";
  declare readonly id: bigint;
  declare readonly mask: bigint;
  declare readonly parent: bigint | null;

  constructor(id: bigint, mask: bigint, parent: bigint | null) {
    this.id = id;
    this.mask = mask;
    this.parent = parent;
  }

  equals(other: any): boolean {
    return (
      other != null &&
      Object.getPrototypeOf(other) === Object.getPrototypeOf(this) &&
      this.id === other.id &&
      this.mask === other.mask &&
      this.parent === other.parent
    );
  }

  hashCode(): number {
    const hc = new HashCode();
    hc.add(this.id);
    hc.add(this.mask);
    hc.add(this.parent);

    return hc.toHashCode();
  }

  with(overrides?: Partial<Int64Box>): Int64Box {
    return copyRecordWith<Int64Box>(this, overrides);
  }

  toString(): string {
    return `Int64Box { Id = ${this.id}, Mask = ${this.mask}, Parent = ${this.parent ?? ""} }`;
  }
}
