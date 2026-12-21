/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";
import { UNear, UNear$runtimeType } from "./u-near.js";

export const UNearAbs$runtimeType: ClassType<UNearAbs> = {
  kind: "class",
  name: "UNearAbs",
  fullName: "SampleJsonContracts.UNearAbs",
  namespace: "SampleJsonContracts",
  get ctor() {
    return UNearAbs;
  },
  base: () => UNear$runtimeType,
  interfaces: [],
  typeParameters: [],
  isAbstract: true,
  isValueType: false,
  test: (v: unknown): v is UNearAbs => v instanceof UNearAbs,
};

export abstract class UNearAbs extends UNear {
  static override readonly $typeName: string = "SampleJsonContracts.UNearAbs";

  constructor(a: number) {
    super(a);
  }

  override equals(other: any): boolean {
    return super.equals(other);
  }

  override hashCode(): number {
    const hc = new HashCode();
    hc.add(super.hashCode());

    return hc.toHashCode();
  }

  override with(overrides?: Partial<UNearAbs>): UNearAbs {
    return copyRecordWith<UNearAbs>(this, overrides);
  }

  protected override $printMembers(): string {
    return super.$printMembers?.() ?? "";
  }

  override toString(): string {
    const members = this.$printMembers();

    return members ? `UNearAbs { ${members} }` : "UNearAbs { }";
  }
}
