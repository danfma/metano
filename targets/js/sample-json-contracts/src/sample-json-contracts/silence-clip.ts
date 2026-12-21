/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";
import { Clip, Clip$runtimeType } from "./clip.js";

export const SilenceClip$runtimeType: ClassType<SilenceClip> = {
  kind: "class",
  name: "SilenceClip",
  fullName: "SampleJsonContracts.SilenceClip",
  namespace: "SampleJsonContracts",
  get ctor() {
    return SilenceClip;
  },
  base: () => Clip$runtimeType,
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is SilenceClip => v instanceof SilenceClip,
};

export class SilenceClip extends Clip {
  static override readonly $typeName: string = "SampleJsonContracts.SilenceClip";

  constructor(seconds: number) {
    super(seconds);
  }

  override equals(other: any): boolean {
    return super.equals(other);
  }

  override hashCode(): number {
    const hc = new HashCode();
    hc.add(super.hashCode());

    return hc.toHashCode();
  }

  override with(overrides?: Partial<SilenceClip>): SilenceClip {
    return copyRecordWith<SilenceClip>(this, overrides);
  }

  protected override $printMembers(): string {
    return super.$printMembers?.() ?? "";
  }

  override toString(): string {
    const members = this.$printMembers();

    return members ? `SilenceClip { ${members} }` : "SilenceClip { }";
  }
}
