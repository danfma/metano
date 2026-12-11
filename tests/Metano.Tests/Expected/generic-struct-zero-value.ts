import { BooleanType, DoubleType, HashCode, Int32Type, Int64Type, UnknownType, defaultEquals, formatBoolean, formatDouble, valueEquals, type ClassType, type RuntimeType } from "metano-runtime";

let Prop$rt: ClassType<Prop<unknown>> | undefined;

export class Prop<T> {
  declare private _value: T;

  constructor() {
    this._value = undefined!;
  }

  static get $runtimeType(): ClassType<Prop<unknown>> {
    return (Prop$rt ??= {
      kind: "class",
      name: "Prop`1",
      fullName: "Prop`1",
      namespace: "",
      ctor: Prop,
      interfaces: [],
      typeParameters: ["T"],
      isAbstract: false,
      isValueType: true,
      default: (typeArguments) => Prop.$default(typeArguments as readonly [RuntimeType<unknown>] | undefined),
      create: (typeArguments) => Prop.$default(typeArguments as readonly [RuntimeType<unknown>] | undefined),
      test: (v: unknown): v is Prop<unknown> => v instanceof Prop,
    });
  }

  get value(): T {
    return this._value;
  }

  equals(other: any): boolean {
    return other != null && Object.getPrototypeOf(other) === Object.getPrototypeOf(this) && defaultEquals(this._value, other._value);
  }

  hashCode(): number {
    const hc = new HashCode();
    hc.add(this._value);

    return hc.toHashCode();
  }

  static $default<T>($typeArgs?: readonly [RuntimeType<T>]): Prop<T> {
    return Object.assign(Object.create(Prop.prototype), { _value: ($typeArgs?.[0]?.default?.() ?? null) });
  }
}

let Auto$rt: ClassType<Auto<unknown>> | undefined;

export class Auto<T> {
  declare item: T;

  constructor() {
    this.item = undefined!;
  }

  static get $runtimeType(): ClassType<Auto<unknown>> {
    return (Auto$rt ??= {
      kind: "class",
      name: "Auto`1",
      fullName: "Auto`1",
      namespace: "",
      ctor: Auto,
      interfaces: [],
      typeParameters: ["T"],
      isAbstract: false,
      isValueType: true,
      default: (typeArguments) => Auto.$default(typeArguments as readonly [RuntimeType<unknown>] | undefined),
      create: (typeArguments) => Auto.$default(typeArguments as readonly [RuntimeType<unknown>] | undefined),
      test: (v: unknown): v is Auto<unknown> => v instanceof Auto,
    });
  }

  equals(other: any): boolean {
    return other != null && Object.getPrototypeOf(other) === Object.getPrototypeOf(this) && defaultEquals(this.item, other.item);
  }

  hashCode(): number {
    const hc = new HashCode();
    hc.add(this.item);

    return hc.toHashCode();
  }

  static $default<T>($typeArgs?: readonly [RuntimeType<T>]): Auto<T> {
    return Object.assign(Object.create(Auto.prototype), { item: ($typeArgs?.[0]?.default?.() ?? null) });
  }
}

let Ctor$rt: ClassType<Ctor<unknown>> | undefined;

export class Ctor<T> {
  declare v: T;
  declare k: number;

  constructor(v: T) {
    this.v = v;
    this.k = 1;
  }

  static get $runtimeType(): ClassType<Ctor<unknown>> {
    return (Ctor$rt ??= {
      kind: "class",
      name: "Ctor`1",
      fullName: "Ctor`1",
      namespace: "",
      ctor: Ctor,
      interfaces: [],
      typeParameters: ["T"],
      isAbstract: false,
      isValueType: true,
      default: (typeArguments) => Ctor.$default(typeArguments as readonly [RuntimeType<unknown>] | undefined),
      create: (typeArguments) => Ctor.$default(typeArguments as readonly [RuntimeType<unknown>] | undefined),
      test: (v: unknown): v is Ctor<unknown> => v instanceof Ctor,
    });
  }

  equals(other: any): boolean {
    return other != null && Object.getPrototypeOf(other) === Object.getPrototypeOf(this) && defaultEquals(this.v, other.v) && this.k === other.k;
  }

  hashCode(): number {
    const hc = new HashCode();
    hc.add(this.v);
    hc.add(this.k);

    return hc.toHashCode();
  }

  static $default<T>($typeArgs?: readonly [RuntimeType<T>]): Ctor<T> {
    return Object.assign(Object.create(Ctor.prototype), { v: ($typeArgs?.[0]?.default?.() ?? null), k: 0 });
  }
}

let Outer$rt: ClassType<Outer<unknown>> | undefined;

export class Outer<T> {
  declare inner: Prop<T>;
  declare n: number;

  constructor() {
    this.inner = new Prop<T>();
    this.n = 0;
  }

  static get $runtimeType(): ClassType<Outer<unknown>> {
    return (Outer$rt ??= {
      kind: "class",
      name: "Outer`1",
      fullName: "Outer`1",
      namespace: "",
      ctor: Outer,
      interfaces: [],
      typeParameters: ["T"],
      isAbstract: false,
      isValueType: true,
      default: (typeArguments) => Outer.$default(typeArguments as readonly [RuntimeType<unknown>] | undefined),
      create: (typeArguments) => Outer.$default(typeArguments as readonly [RuntimeType<unknown>] | undefined),
      test: (v: unknown): v is Outer<unknown> => v instanceof Outer,
    });
  }

  equals(other: any): boolean {
    return other != null && Object.getPrototypeOf(other) === Object.getPrototypeOf(this) && valueEquals(this.inner, other.inner) && this.n === other.n;
  }

  hashCode(): number {
    const hc = new HashCode();
    hc.add(this.inner);
    hc.add(this.n);

    return hc.toHashCode();
  }

  static $default<T>($typeArgs?: readonly [RuntimeType<T>]): Outer<T> {
    return Object.assign(Object.create(Outer.prototype), { inner: Prop.$default<T>([($typeArgs?.[0] ?? UnknownType)]), n: 0 });
  }
}

let Pair$rt: ClassType<Pair> | undefined;

export class Pair {
  declare a: number;
  declare b: string | null;

  constructor() {
    this.a = 0;
    this.b = null;
  }

  static get $runtimeType(): ClassType<Pair> {
    return (Pair$rt ??= {
      kind: "class",
      name: "Pair",
      fullName: "Pair",
      namespace: "",
      ctor: Pair,
      interfaces: [],
      typeParameters: [],
      isAbstract: false,
      isValueType: true,
      default: () => Pair.$default(),
      create: () => Pair.$default(),
      test: (v: unknown): v is Pair => v instanceof Pair,
    });
  }

  equals(other: any): boolean {
    return other != null && Object.getPrototypeOf(other) === Object.getPrototypeOf(this) && this.a === other.a && this.b === other.b;
  }

  hashCode(): number {
    const hc = new HashCode();
    hc.add(this.a);
    hc.add(this.b);

    return hc.toHashCode();
  }

  static $default(): Pair {
    return Object.assign(Object.create(Pair.prototype), { a: 0, b: null });
  }
}

export class Defaults {
  private constructor() { }

  static run(): string {
    const number = Prop.$default<number>([Int32Type]);
    const text = Prop.$default<string>();
    const pair = Prop.$default<Pair>([Pair.$runtimeType]);
    const wide = Prop.$default<bigint>([Int64Type]);
    const auto = Auto.$default<number>([DoubleType]);
    const built = Ctor.$default<number>([Int32Type]);
    const nested = Outer.$default<number>([Int32Type]);

    return `${number.value}|${formatBoolean(text.value == null)}|${pair.value.a}|${formatBoolean(pair.value.b == null)}` + `|${wide.value}|${formatDouble(auto.item)}|${built.v}:${built.k}|${Defaults.open<number>(Int32Type).value}` + `|${formatBoolean(Defaults.open<boolean>(BooleanType).value)}|${nested.inner.value}:${nested.n}`;
  }

  static open<T>(T$type: RuntimeType<T>): Prop<T> {
    return Prop.$default<T>([T$type]);
  }
}
