/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import {
  HashCode,
  copyRecordWith,
  formatDouble,
  valueEquals,
  type ClassType,
} from "metano-runtime";
import { Token, Token$runtimeType, type TokenKind } from "./token.js";

export const NumberToken$runtimeType: ClassType<NumberToken> = {
  kind: "class",
  name: "NumberToken",
  fullName: "SampleRuntimeTypes.Unions.NumberToken",
  namespace: "SampleRuntimeTypes.Unions",
  get ctor() {
    return NumberToken;
  },
  base: () => Token$runtimeType,
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is NumberToken => v instanceof NumberToken,
};

export class NumberToken extends Token {
  static override readonly $typeName: string = "SampleRuntimeTypes.Unions.NumberToken";
  declare readonly value: number;

  constructor(kind: TokenKind, value: number) {
    super(kind);
    this.value = value;
  }

  static override get $runtimeType(): ClassType<NumberToken> {
    return NumberToken$runtimeType;
  }

  override equals(other: any): boolean {
    return super.equals(other) && valueEquals(this.value, other.value);
  }

  override hashCode(): number {
    const hc = new HashCode();
    hc.add(super.hashCode());
    hc.add(this.value);

    return hc.toHashCode();
  }

  override with(overrides?: Partial<NumberToken>): NumberToken {
    return copyRecordWith<NumberToken>(this, overrides);
  }

  protected override $printMembers(): string {
    const base = super.$printMembers?.() ?? "";

    return `${base ? `${base}, ` : ""}Value = ${formatDouble(this.value)}`;
  }

  override toString(): string {
    return `NumberToken { ${this.$printMembers()} }`;
  }
}

export function isNumberToken(value: unknown): value is NumberToken {
  if (value instanceof NumberToken) {
    return true;
  }

  if (value == null || typeof value !== "object") {
    return false;
  }

  const v = value as any;

  return typeof v.value === "number" && v.kind != null;
}

export function assertNumberToken(value: unknown, message?: string): asserts value is NumberToken {
  if (!isNumberToken(value)) {
    throw new TypeError(message ?? "Value is not a NumberToken");
  }
}
