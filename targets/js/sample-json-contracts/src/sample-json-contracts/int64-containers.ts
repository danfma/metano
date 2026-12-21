/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";
import type { Dictionary } from "metano-runtime/system/collections";

export const Int64Containers$runtimeType: ClassType<Int64Containers> = {
  kind: "class",
  name: "Int64Containers",
  fullName: "SampleJsonContracts.Int64Containers",
  namespace: "SampleJsonContracts",
  get ctor() {
    return Int64Containers;
  },
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is Int64Containers => v instanceof Int64Containers,
};

export class Int64Containers {
  static readonly $typeName: string = "SampleJsonContracts.Int64Containers";
  declare readonly values: bigint[];
  declare readonly byName: Dictionary<bigint, string>;
  declare readonly byMask: Dictionary<bigint, string>;

  constructor(
    values: bigint[],
    byName: Dictionary<bigint, string>,
    byMask: Dictionary<bigint, string>,
  ) {
    this.values = values;
    this.byName = byName;
    this.byMask = byMask;
  }

  equals(other: any): boolean {
    return (
      other != null &&
      Object.getPrototypeOf(other) === Object.getPrototypeOf(this) &&
      this.values === other.values &&
      this.byName === other.byName &&
      this.byMask === other.byMask
    );
  }

  hashCode(): number {
    const hc = new HashCode();
    hc.add(this.values);
    hc.add(this.byName);
    hc.add(this.byMask);

    return hc.toHashCode();
  }

  with(overrides?: Partial<Int64Containers>): Int64Containers {
    return copyRecordWith<Int64Containers>(this, overrides);
  }

  toString(): string {
    return `Int64Containers { Values = ${this.values}, ByName = ${this.byName}, ByMask = ${this.byMask} }`;
  }
}
