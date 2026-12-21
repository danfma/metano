/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";
import type { List } from "metano-runtime/system/collections";

export const Blob$runtimeType: ClassType<Blob> = {
  kind: "class",
  name: "Blob",
  fullName: "SampleJsonContracts.Blob",
  namespace: "SampleJsonContracts",
  get ctor() {
    return Blob;
  },
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is Blob => v instanceof Blob,
};

export class Blob {
  static readonly $typeName: string = "SampleJsonContracts.Blob";
  declare readonly data: number[];
  declare readonly maybe: number[] | null;
  declare readonly numbers: List<number>;

  constructor(data: number[], maybe: number[] | null, numbers: List<number>) {
    this.data = data;
    this.maybe = maybe;
    this.numbers = numbers;
  }

  equals(other: any): boolean {
    return (
      other != null &&
      Object.getPrototypeOf(other) === Object.getPrototypeOf(this) &&
      this.data === other.data &&
      this.maybe === other.maybe &&
      this.numbers === other.numbers
    );
  }

  hashCode(): number {
    const hc = new HashCode();
    hc.add(this.data);
    hc.add(this.maybe);
    hc.add(this.numbers);

    return hc.toHashCode();
  }

  with(overrides?: Partial<Blob>): Blob {
    return copyRecordWith<Blob>(this, overrides);
  }

  toString(): string {
    return `Blob { Data = ${this.data}, Maybe = ${this.maybe ?? ""}, Numbers = ${this.numbers} }`;
  }
}
