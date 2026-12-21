/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";
import type { Title } from "./title.js";

export const EpisodeRec$runtimeType: ClassType<EpisodeRec> = {
  kind: "class",
  name: "EpisodeRec",
  fullName: "SampleJsonContracts.EpisodeRec",
  namespace: "SampleJsonContracts",
  get ctor() {
    return EpisodeRec;
  },
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is EpisodeRec => v instanceof EpisodeRec,
};

export class EpisodeRec {
  static readonly $typeName: string = "SampleJsonContracts.EpisodeRec";
  declare readonly id: string;
  declare readonly note: Title;

  constructor(id: string, note: Title) {
    this.id = id;
    this.note = note;
  }

  equals(other: any): boolean {
    return (
      other != null &&
      Object.getPrototypeOf(other) === Object.getPrototypeOf(this) &&
      this.id === other.id &&
      this.note === other.note
    );
  }

  hashCode(): number {
    const hc = new HashCode();
    hc.add(this.id);
    hc.add(this.note);

    return hc.toHashCode();
  }

  with(overrides?: Partial<EpisodeRec>): EpisodeRec {
    return copyRecordWith<EpisodeRec>(this, overrides);
  }

  toString(): string {
    return `EpisodeRec { Id = ${this.id}, Note = ${this.note} }`;
  }
}
