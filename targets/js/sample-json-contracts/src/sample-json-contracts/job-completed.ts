/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import {
  HashCode,
  copyRecordWith,
  formatDouble,
  valueEquals,
  type ClassType,
} from "metano-runtime";
import { JobFinished, JobFinished$runtimeType } from "./job-finished.js";

export const JobCompleted$runtimeType: ClassType<JobCompleted> = {
  kind: "class",
  name: "JobCompleted",
  fullName: "SampleJsonContracts.JobCompleted",
  namespace: "SampleJsonContracts",
  get ctor() {
    return JobCompleted;
  },
  base: () => JobFinished$runtimeType,
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is JobCompleted => v instanceof JobCompleted,
};

export class JobCompleted extends JobFinished {
  static override readonly $typeName: string = "SampleJsonContracts.JobCompleted";
  declare readonly seconds: number;

  constructor(seconds: number) {
    super();
    this.seconds = seconds;
  }

  override get kind(): "JobCompleted" {
    return "JobCompleted";
  }

  override equals(other: any): boolean {
    return super.equals(other) && valueEquals(this.seconds, other.seconds);
  }

  override hashCode(): number {
    const hc = new HashCode();
    hc.add(super.hashCode());
    hc.add(this.seconds);

    return hc.toHashCode();
  }

  override with(overrides?: Partial<JobCompleted>): JobCompleted {
    return copyRecordWith<JobCompleted>(this, overrides);
  }

  protected override $printMembers(): string {
    const base = super.$printMembers?.() ?? "";

    return `${base ? `${base}, ` : ""}Seconds = ${formatDouble(this.seconds)}`;
  }

  override toString(): string {
    return `JobCompleted { ${this.$printMembers()} }`;
  }
}
