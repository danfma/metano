/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";
import { UFail, UFail$runtimeType } from "./u-fail.js";

export const UFailX$runtimeType: ClassType<UFailX> = {
  kind: "class",
  name: "UFailX",
  fullName: "SampleJsonContracts.UFailX",
  namespace: "SampleJsonContracts",
  get ctor() {
    return UFailX;
  },
  base: () => UFail$runtimeType,
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is UFailX => v instanceof UFailX,
};

export class UFailX extends UFail {
  static override readonly $typeName: string = "SampleJsonContracts.UFailX";
  declare readonly a: number;

  constructor(a: number) {
    super();
    this.a = a;
  }

  override equals(other: any): boolean {
    return super.equals(other) && this.a === other.a;
  }

  override hashCode(): number {
    const hc = new HashCode();
    hc.add(super.hashCode());
    hc.add(this.a);

    return hc.toHashCode();
  }

  override with(overrides?: Partial<UFailX>): UFailX {
    return copyRecordWith<UFailX>(this, overrides);
  }

  protected override $printMembers(): string {
    const base = super.$printMembers?.() ?? "";

    return `${base ? `${base}, ` : ""}A = ${this.a}`;
  }

  override toString(): string {
    return `UFailX { ${this.$printMembers()} }`;
  }
}
