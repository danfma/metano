/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";
import { UBaseH, UBaseH$runtimeType } from "./u-base-h.js";

export const UBaseX$runtimeType: ClassType<UBaseX> = {
  kind: "class",
  name: "UBaseX",
  fullName: "SampleJsonContracts.UBaseX",
  namespace: "SampleJsonContracts",
  get ctor() {
    return UBaseX;
  },
  base: () => UBaseH$runtimeType,
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is UBaseX => v instanceof UBaseX,
};

export class UBaseX extends UBaseH {
  static override readonly $typeName: string = "SampleJsonContracts.UBaseX";
  declare readonly x: number;

  constructor(a: number, x: number) {
    super(a);
    this.x = x;
  }

  override equals(other: any): boolean {
    return super.equals(other) && this.x === other.x;
  }

  override hashCode(): number {
    const hc = new HashCode();
    hc.add(super.hashCode());
    hc.add(this.x);

    return hc.toHashCode();
  }

  override with(overrides?: Partial<UBaseX>): UBaseX {
    return copyRecordWith<UBaseX>(this, overrides);
  }

  protected override $printMembers(): string {
    const base = super.$printMembers?.() ?? "";

    return `${base ? `${base}, ` : ""}X = ${this.x}`;
  }

  override toString(): string {
    return `UBaseX { ${this.$printMembers()} }`;
  }
}
