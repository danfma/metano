/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";
import { UNear, UNear$runtimeType } from "./u-near.js";

export const UNearA$runtimeType: ClassType<UNearA> = {
  kind: "class",
  name: "UNearA",
  fullName: "SampleJsonContracts.UNearA",
  namespace: "SampleJsonContracts",
  get ctor() {
    return UNearA;
  },
  base: () => UNear$runtimeType,
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is UNearA => v instanceof UNearA,
};

export class UNearA extends UNear {
  static override readonly $typeName: string = "SampleJsonContracts.UNearA";
  declare readonly b: number;

  constructor(a: number, b: number) {
    super(a);
    this.b = b;
  }

  override equals(other: any): boolean {
    return super.equals(other) && this.b === other.b;
  }

  override hashCode(): number {
    const hc = new HashCode();
    hc.add(super.hashCode());
    hc.add(this.b);

    return hc.toHashCode();
  }

  override with(overrides?: Partial<UNearA>): UNearA {
    return copyRecordWith<UNearA>(this, overrides);
  }

  protected override $printMembers(): string {
    const base = super.$printMembers?.() ?? "";

    return `${base ? `${base}, ` : ""}B = ${this.b}`;
  }

  override toString(): string {
    return `UNearA { ${this.$printMembers()} }`;
  }
}
