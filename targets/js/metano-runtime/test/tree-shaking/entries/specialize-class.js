// A reified generic class the way generated code is to emit it (#724): constructed through
// `specializeClass`, its member reading `typeArgOf`, with no runtime type descriptor of its own.
import { Int32Type } from "./system/reflection/primitive-types.js";
import { specializeClass, typeArgOf } from "./system/reflection/specialize-class.js";

class Box {
  item() {
    return typeArgOf(this, Box, 0);
  }
}

export const describe = () => new (specializeClass(Box, [Int32Type]))().item();
