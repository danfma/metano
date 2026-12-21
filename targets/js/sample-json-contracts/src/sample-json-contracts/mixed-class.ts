/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";
import { MixedBase, MixedBase$runtimeType } from "./mixed-base.js";

export const MixedClass$runtimeType: ClassType<MixedClass> = {
  kind: "class",
  name: "MixedClass",
  fullName: "SampleJsonContracts.MixedClass",
  namespace: "SampleJsonContracts",
  get ctor() {
    return MixedClass;
  },
  base: () => MixedBase$runtimeType,
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is MixedClass => v instanceof MixedClass,
};

export class MixedClass extends MixedBase {
  static override readonly $typeName: string = "SampleJsonContracts.MixedClass";
  declare readonly w: number;

  constructor(w: number) {
    super();
    this.w = w;
  }

  override equals(other: any): boolean {
    return super.equals(other) && this.w === other.w;
  }

  override hashCode(): number {
    const hc = new HashCode();
    hc.add(super.hashCode());
    hc.add(this.w);

    return hc.toHashCode();
  }

  override with(overrides?: Partial<MixedClass>): MixedClass {
    return copyRecordWith<MixedClass>(this, overrides);
  }

  protected override $printMembers(): string {
    const base = super.$printMembers?.() ?? "";

    return `${base ? `${base}, ` : ""}W = ${this.w}`;
  }

  override toString(): string {
    return `MixedClass { ${this.$printMembers()} }`;
  }
}
