/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";

export const InitRec$runtimeType: ClassType<InitRec> = {
  kind: "class",
  name: "InitRec",
  fullName: "SampleJsonContracts.InitRec",
  namespace: "SampleJsonContracts",
  get ctor() {
    return InitRec;
  },
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is InitRec => v instanceof InitRec,
};

export class InitRec {
  static readonly $typeName: string = "SampleJsonContracts.InitRec";
  declare readonly a: number;
  declare readonly note: string | null;

  constructor(a: number) {
    this.a = a;
    this.note = null;
  }

  equals(other: any): boolean {
    return (
      other != null &&
      Object.getPrototypeOf(other) === Object.getPrototypeOf(this) &&
      this.a === other.a &&
      this.note === other.note
    );
  }

  hashCode(): number {
    const hc = new HashCode();
    hc.add(this.a);
    hc.add(this.note);

    return hc.toHashCode();
  }

  with(overrides?: Partial<InitRec>): InitRec {
    return copyRecordWith<InitRec>(this, overrides);
  }

  toString(): string {
    return `InitRec { A = ${this.a}, Note = ${this.note ?? ""} }`;
  }
}
