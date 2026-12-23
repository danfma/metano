/**
 * Prototype-level specialization of generic classes (#724): the classes below are shaped like
 * generated code, `$baseTypeArguments` included.
 */
import { describe, expect, test } from "bun:test";
import { ArgumentException } from "#/system/exceptions/argument-exception.ts";
import { Exception } from "#/system/exceptions/exception.ts";
import { NotSupportedException } from "#/system/exceptions/index.ts";
import { copyRecordWith } from "#/system/record-copy.ts";
import { DecimalDefaultType } from "#/system/reflection/decimal-type-defaults.ts";
import { getRuntimeType } from "#/system/reflection/get-runtime-type.ts";
import { getRuntimeTypeFromType } from "#/system/reflection/get-runtime-type-from-type.ts";
import { listType } from "#/system/collections/descriptors.ts";
import { nullableType } from "#/system/reflection/nullable-type.ts";
import { opaqueType } from "#/system/reflection/opaque-type.ts";
import { unsupportedType } from "#/system/reflection/unsupported-type.ts";
import {
  BooleanType,
  DecimalType,
  Int32Type,
  StringType,
} from "#/system/reflection/primitive-types.ts";
import { specialize } from "#/system/reflection/specialize.ts";
import {
  isSameClass,
  specializationOf,
  specializeClass,
  typeArgumentOf,
  typeArgumentsOf,
} from "#/system/reflection/specialize-class.ts";
import { UnknownType } from "#/system/reflection/well-known-types.ts";
import type { ClassType, RuntimeType } from "#/system/reflection/index.ts";

class Box<T> {
  readonly seenByConstructor: RuntimeType;

  constructor() {
    const typeArguments = typeArgumentsOf<readonly [RuntimeType<T>]>(new.target, Box);

    this.seenByConstructor = typeArguments?.[0] ?? UnknownType;
  }

  item(): RuntimeType<T> {
    return typeArgumentOf<T>(this, Box, 0);
  }
}

class IntBox extends Box<number> {
  static $baseTypeArguments(): readonly RuntimeType[] {
    return [Int32Type];
  }
}

/** `Mid<T> : Box<T>`, which passes its own argument on. */
class Mid<T> extends Box<T> {
  static $baseTypeArguments(typeArguments?: readonly RuntimeType[]): readonly RuntimeType[] {
    return [typeArguments?.[0] ?? UnknownType];
  }

  own(): RuntimeType<T> {
    return typeArgumentOf<T>(this, Mid, 0);
  }
}

class Leaf extends Mid<number> {
  static $baseTypeArguments(): readonly RuntimeType[] {
    return [Int32Type];
  }
}

/** `Pair<U, V> : Box<U>`, with a second argument of its own. */
class Pair<U, V> extends Box<U> {
  static $baseTypeArguments(typeArguments?: readonly RuntimeType[]): readonly RuntimeType[] {
    return [typeArguments?.[0] ?? UnknownType];
  }

  second(): RuntimeType<V> {
    return typeArgumentOf<V>(this, Pair, 1);
  }
}

/** A non-generic class under a generic one. */
class NamedIntBox extends IntBox {}

const openMessage =
  "`Box` was created without its type arguments; use `new (specializeClass(Box, [Int32Type]))(...)`.";

describe("specializeClass", () => {
  test("the constructor and the members see the type arguments", () => {
    const box = new (specializeClass(Box, [Int32Type]))<number>();

    expect(box.seenByConstructor).toBe(Int32Type);
    expect(box.item()).toBe(Int32Type);
  });

  test("an instance's constructor is the open class", () => {
    const box = new (specializeClass(Box, [Int32Type]))<number>();

    expect(box.constructor).toBe(Box);
    expect(box).toBeInstanceOf(Box);
  });

  test("is memoized on the identity of the class and of the arguments", () => {
    const first = specializeClass(Box, [Int32Type]);

    expect(specializeClass(Box, [Int32Type])).toBe(first);
    expect(specializeClass(Box, [StringType])).not.toBe(first);
    expect(specializeClass(Box, [DecimalType])).not.toBe(
      specializeClass(Box, [DecimalDefaultType]),
    );
  });

  test("answers the class itself without arguments and unwraps a specialization", () => {
    expect(specializeClass(Box, undefined)).toBe(Box);
    expect(specializeClass(specializeClass(Box, [Int32Type]), [StringType])).toBe(
      specializeClass(Box, [StringType]),
    );
  });

  test("copies no static", () => {
    class Counter {
      static count = 1;
    }

    const specialized = specializeClass(Counter, [Int32Type]);

    expect(specialized.count).toBe(1);
    expect(Object.hasOwn(specialized, "count")).toBe(false);
  });

  test("keeps the arguments of a copied record", () => {
    const box = new (specializeClass(Box, [Int32Type]))<number>();

    expect(copyRecordWith(box).item()).toBe(Int32Type);
  });

  test("a virtual call from a base constructor reads the derived class's arguments", () => {
    class Base {
      readonly seen: unknown;

      constructor() {
        this.seen = this.describe();
      }

      describe(): unknown {
        return undefined;
      }
    }

    class Derived<T> extends Base {
      override describe(): unknown {
        return typeArgumentOf<T>(this, Derived, 0);
      }
    }

    expect(new (specializeClass(Derived, [StringType]))<string>().seen).toBe(StringType);
  });

  test("closes a class with a private constructor or an abstract one", () => {
    class Sealed<T> {
      private constructor() {}

      static create<T>(): Sealed<T> {
        return new (specializationOf(this, Sealed))<T>();
      }

      item(): RuntimeType<T> {
        return typeArgumentOf<T>(this, Sealed, 0);
      }
    }

    abstract class Shape<T> {
      item(): RuntimeType<T> {
        return typeArgumentOf<T>(this, Shape, 0);
      }
    }

    class Square extends specializeClass(Shape, [StringType])<string> {}

    expect(specializeClass(Sealed, [Int32Type]).create<number>().item()).toBe(Int32Type);
    expect(new Square().item()).toBe(StringType);
  });
});

describe("open form", () => {
  test("a member read throws", () => {
    const box = new Box<number>();

    expect(() => box.item()).toThrow(NotSupportedException);
    expect(() => box.item()).toThrow(openMessage);
  });

  test("a constructor read answers UnknownType", () => {
    expect(new Box<number>().seenByConstructor).toBe(UnknownType);
  });

  test("a hand-written derived class of the open class reads none", () => {
    class Plain extends Box<number> {}

    expect(() => new Plain().item()).toThrow(openMessage);
  });
});

describe("inheritance", () => {
  test("a derived class states its base's arguments", () => {
    const box = new IntBox();

    expect(box.item()).toBe(Int32Type);
    expect(box.seenByConstructor).toBe(Int32Type);
  });

  test("a non-generic class under it inherits them", () => {
    expect(new NamedIntBox().item()).toBe(Int32Type);
  });

  test("a specialization states its base's arguments from its own", () => {
    const pair = new (specializeClass(Pair, [StringType, Int32Type]))<string, number>();

    expect(pair.second()).toBe(Int32Type);
    expect(pair.item() as RuntimeType).toBe(StringType);
    expect(pair.seenByConstructor as RuntimeType).toBe(StringType);
  });

  test("reading the open class first does not decide for a derived one", () => {
    expect(new Mid<string>().item() as RuntimeType).toBe(UnknownType);
    expect(new Leaf().item()).toBe(Int32Type);
    expect(new Leaf().own()).toBe(Int32Type);
    expect(() => new Mid<string>().own()).toThrow(NotSupportedException);
  });

  test("classes and parameters of the same name stay apart", () => {
    const Outer = (() => {
      class Box<T> {
        outer(): RuntimeType<T> {
          return typeArgumentOf<T>(this, Box, 0);
        }
      }

      return Box;
    })();

    class Inner extends Outer<number> {
      static $baseTypeArguments(): readonly RuntimeType[] {
        return [Int32Type];
      }
    }

    expect(new Inner().outer()).toBe(Int32Type);
    expect(() => typeArgumentOf(new Inner(), Box, 0)).toThrow(NotSupportedException);
  });

  test("a hand-written derived class of a specialization inherits its arguments", () => {
    class StringBox extends specializeClass(Box, [StringType])<string> {}

    expect(new StringBox().item()).toBe(StringType);
    expect(new StringBox().constructor).toBe(StringBox);
  });
});

describe("specializationOf", () => {
  class Money<T> {
    static create<T>(): Money<T> {
      return new (specializationOf(this, Money))<T>();
    }

    item(): RuntimeType<T> {
      return typeArgumentOf<T>(this, Money, 0);
    }
  }

  class Wallet extends Money<number> {}

  test("is the receiver when it specializes the declaring class", () => {
    const specialized = specializeClass(Money, [Int32Type]);

    expect(specializationOf(specialized, Money)).toBe(specialized);
    expect(specialized.create<number>().item()).toBe(Int32Type);
  });

  test("is the declaring class for no receiver, a derived class or a function", () => {
    const { create } = Money;

    expect(specializationOf(undefined, Money)).toBe(Money);
    expect(specializationOf(Wallet, Money)).toBe(Money);
    expect(specializationOf(() => 0, Money)).toBe(Money);
    expect(create<number>().constructor).toBe(Money);
  });
});

describe("isSameClass", () => {
  const ints = specializeClass(Box, [Int32Type]);
  const texts = specializeClass(Box, [StringType]);

  test("compares the class and its type arguments", () => {
    expect(isSameClass(new ints<number>(), new ints<number>())).toBe(true);
    expect(isSameClass(new ints<number>(), new texts<string>())).toBe(false);
    expect(isSameClass(new ints<number>(), new IntBox())).toBe(false);
    expect(isSameClass(new IntBox(), new IntBox())).toBe(true);
  });

  test("a side without arguments matches any", () => {
    expect(isSameClass(new Box<number>(), new ints<number>())).toBe(true);
    expect(isSameClass(new ints<number>(), new Box<number>())).toBe(true);
  });

  test("takes an argument the caller passed no descriptor for as matching any", () => {
    const missing = new (specializeClass(Box, [undefined as unknown as RuntimeType<number>]))();

    expect(isSameClass(missing, new ints<number>())).toBe(true);
    expect(isSameClass(new ints<number>(), missing)).toBe(true);
  });

  test("takes two descriptors of one primitive for one argument", () => {
    const left = new (specializeClass(Box, [DecimalType]))();
    const right = new (specializeClass(Box, [DecimalDefaultType]))();

    expect(isSameClass(left, right)).toBe(true);
  });

  test("matches an undescribed part at depth, on either side", () => {
    const undescribed = new (specializeClass(Box, [listType(unsupportedType("UserId"))]))();
    const described = new (specializeClass(Box, [listType(Int32Type)]))();

    expect(isSameClass(undescribed, described)).toBe(true);
    expect(isSameClass(described, undescribed)).toBe(true);
  });

  test("tells two described parts apart at depth", () => {
    const ints = new (specializeClass(Box, [listType(nullableType(Int32Type))]))();
    const texts = new (specializeClass(Box, [listType(nullableType(StringType))]))();

    expect(isSameClass(ints, texts)).toBe(false);
    expect(isSameClass(texts, ints)).toBe(false);
  });

  test("compares an opaqueType by name", () => {
    const versions = specializeClass(Box, [listType(opaqueType("System.Version"))]);
    const builders = specializeClass(Box, [listType(opaqueType("System.Text.StringBuilder"))]);

    expect(isSameClass(new versions(), new versions())).toBe(true);
    expect(isSameClass(new versions(), new builders())).toBe(false);
    expect(isSameClass(new versions(), new (specializeClass(Box, [listType(Int32Type)]))())).toBe(
      false,
    );
  });

  test("rejects null, undefined and a plain object", () => {
    const box = new ints<number>();

    expect(isSameClass(box, null)).toBe(false);
    expect(isSameClass(box, undefined)).toBe(false);
    expect(isSameClass(box, {})).toBe(false);
  });

  test("rejects an object without a prototype", () => {
    expect(isSameClass(new ints<number>(), Object.create(null))).toBe(false);
  });
});

describe("descriptors", () => {
  class Crate<T> {
    static get $runtimeType(): ClassType<Crate<unknown>> {
      return descriptor;
    }

    item(): RuntimeType<T> {
      return typeArgumentOf<T>(this, Crate, 0);
    }
  }

  const descriptor: ClassType<Crate<unknown>> = {
    kind: "class",
    name: "Crate",
    fullName: "App.Crate",
    namespace: "App",
    ctor: Crate,
    interfaces: [],
    typeParameters: ["T"],
    carriesTypeArguments: true,
    isAbstract: false,
    isValueType: false,
    test: (value: unknown): value is Crate<unknown> => value instanceof Crate,
  };

  const ofInt = specialize(descriptor, [Int32Type]);

  test("GetType of an instance answers the closed descriptor", () => {
    expect(getRuntimeType(new (specializeClass(Crate, [Int32Type]))())).toBe(ofInt);
    expect(getRuntimeType(new Crate())).toBe(descriptor);
  });

  test("typeof of a specialization answers the closed descriptor", () => {
    expect(getRuntimeTypeFromType(specializeClass(Crate, [Int32Type]))).toBe(ofInt);
    expect(getRuntimeTypeFromType(Crate)).toBe(descriptor);
  });

  test("a closed test reads the arguments of the instance", () => {
    expect(ofInt.test(new (specializeClass(Crate, [Int32Type]))())).toBe(true);
    expect(ofInt.test(new (specializeClass(Crate, [StringType]))())).toBe(false);
    expect(ofInt.test(new Crate())).toBe(true);
  });

  test("a closed test keeps a hand-written test that accepts null", () => {
    const nullable: ClassType<Crate<unknown>> = {
      ...descriptor,
      test: (value: unknown): value is Crate<unknown> => value === null || value instanceof Crate,
    };

    expect(specialize(nullable, [Int32Type]).test(null)).toBe(true);
  });

  test("an unflagged class answers its open descriptor to typeof and GetType alike", () => {
    class Plain<T> {
      static get $runtimeType(): ClassType<Plain<unknown>> {
        return plain;
      }

      declare readonly item: T;
    }

    const { carriesTypeArguments: _, ...rest } = descriptor;
    const plain = { ...rest, ctor: Plain } as ClassType<Plain<unknown>>;
    const specialized = specializeClass(Plain, [Int32Type]);

    expect(getRuntimeTypeFromType(specialized)).toBe(plain);
    expect(getRuntimeType(new specialized())).toBe(plain);
  });

  test("typeof of a specialization of a class extending null does not throw a TypeError", () => {
    class Rootless extends (null as unknown as new () => object) {
      static get $runtimeType(): ClassType<Crate<unknown>> {
        return descriptor;
      }
    }

    expect(() => getRuntimeTypeFromType(specializeClass(Rootless, [Int32Type]))).not.toThrow();
  });

  test("a descriptor of Metano < 6, which names a slot, is rejected", () => {
    const slotted = { ...descriptor, slot: "$typeArguments$Crate" };

    class Old {
      static get $runtimeType(): ClassType<Old> {
        return { ...slotted, ctor: Old } as unknown as ClassType<Old>;
      }
    }

    expect(() => specialize(slotted, [StringType])).toThrow(/generated by Metano < 6/);
    expect(() => specialize(slotted, [StringType])).toThrow(NotSupportedException);
    expect(() => getRuntimeType(new Old())).toThrow(/generated by Metano < 6/);
  });

  test("typeof of a specialization of a Metano < 6 class is rejected", () => {
    const { carriesTypeArguments: _, ...rest } = descriptor;

    class Old {
      static get $runtimeType(): ClassType<Old> {
        return { ...rest, ctor: Old, slot: "$typeArguments$Old" } as unknown as ClassType<Old>;
      }
    }

    expect(() => getRuntimeTypeFromType(specializeClass(Old, [Int32Type]))).toThrow(
      /generated by Metano < 6/,
    );
  });

  test("a `slot` that is not a name does not mark a descriptor of Metano < 6", () => {
    const handWritten = { ...descriptor, slot: () => undefined };

    expect(() => specialize(handWritten, [Int32Type])).not.toThrow();
  });

  test("a descriptor without the flag asks the prototype nothing", () => {
    const { carriesTypeArguments: _, ...unflagged } = descriptor;
    const crate = new (specializeClass(Crate, [StringType]))();

    expect(specialize(unflagged, [Int32Type]).test(crate)).toBe(true);
  });
});

describe("a prototype that takes no cache", () => {
  test("still answers the chain its class states", () => {
    class Sealed extends Box<number> {
      static $baseTypeArguments(): readonly RuntimeType[] {
        return [Int32Type];
      }
    }

    Object.freeze(Sealed.prototype);

    expect(typeArgumentsOf(Sealed, Box)).toEqual([Int32Type]);
    expect(typeArgumentsOf(Sealed, Box)).toEqual([Int32Type]);
  });
});

describe("chains", () => {
  test("an instance without arguments caches the miss on its class", () => {
    class Loose<T> {
      item(): RuntimeType<T> {
        return typeArgumentOf<T>(this, Loose, 0);
      }
    }

    class Derived extends Loose<number> {}

    expect(typeArgumentsOf(Derived, Loose)).toBeUndefined();
    expect(Object.getOwnPropertySymbols(Derived.prototype)).toHaveLength(1);
    expect(typeArgumentsOf(Derived, Loose)).toBeUndefined();
    expect(() => new Derived().item()).toThrow(NotSupportedException);
  });

  test("a cached miss does not hide the arguments of a specialization or of a subclass", () => {
    class Loose {}

    expect(typeArgumentsOf(Loose, Loose)).toBeUndefined();

    class Derived extends specializeClass(Loose, [Int32Type]) {}

    expect(typeArgumentsOf(Derived, Loose)).toEqual([Int32Type]);
    expect(typeArgumentsOf(specializeClass(Loose, [StringType]), Loose)).toEqual([StringType]);
  });

  test("closing a specialization again replaces its arguments", () => {
    class Fresh<T> {
      item(): RuntimeType<T> {
        return typeArgumentOf<T>(this, Fresh, 0);
      }
    }

    const texts = specializeClass(specializeClass(Fresh, [Int32Type]), [StringType]);

    expect(new texts<string>().item()).toBe(StringType);
  });

  test("keeps the arguments it was closed over when the array changes", () => {
    const typeArguments: RuntimeType[] = [BooleanType];
    const flags = specializeClass(Box, typeArguments);

    typeArguments[0] = StringType;

    expect(typeArgumentsOf(flags, Box)).toEqual([BooleanType]);
  });

  test("closing over no argument is the class itself", () => {
    expect(specializeClass(Box, [])).toBe(Box);
  });

  test("an inherited statement of base arguments is not the subclass's", () => {
    class Named extends IntBox {}

    const named = specializeClass(Named, [StringType]);

    expect(typeArgumentsOf(named, IntBox)).toBeUndefined();
    expect(typeArgumentsOf(named, Box)).toEqual([Int32Type]);
  });

  test("a class over a specialization keeps the specialization's arguments under its own", () => {
    class Hand extends specializeClass(Box, [Int32Type])<number> {}

    const hand = specializeClass(Hand, [StringType]);

    expect(typeArgumentsOf(hand, Hand)).toEqual([StringType]);
    expect(typeArgumentsOf(hand, Box)).toEqual([Int32Type]);
  });
});

describe("hand-written descriptors", () => {
  class Loose {}

  const descriptor: ClassType<Loose> = {
    kind: "class",
    name: "Loose",
    fullName: "App.Loose",
    namespace: "App",
    ctor: Loose,
    interfaces: [],
    typeParameters: ["T"],
    isAbstract: false,
    isValueType: false,
    test: (value: unknown): value is Loose => value === null || value instanceof Loose,
  };

  test("a closed test keeps a test that accepts null", () => {
    expect(specialize(descriptor, [Int32Type]).test(null)).toBe(true);
  });

  test("GetType closes a generic class descriptor through its closeFor", () => {
    class Closing {
      static get $runtimeType(): ClassType<Closing> {
        return closing;
      }
    }

    const closed: ClassType<Closing> = { ...descriptor, ctor: Closing, name: "Closed" };

    const closing = {
      ...descriptor,
      ctor: Closing,
      closeFor: () => closed,
    } as unknown as ClassType<Closing>;

    expect(getRuntimeType(new Closing())).toBe(closed);
  });

  test("typeof of a function with a null prototype is an ArgumentException", () => {
    const bare = function bare() {};

    bare.prototype = null;

    expect(() => getRuntimeTypeFromType(bare)).toThrow(ArgumentException);
  });
});

describe("the chain cache of a class over a built-in", () => {
  const typeArguments = Symbol.for("metano:type-arguments");

  class Failure<T> extends Error {
    item(): RuntimeType<T> {
      return typeArgumentOf<T>(this, Failure, 0);
    }
  }

  class Carried<T> extends Exception {
    item(): RuntimeType<T> {
      return typeArgumentOf<T>(this, Carried, 0);
    }
  }

  class Entries<T> extends Array<T> {}

  test("specializing writes nothing on the built-in prototypes", () => {
    const failure = new (specializeClass(Failure, [Int32Type]))<number>();
    const carried = new (specializeClass(Carried, [StringType]))<string>();

    typeArgumentsOf(specializeClass(Entries, [Int32Type]), Entries);
    expect(() => new Failure<number>().item()).toThrow(NotSupportedException);

    expect(failure.item()).toBe(Int32Type);
    expect(carried.item()).toBe(StringType);

    for (const builtIn of [Error, Exception, Array, Object]) {
      expect(Object.hasOwn(builtIn.prototype, typeArguments)).toBe(false);
    }
  });
});
