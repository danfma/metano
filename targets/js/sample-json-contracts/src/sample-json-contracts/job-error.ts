/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";
import { JobFinished, JobFinished$runtimeType } from "./job-finished.js";

export const JobError$runtimeType: ClassType<JobError> = {
  kind: "class",
  name: "JobFailed",
  fullName: "SampleJsonContracts.JobFailed",
  namespace: "SampleJsonContracts",
  get ctor() {
    return JobError;
  },
  base: () => JobFinished$runtimeType,
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is JobError => v instanceof JobError,
};

export class JobError extends JobFinished {
  static override readonly $typeName: string = "SampleJsonContracts.JobFailed";
  declare readonly error: string;

  constructor(error: string) {
    super();
    this.error = error;
  }

  override get kind(): "JobError" {
    return "JobError";
  }

  override equals(other: any): boolean {
    return super.equals(other) && this.error === other.error;
  }

  override hashCode(): number {
    const hc = new HashCode();
    hc.add(super.hashCode());
    hc.add(this.error);

    return hc.toHashCode();
  }

  override with(overrides?: Partial<JobError>): JobError {
    return copyRecordWith<JobError>(this, overrides);
  }

  protected override $printMembers(): string {
    const base = super.$printMembers?.() ?? "";

    return `${base ? `${base}, ` : ""}Error = ${this.error}`;
  }

  override toString(): string {
    return `JobFailed { ${this.$printMembers()} }`;
  }
}
