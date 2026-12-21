/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, valueEquals, type ClassType } from "metano-runtime";
import type { EpisodeSummary } from "./episode-summary.js";
import type { Page } from "./page.js";

export const Feed$runtimeType: ClassType<Feed> = {
  kind: "class",
  name: "Feed",
  fullName: "SampleJsonContracts.Feed",
  namespace: "SampleJsonContracts",
  get ctor() {
    return Feed;
  },
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is Feed => v instanceof Feed,
};

export class Feed {
  static readonly $typeName: string = "SampleJsonContracts.Feed";
  declare readonly latest: Page<EpisodeSummary>;

  constructor(latest: Page<EpisodeSummary>) {
    this.latest = latest;
  }

  equals(other: any): boolean {
    return (
      other != null &&
      Object.getPrototypeOf(other) === Object.getPrototypeOf(this) &&
      valueEquals(this.latest, other.latest)
    );
  }

  hashCode(): number {
    const hc = new HashCode();
    hc.add(this.latest);

    return hc.toHashCode();
  }

  with(overrides?: Partial<Feed>): Feed {
    return copyRecordWith<Feed>(this, overrides);
  }

  toString(): string {
    return `Feed { Latest = ${this.latest} }`;
  }
}
