import { disposeResource } from "metano-runtime";

export class Countdown implements Iterator<number> {
  static readonly $interfaces: readonly string[] = ["System.IDisposable"];
  declare private _value: number;

  constructor() {
    this._value = 4;
  }

  get current(): number {
    return this._value;
  }

  moveNext(): boolean {
    return (this._value = (this._value - 1) | 0) > 0;
  }

  reset(): void {
    this._value = 4;
  }

  dispose(): void {
  }

  next(): IteratorResult<number> {
    return this.moveNext() ? { value: this.current, done: false } : { value: undefined, done: true };
  }

  [Symbol.dispose](): void {
    disposeResource(this, this.dispose);
  }
}
