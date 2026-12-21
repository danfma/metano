// The module of a class generated code emits for a program that never asks `GetType()`: the
// class states plain data about itself (`$typeName`, `$interfaces`), and its descriptor and the
// descriptor of the interface it implements are exports, the class's before it, reading the
// class through a getter.
import { implementsInterface } from "./system/reflection/implements-interface.js";

export const IFoo$runtimeType = {
  kind: "interface",
  name: "IFoo",
  fullName: "App.IFoo",
  namespace: "App",
  baseInterfaces: [],
  plainImplementers: [],
  test: (v) => implementsInterface(v, IFoo$runtimeType),
};

export const Widget$runtimeType = {
  kind: "class",
  name: "Widget",
  fullName: "App.Widget",
  namespace: "App",
  get ctor() {
    return Widget;
  },
  interfaces: [() => IFoo$runtimeType],
  typeParameters: [],
  isAbstract: false,
  isValueType: false,
  create: () => new Widget(),
  test: (v) => v instanceof Widget,
};

export class Widget {
  static $typeName = "App.Widget";
  static $interfaces = ["App.IFoo"];

  label() {
    return "widget";
  }
}
