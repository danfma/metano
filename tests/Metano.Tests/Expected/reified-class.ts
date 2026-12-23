import { UnknownType, isType, typeArgumentOf, typeArgumentsOf, type RuntimeType } from "metano-runtime";

export class Box<T> {
  declare private readonly _initType: RuntimeType;
  declare readonly ctorType: RuntimeType;

  constructor() {
    const $typeArgs = typeArgumentsOf<readonly [RuntimeType<T>]>(new.target, Box);
    this._initType = ($typeArgs?.[0] ?? UnknownType);
    this.ctorType = ($typeArgs?.[0] ?? UnknownType);
  }

  get initType(): RuntimeType {
    return this._initType;
  }

  matches(o: Object): boolean {
    return isType(o, typeArgumentOf<T>(this, Box, 0));
  }
}

// ---
import { Int32Type, specializeClass } from "metano-runtime";
import { Box } from "./box.js";

export function check(o: Object): boolean {
  const box = new (specializeClass(Box, [Int32Type]))<number>();

  return box.matches(o) && box.ctorType === box.initType;
}
