// zoo/badge.ts
import { HashCode } from "metano-runtime";
import type { ITagged } from "./i-tagged.js";

export class Badge implements ITagged {
  static readonly $typeName: string = "Zoo.Badge";
  static readonly $interfaces: readonly string[] = ["Zoo.ITagged"];

  get tag(): string {
    return "badge";
  }

  equals(other: any): boolean {
    return other != null && Object.getPrototypeOf(other) === Object.getPrototypeOf(this);
  }

  hashCode(): number {
    const hc = new HashCode();

    return hc.toHashCode();
  }
}

// zoo/dog.ts
import type { IPet } from "./i-pet.js";

export class Dog implements IPet {
  static readonly $typeName: string = "Zoo.Dog";
  static readonly $interfaces: readonly string[] = ["Zoo.IPet", "Zoo.INamed"];

  get name(): string {
    return "dog";
  }

  get friendly(): boolean {
    return true;
  }
}

// zoo/i-named.ts
import { implementsInterface, type InterfaceType } from "metano-runtime";

export interface INamed {
  readonly name: string;
}

export const INamed$runtimeType: InterfaceType<INamed> = {
  kind: "interface",
  name: "INamed",
  fullName: "Zoo.INamed",
  namespace: "Zoo",
  baseInterfaces: [],
  plainImplementers: [],
  test: (v: unknown): v is INamed => implementsInterface(v, INamed$runtimeType),
};

// zoo/i-pet.ts
import { implementsInterface, type InterfaceType } from "metano-runtime";
import { INamed$runtimeType, type INamed } from "./i-named.js";

export interface IPet extends INamed {
  readonly friendly: boolean;
}

export const IPet$runtimeType: InterfaceType<IPet> = {
  kind: "interface",
  name: "IPet",
  fullName: "Zoo.IPet",
  namespace: "Zoo",
  baseInterfaces: [
    () => INamed$runtimeType,
  ],
  plainImplementers: [],
  test: (v: unknown): v is IPet => implementsInterface(v, IPet$runtimeType),
};

// zoo/i-tagged.ts
import { implementsInterface, type InterfaceType } from "metano-runtime";

export interface ITagged {
  readonly tag: string;
}

export const ITagged$runtimeType: InterfaceType<ITagged> = {
  kind: "interface",
  name: "ITagged",
  fullName: "Zoo.ITagged",
  namespace: "Zoo",
  baseInterfaces: [],
  plainImplementers: [],
  test: (v: unknown): v is ITagged => implementsInterface(v, ITagged$runtimeType),
};

export function isITagged(value: unknown): value is ITagged {
  if (value == null || typeof value !== "object") {
    return false;
  }

  const v = value as any;

  return typeof v.tag === "string";
}

export function assertITagged(value: unknown, message?: string): asserts value is ITagged {
  if (!isITagged(value)) {
    throw new TypeError(message ?? "Value is not a ITagged");
  }
}

// zoo/i-unasked.ts
export interface IUnasked {
  readonly x: number;
}

// zoo/index.ts
export { Badge } from "./badge.js";
export { Dog } from "./dog.js";
export { INamed$runtimeType } from "./i-named.js";
export type { INamed } from "./i-named.js";
export { IPet$runtimeType } from "./i-pet.js";
export type { IPet } from "./i-pet.js";
export { assertITagged, isITagged, ITagged$runtimeType } from "./i-tagged.js";
export type { ITagged } from "./i-tagged.js";
export type { IUnasked } from "./i-unasked.js";
export { Keeper } from "./keeper.js";
export { Puppy } from "./puppy.js";
export { Rock } from "./rock.js";

// zoo/keeper.ts
import { asType, castTo, isString, isType } from "metano-runtime";
import { INamed$runtimeType, type INamed } from "./i-named.js";
import { IPet$runtimeType, type IPet } from "./i-pet.js";
import { ITagged$runtimeType } from "./i-tagged.js";

export class Keeper {
  static readonly $typeName: string = "Zoo.Keeper";

  private constructor() { }

  static isNamed(o: Object): boolean {
    return isType(o, INamed$runtimeType);
  }

  static isTagged(o: Object): boolean {
    return isType(o, ITagged$runtimeType);
  }

  static asPet(o: Object): IPet | null {
    return asType(o, IPet$runtimeType);
  }

  static named(o: Object): INamed {
    return castTo<INamed>(o, INamed$runtimeType);
  }

  static greetNamed(named: INamed): string {
    return named.name;
  }

  static greetText(text: string): string {
    return text;
  }

  static greet(named: INamed): string;
  static greet(text: string): string;
  static greet(...args: unknown[]): string {
    if (args.length === 1 && isType(args[0], INamed$runtimeType)) {
      return Keeper.greetNamed(args[0] as INamed);
    }

    if (args.length === 1 && isString(args[0])) {
      return Keeper.greetText(args[0] as string);
    }

    throw new Error("No matching overload for greet");
  }

  static kind(o: Object): string {
    return isType(o, IPet$runtimeType) ? "pet" : isType(o, INamed$runtimeType) ? "named" : "other";
  }
}

// zoo/puppy.ts
import { Dog } from "./dog.js";

export class Puppy extends Dog {
  static override readonly $typeName: string = "Zoo.Puppy";
  static override readonly $interfaces: readonly string[] = ["Zoo.IPet", "Zoo.INamed"];

  constructor() {
    super();
  }
}

// zoo/rock.ts
import type { IUnasked } from "./i-unasked.js";

export class Rock implements IUnasked {
  static readonly $typeName: string = "Zoo.Rock";

  get x(): number {
    return 1;
  }
}
