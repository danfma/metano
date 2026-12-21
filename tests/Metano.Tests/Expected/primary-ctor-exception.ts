import type { ClassType } from "metano-runtime";
import { Exception } from "metano-runtime/system/exceptions/exception";

export class DuplicateEntryException extends Exception {
  override readonly name: string = "DuplicateEntryException";

  constructor(name: string) {
    super(`Duplicate entry: ${name ?? ""}`);
  }

  protected override get $typeName(): string {
    return "DuplicateEntryException";
  }

  protected override get $typeNamespace(): string {
    return "";
  }
}

export const DuplicateEntryException$runtimeType: ClassType<DuplicateEntryException> = {
  kind: "class",
  name: "DuplicateEntryException",
  fullName: "DuplicateEntryException",
  namespace: "",
  ctor: DuplicateEntryException,
  base: () => Exception.$runtimeType,
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v: unknown): v is DuplicateEntryException => v instanceof DuplicateEntryException,
};
