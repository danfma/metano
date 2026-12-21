/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import {
  HashCode,
  copyRecordWith,
  formatDouble,
  valueEquals,
  type ClassType,
} from "metano-runtime";
import { IShape$runtimeType, type IShape } from "./i-shape.js";

export const Sq$runtimeType: ClassType<Sq> = {
  kind: "class",
  name: "Sq",
  fullName: "SampleJsonContracts.Sq",
  namespace: "SampleJsonContracts",
  get ctor() {
    return Sq;
  },
  interfaces: [() => IShape$runtimeType],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is Sq => v instanceof Sq,
};

export class Sq implements IShape {
  static readonly $typeName: string = "SampleJsonContracts.Sq";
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

  with(overrides?: Partial<Sq>): Sq {
    return copyRecordWith<Sq>(this, overrides);
  }

  toString(): string {
    return `Sq { Side = ${formatDouble(this.side)} }`;
  }
}
