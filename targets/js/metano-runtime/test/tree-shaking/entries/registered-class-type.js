// A downstream package's `typeof(Lib.Command)`, as generated code emits it: the referenced
// library class and its descriptor (standing in for the library package), read through
// `registeredClassType`, and nothing that asks `GetType()`.
import { registeredClassType } from "./system/reflection/constructor-descriptor.js";

class Command {}

const Command$runtimeType = {
  kind: "class",
  name: "Command",
  fullName: "Lib.Command",
  namespace: "Lib",
  get ctor() {
    return Command;
  },
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  test: (v) => v instanceof Command,
};

export function commandType() {
  return registeredClassType(Command$runtimeType);
}
