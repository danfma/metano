// A class the way generated code emits it for a program that asks `GetType()`: the descriptor an
// exported literal beside the class, and a getter that links the class to it, reached through
// `isType` and `getRuntimeType`.
import { getRuntimeType } from "./system/reflection/get-runtime-type.js";
import { isType } from "./system/reflection/is-type.js";

class C {
  static get $runtimeType() {
    return C$runtimeType;
  }
}

const C$runtimeType = {
  kind: "class",
  name: "C",
  fullName: "App.C",
  namespace: "App",
  ctor: C,
  interfaces: [],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  create: () => new C(),
  test: (v) => v instanceof C,
};

export function describe(value) {
  return [isType(value, C$runtimeType), getRuntimeType(new C())];
}
