// An exported class that implements an interface, kept for what it does: neither `typeof`, nor
// `GetType()`, nor `is IFoo` reads a descriptor, so the bundle holds the class and nothing else.
import { Widget } from "./described-class.js";

export function label() {
  return new Widget().label();
}
