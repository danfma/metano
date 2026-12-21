/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";
import { GBase, GBase$runtimeType } from "./g-base.js";

export const GDer$runtimeType: ClassType<GDer> = {
  kind: "class",
  name: "GDer",
  fullName: "SampleJsonContracts.GDer",
  namespace: "SampleJsonContracts",
  get ctor() {
    return GDer;
  },
  base: () => GBase$runtimeType,
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is GDer => v instanceof GDer,
};

export class GDer extends GBase<number> {
  static override readonly $typeName: string = "SampleJsonContracts.GDer";
  declare readonly extra: number;

  constructor(extra: number) {
    super(1);
    this.extra = extra;
  }

  override equals(other: any): boolean {
    return super.equals(other) && this.extra === other.extra;
  }

  override hashCode(): number {
    const hc = new HashCode();
    hc.add(super.hashCode());
    hc.add(this.extra);

    return hc.toHashCode();
  }

  override with(overrides?: Partial<GDer>): GDer {
    return copyRecordWith<GDer>(this, overrides);
  }

  protected override $printMembers(): string {
    const base = super.$printMembers?.() ?? "";

    return `${base ? `${base}, ` : ""}Extra = ${this.extra}`;
  }

  override toString(): string {
    return `GDer { ${this.$printMembers()} }`;
  }
}
