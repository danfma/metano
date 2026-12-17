import { isInt32, isString } from "metano-runtime";
import type { IConv } from "./i-conv.js";

export class Converter implements IConv<number>, IConv<string> {
  declare private readonly _bump: number;

  constructor() {
    this._bump = 1;
  }

  private *convXTimes$iterator1_0(x: number, times: number = 2): Generator<number> {
    for (let i = 0; i < times; i++) {
      yield x;
    }
  }

  convXTimes(x: number, times: number): Iterable<number>;
  convXTimes(x: string, times: number): Iterable<string>;
  convXTimes(...args: unknown[]): any {
    if (args.length === 2 && isString(args[0]) && isInt32(args[1])) {
      const x = args[0] as string;
      const times = args[1] as number;

      return [x];
    }

    if (args.length >= 1 && args.length <= 2 && isInt32(args[0]) && (args[1] === undefined || isInt32(args[1]))) {
      return this.convXTimes$iterator1_0(args[0] as number, args[1] as number);
    }

    throw new Error("No matching overload for convXTimes");
  }

  private *convX$iterator1_0(x: number): Generator<number> {
    if (x < 0) {
      return;
    }

    yield (x + this._bump) | 0;
  }

  private *convX$iterator1_1(x: string): Generator<string> {
    yield x;
  }

  convX(x: number): Iterable<number>;
  convX(x: string): Iterable<string>;
  convX(...args: unknown[]): any {
    if (args.length === 1 && isInt32(args[0])) {
      return this.convX$iterator1_0(args[0] as number);
    }

    if (args.length === 1 && isString(args[0])) {
      return this.convX$iterator1_1(args[0] as string);
    }

    throw new Error("No matching overload for convX");
  }

  conv(x: string, times: number): Iterable<string>;
  conv(x: number): Generator<number>;
  conv(x: string): Generator<string>;
  conv(x: number, times?: number): Generator<number>;
  conv(...args: unknown[]): any {
    if (args.length === 2 && isString(args[0]) && isInt32(args[1])) {
      return this.convXTimes(args[0] as string, args[1] as number);
    }

    if (args.length === 1 && isInt32(args[0])) {
      return this.convX(args[0] as number);
    }

    if (args.length === 1 && isString(args[0])) {
      return this.convX(args[0] as string);
    }

    if (args.length >= 1 && args.length <= 2 && isInt32(args[0]) && (args[1] === undefined || isInt32(args[1]))) {
      return this.convXTimes(args[0] as number, args[1] as number);
    }

    throw new Error("No matching overload for conv");
  }
}
