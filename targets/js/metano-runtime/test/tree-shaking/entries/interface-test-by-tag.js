// `x is IFoo` on a class that lists its interfaces: the interface descriptor and the class
// are kept, the class's own descriptor is not.
import { isType } from "./system/reflection/is-type.js";
import { IFoo$runtimeType, Widget } from "./described-class.js";

export function isFoo(value) {
  return isType(value, IFoo$runtimeType);
}

export function create() {
  return new Widget();
}
