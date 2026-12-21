import type { ClassType } from "metano-runtime";
import { Exception } from "metano-runtime/system/exceptions/exception";

export const InvalidAmountError$runtimeType: ClassType<InvalidAmountError> = {
  kind: "class",
  name: "InvalidAmountError",
  fullName: "InvalidAmountError",
  namespace: "",
  get ctor() { return InvalidAmountError; },
  base: () => Exception.$runtimeType,
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is InvalidAmountError => v instanceof InvalidAmountError,
};

export class InvalidAmountError extends Exception {
  override readonly name: string = "InvalidAmountError";

  constructor(message: string) {
    super(message ?? "Exception of type 'InvalidAmountError' was thrown.");
  }

  protected override get $typeName(): string {
    return "InvalidAmountError";
  }

  protected override get $typeNamespace(): string {
    return "";
  }
}
