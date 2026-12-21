/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import {
  HashCode,
  copyRecordWith,
  formatDouble,
  valueEquals,
  type ClassType,
} from "metano-runtime";

export const Clip$runtimeType: ClassType<Clip> = {
  kind: "class",
  name: "Clip",
  fullName: "SampleJsonContracts.Clip",
  namespace: "SampleJsonContracts",
  get ctor() {
    return Clip;
  },
  interfaces: [],
  typeParameters: [],
  isAbstract: true,
  isValueType: false,
  test: (v: unknown): v is Clip => v instanceof Clip,
};

export abstract class Clip {
  static readonly $typeName: string = "SampleJsonContracts.Clip";
  declare readonly seconds: number;

  constructor(seconds: number) {
    this.seconds = seconds;
  }

  equals(other: any): boolean {
    return (
      other != null &&
      Object.getPrototypeOf(other) === Object.getPrototypeOf(this) &&
      valueEquals(this.seconds, other.seconds)
    );
  }

  hashCode(): number {
    const hc = new HashCode();
    hc.add(this.seconds);

    return hc.toHashCode();
  }

  with(overrides?: Partial<Clip>): Clip {
    return copyRecordWith<Clip>(this, overrides);
  }

  protected $printMembers(): string {
    return `Seconds = ${formatDouble(this.seconds)}`;
  }

  toString(): string {
    return `Clip { ${this.$printMembers()} }`;
  }
}
