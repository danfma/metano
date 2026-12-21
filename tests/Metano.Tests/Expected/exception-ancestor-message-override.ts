import type { ClassType } from "metano-runtime";
import { InvalidSlotException, InvalidSlotException$runtimeType } from "./invalid-slot-exception.js";

export const LabelledSlotException$runtimeType: ClassType<LabelledSlotException> = {
  kind: "class",
  name: "LabelledSlotException",
  fullName: "App.LabelledSlotException",
  namespace: "App",
  get ctor() { return LabelledSlotException; },
  base: () => InvalidSlotException$runtimeType,
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  create: () => new LabelledSlotException(),
  test: (v: unknown): v is LabelledSlotException => v instanceof LabelledSlotException,
};

export class LabelledSlotException extends InvalidSlotException {
  static override readonly $typeName: string = "App.LabelledSlotException";
  override readonly name: string = "LabelledSlotException";
  readonly #baseMessage: string;

  constructor() {
    super("bad slot", "slot");
    this.#baseMessage = Object.hasOwn(this, "message") ? this.message : super.message;
    Reflect.deleteProperty(this, "message");
  }

  protected override get $typeName(): string {
    return "LabelledSlotException";
  }

  protected override get $typeNamespace(): string {
    return "App";
  }

  override get message(): string {
    return "labelled: " + this.#baseMessage;
  }
}
