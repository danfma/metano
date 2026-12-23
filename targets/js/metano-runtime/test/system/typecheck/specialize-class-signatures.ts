/**
 * The shapes generated code writes for a specialized generic class (#724), checked by tsgo
 * under `--strict`: nothing here runs.
 */
import { Int32Type } from "#/system/reflection/primitive-types";
import type { RuntimeType } from "#/system/reflection/runtime-type";
import {
  specializationOf,
  specializeClass,
  typeArgumentOf,
  typeArgumentsOf,
} from "#/system/reflection/specialize-class";
import { UnknownType } from "#/system/reflection/well-known-types";
import { type Equal, expectType } from "../../typecheck/type-assertions";

class Box<T> {
  readonly itemType: RuntimeType;

  constructor(readonly value: T) {
    const typeArguments = typeArgumentsOf<readonly [RuntimeType<T>]>(new.target, Box);

    this.itemType = typeArguments?.[0] ?? UnknownType;
  }

  item(): RuntimeType<T> {
    return typeArgumentOf<T>(this, Box, 0);
  }
}

export const box = new (specializeClass(Box, [Int32Type]))<number>(1);

expectType<Equal<typeof box, Box<number>>>();
expectType<Equal<ReturnType<typeof specializeClass<typeof Box>>, typeof Box>>();

// @ts-expect-error the constructor's own signature still checks the arguments
new (specializeClass(Box, [Int32Type]))<number>("text");

class Money<T> {
  private constructor(
    protected readonly selector: symbol,
    readonly amount: T,
  ) {}

  static readonly bySelector: unique symbol = Symbol("by");

  #secret = 0;

  secret(): number {
    return this.#secret;
  }

  static fromAmount<T>(amount: T): Money<T> {
    return new (specializationOf(this, Money))<T>(Money.bySelector, amount);
  }
}

export const money = specializeClass(Money, [Int32Type]).fromAmount<number>(5);

expectType<Equal<typeof money, Money<number>>>();

abstract class Shape<T> {
  static describe(): string {
    return "shape";
  }

  abstract area(): T;
}

class Square extends Shape<number> {
  static override describe(): string {
    return "square";
  }

  override area(): number {
    return 1;
  }
}

export const shape = specializeClass(Shape, [Int32Type]);

export const square: Square = new (specializeClass(Square, [Int32Type]))();

// @ts-expect-error a specialization of an abstract class is still abstract
new (specializeClass(Shape, [Int32Type]))<number>();
