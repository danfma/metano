import { isInt32, isString } from "metano-runtime";

export class IgnHost {
  private constructor() { }

  static plainInt32(x: number): number {
    return x;
  }

  static plainString(x: string): number {
    return 0;
  }

  static plain(x: number): number;
  static plain(x: string): number;
  static plain(...args: unknown[]): number {
    if (args.length === 1 && isInt32(args[0])) {
      return IgnHost.plainInt32(args[0] as number);
    }

    if (args.length === 1 && isString(args[0])) {
      return IgnHost.plainString(args[0] as string);
    }

    throw new Error("No matching overload for plain");
  }
}
