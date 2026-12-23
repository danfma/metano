import { isType, typeArgumentOf } from "metano-runtime";

export class Box<T> {
  matches(o: Object): boolean {
    return isType(o, typeArgumentOf<T>(this, Box, 0));
  }
}

// ---
import { Int32Type, type RuntimeType } from "metano-runtime";
import { Box } from "./box.js";

export class IntBox extends Box<number> {
  constructor() {
    super();
  }

  static $baseTypeArguments(): readonly RuntimeType[] {
    return [Int32Type];
  }
}

// ---
import { List, listType } from "metano-runtime/system/collections";
import { UnknownType, isType, typeArgumentOf, type RuntimeType } from "metano-runtime";
import { Box } from "./box.js";

export class Pair<U, V> extends Box<List<U>> {
  constructor() {
    super();
  }

  static $baseTypeArguments($typeArgs?: readonly RuntimeType[]): readonly RuntimeType[] {
    return [listType(($typeArgs?.[0] ?? UnknownType))];
  }

  matchesSecond(o: Object): boolean {
    return isType(o, typeArgumentOf<V>(this, Pair, 1));
  }
}

// ---
import { Int32Type, specializeClass, StringType } from "metano-runtime";
import { IntBox } from "./int-box.js";
import { Pair } from "./pair.js";

export function check(a: Object, b: Object): boolean {
  const intBox = new IntBox();
  const pair = new (specializeClass(Pair, [StringType, Int32Type]))<string, number>();

  return intBox.matches(a) && pair.matches(b) && pair.matchesSecond(a);
}
