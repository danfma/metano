import { disposeResource, type IDisposable } from "metano-runtime";
import { OwnerNode } from "./owner-node.js";

export class EffectNode extends OwnerNode implements IDisposable {
  static readonly $interfaces: readonly string[] = ["System.IDisposable"];

  constructor() {
    super();
  }

  override dispose(): void {
    super.dispose();
  }

  [Symbol.dispose](): void {
    disposeResource(this, this.dispose);
  }
}
