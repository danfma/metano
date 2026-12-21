/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
/** biome-ignore-all lint/suspicious/noShadowRestrictedNames: the branded companions keep the C# member names, and a long-branded type synthesizes toString over a bigint */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";
import type { IReadOnlyDictionary } from "metano-runtime/system/collections";
import type { IssueActivity } from "./issue-activity.js";

export const ActivityFeed$runtimeType: ClassType<ActivityFeed> = {
  kind: "class",
  name: "ActivityFeed",
  fullName: "SampleIssueTracker.Issues.Domain.ActivityFeed",
  namespace: "SampleIssueTracker.Issues.Domain",
  get ctor() {
    return ActivityFeed;
  },
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is ActivityFeed => v instanceof ActivityFeed,
};

export class ActivityFeed {
  static readonly $typeName: string = "SampleIssueTracker.Issues.Domain.ActivityFeed";
  declare readonly entries: IReadOnlyDictionary<bigint, IssueActivity>;

  constructor(entries: IReadOnlyDictionary<bigint, IssueActivity>) {
    this.entries = entries;
  }

  equals(other: any): boolean {
    return (
      other != null &&
      Object.getPrototypeOf(other) === Object.getPrototypeOf(this) &&
      this.entries === other.entries
    );
  }

  hashCode(): number {
    const hc = new HashCode();
    hc.add(this.entries);

    return hc.toHashCode();
  }

  with(overrides?: Partial<ActivityFeed>): ActivityFeed {
    return copyRecordWith<ActivityFeed>(this, overrides);
  }

  protected $printMembers(): string {
    return `Entries = ${this.entries ?? ""}`;
  }

  toString(): string {
    return `ActivityFeed { ${this.$printMembers()} }`;
  }
}
