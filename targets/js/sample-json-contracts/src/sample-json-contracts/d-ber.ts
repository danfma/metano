/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";
import { DBase, DBase$runtimeType } from "./d-base.js";

export const DBer$runtimeType: ClassType<DBer> = {
  kind: "class",
  name: "DBer",
  fullName: "SampleJsonContracts.DBer",
  namespace: "SampleJsonContracts",
  get ctor() {
    return DBer;
  },
  base: () => DBase$runtimeType,
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is DBer => v instanceof DBer,
};

export class DBer extends DBase {
  static override readonly $typeName: string = "SampleJsonContracts.DBer";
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

  override with(overrides?: Partial<DBer>): DBer {
    return copyRecordWith<DBer>(this, overrides);
  }

  protected override $printMembers(): string {
    const base = super.$printMembers?.() ?? "";

    return `${base ? `${base}, ` : ""}W = ${this.w}`;
  }

  override toString(): string {
    return `DBer { ${this.$printMembers()} }`;
  }
}
