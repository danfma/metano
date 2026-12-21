import { disposeResource, type IDisposable } from "metano-runtime";

export class Handle implements IDisposable {
  static readonly $interfaces: readonly string[] = ["System.IDisposable"];
  declare count: number;

  constructor() {
    this.count = 0;
  }

  dispose(): void {
    this.count = (this.count + 1) | 0;
  }

  [Symbol.dispose](): void {
    disposeResource(this, this.dispose);
  }
}
