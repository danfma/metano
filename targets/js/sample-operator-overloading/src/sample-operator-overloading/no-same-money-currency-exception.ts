/** biome-ignore-all lint/complexity/noUselessConstructor: explicit shape preserved by transpiler */
import { enumText, type ClassType } from "metano-runtime";
import { Exception } from "metano-runtime/system/exceptions/exception";
import { Currency$runtimeType, type Currency } from "./currency.js";

export const NoSameMoneyCurrencyException$runtimeType: ClassType<NoSameMoneyCurrencyException> = {
  kind: "class",
  name: "NoSameMoneyCurrencyException",
  fullName: "SampleOperatorOverloading.NoSameMoneyCurrencyException",
  namespace: "SampleOperatorOverloading",
  get ctor() {
    return NoSameMoneyCurrencyException;
  },
  base: () => Exception.$runtimeType,
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is NoSameMoneyCurrencyException =>
    v instanceof NoSameMoneyCurrencyException,
};

export class NoSameMoneyCurrencyException extends Exception {
  static readonly $typeName: string = "SampleOperatorOverloading.NoSameMoneyCurrencyException";
  override readonly name: string = "NoSameMoneyCurrencyException";

  constructor(expected: Currency, provided: Currency) {
    super(
      `Not same currency. Money has ${enumText(provided, Currency$runtimeType)}, but expected ${enumText(expected, Currency$runtimeType)}`,
    );
  }

  protected override get $typeName(): string {
    return "NoSameMoneyCurrencyException";
  }

  protected override get $typeNamespace(): string {
    return "SampleOperatorOverloading";
  }
}
