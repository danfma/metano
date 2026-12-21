/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";
import type { JobCompleted } from "./job-completed.js";
import type { JobError } from "./job-error.js";
import { JobStatus, JobStatus$runtimeType } from "./job-status.js";

export const JobFinished$runtimeType: ClassType<JobFinished$Base> = {
  kind: "class",
  name: "JobFinished",
  fullName: "SampleJsonContracts.JobFinished",
  namespace: "SampleJsonContracts",
  get ctor() {
    return JobFinished$Base;
  },
  base: () => JobStatus$runtimeType,
  interfaces: [],
  typeParameters: [],
  isAbstract: true,
  isValueType: false,
  test: (v: unknown): v is JobFinished$Base => v instanceof JobFinished$Base,
};

abstract class JobFinished$Base extends JobStatus {
  static override readonly $typeName: string = "SampleJsonContracts.JobFinished";
  abstract override readonly kind: "JobCompleted" | "JobError";

  constructor() {
    super();
  }

  override equals(other: any): boolean {
    return super.equals(other);
  }

  override hashCode(): number {
    const hc = new HashCode();
    hc.add(super.hashCode());

    return hc.toHashCode();
  }

  override with(overrides?: Partial<JobFinished>): JobFinished {
    return copyRecordWith<JobFinished>(this as unknown as JobFinished, overrides);
  }

  protected override $printMembers(): string {
    return super.$printMembers?.() ?? "";
  }

  override toString(): string {
    const members = this.$printMembers();

    return members ? `JobFinished { ${members} }` : "JobFinished { }";
  }
}

export type JobFinished = JobCompleted | JobError;

export const JobFinished = JobFinished$Base as {
  [Symbol.hasInstance]: <$P>(
    this: { prototype: $P },
    value: unknown,
  ) => value is JobFinished$Base extends $P ? JobFinished : $P;
} & typeof JobFinished$Base;

export function isJobFinished(value: unknown): value is JobFinished {
  return value instanceof JobFinished$Base;
}

export function assertJobFinished(value: unknown, message?: string): asserts value is JobFinished {
  if (!isJobFinished(value)) {
    throw new TypeError(message ?? "Value is not a JobFinished");
  }
}
