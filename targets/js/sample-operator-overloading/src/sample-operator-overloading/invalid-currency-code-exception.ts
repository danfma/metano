/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import type { ClassType } from "metano-runtime";
import { ArgumentException } from "metano-runtime/system/exceptions/argument-exception";

export const InvalidCurrencyCodeException$runtimeType: ClassType<InvalidCurrencyCodeException> = {
  kind: "class",
  name: "InvalidCurrencyCodeException",
  fullName: "SampleOperatorOverloading.InvalidCurrencyCodeException",
  namespace: "SampleOperatorOverloading",
  get ctor() {
    return InvalidCurrencyCodeException;
  },
  base: () => ArgumentException.$runtimeType,
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is InvalidCurrencyCodeException =>
    v instanceof InvalidCurrencyCodeException,
};

export class InvalidCurrencyCodeException extends ArgumentException {
  static readonly $typeName: string = "SampleOperatorOverloading.InvalidCurrencyCodeException";
  override readonly name: string = "InvalidCurrencyCodeException";

  constructor(code: string) {
    super(`Unknown currency code '${code}'`, "code");
  }

  protected override get $typeName(): string {
    return "InvalidCurrencyCodeException";
  }

  protected override get $typeNamespace(): string {
    return "SampleOperatorOverloading";
  }
}
