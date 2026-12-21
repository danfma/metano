/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import type { ClassType } from "metano-runtime";
import {
  InvalidCurrencyCodeException,
  InvalidCurrencyCodeException$runtimeType,
} from "./invalid-currency-code-exception.js";

export const UnsupportedCurrencyException$runtimeType: ClassType<UnsupportedCurrencyException> = {
  kind: "class",
  name: "UnsupportedCurrencyException",
  fullName: "SampleOperatorOverloading.UnsupportedCurrencyException",
  namespace: "SampleOperatorOverloading",
  get ctor() {
    return UnsupportedCurrencyException;
  },
  base: () => InvalidCurrencyCodeException$runtimeType,
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is UnsupportedCurrencyException =>
    v instanceof UnsupportedCurrencyException,
};

export class UnsupportedCurrencyException extends InvalidCurrencyCodeException {
  static override readonly $typeName: string =
    "SampleOperatorOverloading.UnsupportedCurrencyException";
  override readonly name: string = "UnsupportedCurrencyException";
  readonly #baseMessage: string;

  constructor(code: string) {
    super(code);
    this.#baseMessage = Object.hasOwn(this, "message") ? this.message : super.message;
    Reflect.deleteProperty(this, "message");
  }

  protected override get $typeName(): string {
    return "UnsupportedCurrencyException";
  }

  protected override get $typeNamespace(): string {
    return "SampleOperatorOverloading";
  }

  override get message(): string {
    return `Unsupported currency. ${this.#baseMessage}`;
  }
}
