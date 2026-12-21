/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";

let Counter$class!: typeof Counter;

export const Counter$runtimeType: ClassType<Counter> = {
  kind: "class",
  name: "Counter",
  fullName: "SampleCounterV4.Models.Counter",
  namespace: "SampleCounterV4.Models",
  get ctor() {
    return Counter$class;
  },
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is Counter => v instanceof Counter$class,
};

export class Counter {
  static {
    Counter$class = Counter;
  }

  static readonly $typeName: string = "SampleCounterV4.Models.Counter";
  declare readonly count: number;
  static readonly zero = /* @__PURE__ */ new Counter(0) as Counter;

  constructor(count: number) {
    this.count = count;
  }

  increment(): Counter {
    return this.with({ count: (this.count + 1) | 0 });
  }

  decrement(): Counter {
    return this.with({ count: (this.count - 1) | 0 });
  }

  equals(other: any): boolean {
    return (
      other != null &&
      Object.getPrototypeOf(other) === Object.getPrototypeOf(this) &&
      this.count === other.count
    );
  }

  hashCode(): number {
    const hc = new HashCode();
    hc.add(this.count);

    return hc.toHashCode();
  }

  with(overrides?: Partial<Counter>): Counter {
    return copyRecordWith<Counter>(this, overrides);
  }

  toString(): string {
    return `Counter { Count = ${this.count} }`;
  }
}
