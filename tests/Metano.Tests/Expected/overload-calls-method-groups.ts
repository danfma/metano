import { delegateBind } from "metano-runtime";
import type { Base } from "./base.js";

export class Use {
  of(b: Base): (arg: number) => number {
    return delegateBind(b, b.addX);
  }

  ofString(b: Base): (arg: string) => number {
    return delegateBind(b, b.addS);
  }

  static staticBound(b: Base): (arg: number) => number {
    return delegateBind(b, b.addX);
  }
}
