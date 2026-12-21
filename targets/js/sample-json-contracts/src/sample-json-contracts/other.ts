/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import {
  HashCode,
  copyRecordWith,
  formatDouble,
  valueEquals,
  type ClassType,
} from "metano-runtime";
import { IShape$runtimeType, type IShape } from "./i-shape.js";

export const Other$runtimeType: ClassType<Other> = {
  kind: "class",
  name: "Other",
  fullName: "SampleJsonContracts.Other",
  namespace: "SampleJsonContracts",
  get ctor() {
    return Other;
  },
  interfaces: [() => IShape$runtimeType],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is Other => v instanceof Other,
};

export class Other implements IShape {
  static readonly $typeName: string = "SampleJsonContracts.Other";
  static readonly $interfaces: readonly string[] = ["SampleJsonContracts.IShape"];
  declare readonly side: number;

  constructor(side: number) {
    this.side = side;
  }

  equals(other: any): boolean {
    return (
      other != null &&
      Object.getPrototypeOf(other) === Object.getPrototypeOf(this) &&
      valueEquals(this.side, other.side)
    );
  }

  hashCode(): number {
    const hc = new HashCode();
    hc.add(this.side);

    return hc.toHashCode();
  }

  with(overrides?: Partial<Other>): Other {
    return copyRecordWith<Other>(this, overrides);
  }

  toString(): string {
    return `Other { Side = ${formatDouble(this.side)} }`;
  }
}
