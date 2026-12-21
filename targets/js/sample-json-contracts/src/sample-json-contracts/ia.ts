/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";
import { IBase, IBase$runtimeType } from "./i-base.js";

export const IA$runtimeType: ClassType<IA> = {
  kind: "class",
  name: "IA",
  fullName: "SampleJsonContracts.IA",
  namespace: "SampleJsonContracts",
  get ctor() {
    return IA;
  },
  base: () => IBase$runtimeType,
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is IA => v instanceof IA,
};

export class IA extends IBase {
  static override readonly $typeName: string = "SampleJsonContracts.IA";
  declare readonly x: number;

  constructor(x: number) {
    super();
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

  override with(overrides?: Partial<IA>): IA {
    return copyRecordWith<IA>(this, overrides);
  }

  protected override $printMembers(): string {
    const base = super.$printMembers?.() ?? "";

    return `${base ? `${base}, ` : ""}X = ${this.x}`;
  }

  override toString(): string {
    return `IA { ${this.$printMembers()} }`;
  }
}
