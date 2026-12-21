/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";

export const SPoint$runtimeType: ClassType<SPoint> = {
  kind: "class",
  name: "SPoint",
  fullName: "SampleJsonContracts.SPoint",
  namespace: "SampleJsonContracts",
  get ctor() {
    return SPoint;
  },
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: true,
  default: () => SPoint.$default(),
  create: () => SPoint.$default(),
  test: (v: unknown): v is SPoint => v instanceof SPoint,
};

export class SPoint {
  static readonly $typeName: string = "SampleJsonContracts.SPoint";
  declare readonly x: number;
  declare readonly y: number;

  constructor(x: number, y: number) {
    this.x = x;
    this.y = y;
  }

  equals(other: any): boolean {
    return (
      other != null &&
      Object.getPrototypeOf(other) === Object.getPrototypeOf(this) &&
      this.x === other.x &&
      this.y === other.y
    );
  }

  hashCode(): number {
    const hc = new HashCode();
    hc.add(this.x);
    hc.add(this.y);

    return hc.toHashCode();
  }

  with(overrides?: Partial<SPoint>): SPoint {
    return copyRecordWith<SPoint>(this, overrides);
  }

  toString(): string {
    return `SPoint { X = ${this.x}, Y = ${this.y} }`;
  }

  static $default(): SPoint {
    return Object.assign(Object.create(SPoint.prototype), { x: 0, y: 0 });
  }
}
