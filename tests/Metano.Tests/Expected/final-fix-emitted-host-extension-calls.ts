import { Host, value } from "./host.js";

export class Calls {
  private constructor() { }

  static call(): number {
    return (value + new Host.Nested().value) | 0;
  }
}
