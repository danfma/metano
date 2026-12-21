import type { IBox } from "./i-box.js";
import type { IPlain } from "./i-plain.js";

export class Person implements IPlain, IBox<string> {
  static readonly $interfaces: readonly string[] = ["IPlain"];

  get name(): string {
    return "x";
  }

  get value(): string {
    return "v";
  }

  calc(x: number): number {
    return (x + 1) | 0;
  }

  shout(): string {
    return "X";
  }

  get(): string {
    return "g";
  }

  describe(other: IPlain): string {
    return (other.name ?? "") + this.calc(2) + (other.shout() ?? "");
  }
}
