/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";
import { IGauge$runtimeType, type IGauge } from "./i-gauge.js";

export const Gauge$runtimeType: ClassType<Gauge> = {
  kind: "class",
  name: "Gauge",
  fullName: "SampleJsonContracts.Gauge",
  namespace: "SampleJsonContracts",
  get ctor() {
    return Gauge;
  },
  interfaces: [() => IGauge$runtimeType],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is Gauge => v instanceof Gauge,
};

export class Gauge implements IGauge {
  static readonly $typeName: string = "SampleJsonContracts.Gauge";
  static readonly $interfaces: readonly string[] = ["SampleJsonContracts.IGauge"];
  declare readonly level: number;
  declare readonly unit: string;

  constructor(level: number, unit: string) {
    this.level = level;
    this.unit = unit;
  }

  equals(other: any): boolean {
    return (
      other != null &&
      Object.getPrototypeOf(other) === Object.getPrototypeOf(this) &&
      this.level === other.level &&
      this.unit === other.unit
    );
  }

  hashCode(): number {
    const hc = new HashCode();
    hc.add(this.level);
    hc.add(this.unit);

    return hc.toHashCode();
  }

  with(overrides?: Partial<Gauge>): Gauge {
    return copyRecordWith<Gauge>(this, overrides);
  }

  toString(): string {
    return `Gauge { Level = ${this.level}, Unit = ${this.unit} }`;
  }
}
