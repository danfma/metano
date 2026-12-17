import { Box } from "./box.js";

export class Doubled extends Box {
  constructor() {
    super();
  }

  override get items(): Iterable<number> {
    return this.items$iterator2_0();
  }

  private *items$iterator2_0(): Iterable<number> {
    for (const item of super.items) {
      yield Math.imul(item, 2);
    }
  }
}
