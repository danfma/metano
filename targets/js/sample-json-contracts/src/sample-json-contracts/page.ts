/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { HashCode, copyRecordWith, type ClassType } from "metano-runtime";
import type { IReadOnlyList } from "metano-runtime/system/collections";

export const Page$runtimeType: ClassType<Page<unknown>> = {
  kind: "class",
  name: "Page`1",
  fullName: "SampleJsonContracts.Page`1",
  namespace: "SampleJsonContracts",
  get ctor() {
    return Page;
  },
  interfaces: [],
  typeParameters: ["T"],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is Page<unknown> => v instanceof Page,
};

export class Page<T> {
  static readonly $typeName: string = "SampleJsonContracts.Page`1";
  declare readonly items: IReadOnlyList<T>;

  constructor(items: IReadOnlyList<T>) {
    this.items = items;
  }

  equals(other: any): boolean {
    return (
      other != null &&
      Object.getPrototypeOf(other) === Object.getPrototypeOf(this) &&
      this.items === other.items
    );
  }

  hashCode(): number {
    const hc = new HashCode();
    hc.add(this.items);

    return hc.toHashCode();
  }

  with(overrides?: Partial<Page<T>>): Page<T> {
    return copyRecordWith<Page<T>>(this, overrides);
  }

  toString(): string {
    return `Page { Items = ${this.items} }`;
  }
}
