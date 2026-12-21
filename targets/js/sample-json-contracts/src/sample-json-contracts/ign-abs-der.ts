/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";
import { IgnAbs, IgnAbs$runtimeType } from "./ign-abs.js";

export const IgnAbsDer$runtimeType: ClassType<IgnAbsDer> = {
  kind: "class",
  name: "IgnAbsDer",
  fullName: "SampleJsonContracts.IgnAbsDer",
  namespace: "SampleJsonContracts",
  get ctor() {
    return IgnAbsDer;
  },
  base: () => IgnAbs$runtimeType,
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is IgnAbsDer => v instanceof IgnAbsDer,
};

export class IgnAbsDer extends IgnAbs {
  static override readonly $typeName: string = "SampleJsonContracts.IgnAbsDer";
  declare readonly w: number;

  constructor(v: number, w: number) {
    super(v);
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

  override with(overrides?: Partial<IgnAbsDer>): IgnAbsDer {
    return copyRecordWith<IgnAbsDer>(this, overrides);
  }

  protected override $printMembers(): string {
    const base = super.$printMembers?.() ?? "";

    return `${base ? `${base}, ` : ""}W = ${this.w}`;
  }

  override toString(): string {
    return `IgnAbsDer { ${this.$printMembers()} }`;
  }
}
