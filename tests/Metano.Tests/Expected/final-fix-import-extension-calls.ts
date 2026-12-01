import { Host } from "acme-host";

export class Calls {
  private constructor() { }

  static call(): number {
    return (Host.value + new Host.Nested().value) | 0;
  }
}
