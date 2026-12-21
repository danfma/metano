/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
/** biome-ignore-all lint/suspicious/noShadowRestrictedNames: the branded companions keep the C# member names, and a long-branded type synthesizes toString over a bigint */
import type { ClassType } from "metano-runtime";
import { Estimate, Estimate$runtimeType } from "./estimate.js";

export const BufferedEstimate$runtimeType: ClassType<BufferedEstimate> = {
  kind: "class",
  name: "BufferedEstimate",
  fullName: "SampleIssueTracker.Planning.Domain.BufferedEstimate",
  namespace: "SampleIssueTracker.Planning.Domain",
  get ctor() {
    return BufferedEstimate;
  },
  base: () => Estimate$runtimeType,
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is BufferedEstimate => v instanceof BufferedEstimate,
};

export class BufferedEstimate extends Estimate {
  static override readonly $typeName: string =
    "SampleIssueTracker.Planning.Domain.BufferedEstimate";
  declare readonly buffer: number;

  constructor(points: number, buffer: number) {
    super(Estimate.byEstimatePoints, points);
    this.buffer = buffer;
    this.buffer = buffer;
  }

  override addPoints(points: number): Estimate {
    return super.addPoints((points + this.buffer) | 0);
  }
}
