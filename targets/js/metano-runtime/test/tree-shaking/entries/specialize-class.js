// A reified generic class the way generated code is to emit it (#724): constructed through
// `specializeClass`, its member reading `typeArgumentOf`, with no runtime type descriptor
// of its own.
import { Int32Type } from "./system/reflection/primitive-types.js";
import { specializeClass, typeArgumentOf } from "./system/reflection/specialize-class.js";

class Box {
  item() {
    return typeArgumentOf(this, Box, 0);
  }
}

export const describe = () => new (specializeClass(Box, [Int32Type]))().item();
