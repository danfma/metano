/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";

export const EpisodeSummary$runtimeType: ClassType<EpisodeSummary> = {
  kind: "class",
  name: "EpisodeSummary",
  fullName: "SampleJsonContracts.EpisodeSummary",
  namespace: "SampleJsonContracts",
  get ctor() {
    return EpisodeSummary;
  },
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is EpisodeSummary => v instanceof EpisodeSummary,
};

export class EpisodeSummary {
  static readonly $typeName: string = "SampleJsonContracts.EpisodeSummary";
  declare readonly id: string;
  declare readonly title: string;

  constructor(id: string, title: string) {
    this.id = id;
    this.title = title;
  }

  equals(other: any): boolean {
    return (
      other != null &&
      Object.getPrototypeOf(other) === Object.getPrototypeOf(this) &&
      this.id === other.id &&
      this.title === other.title
    );
  }

  hashCode(): number {
    const hc = new HashCode();
    hc.add(this.id);
    hc.add(this.title);

    return hc.toHashCode();
  }

  with(overrides?: Partial<EpisodeSummary>): EpisodeSummary {
    return copyRecordWith<EpisodeSummary>(this, overrides);
  }

  toString(): string {
    return `EpisodeSummary { Id = ${this.id}, Title = ${this.title} }`;
  }
}
