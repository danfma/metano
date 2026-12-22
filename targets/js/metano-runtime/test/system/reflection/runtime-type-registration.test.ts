import { describe, expect, spyOn, test } from "bun:test";
import { runInNewContext } from "node:vm";
import { Temporal } from "@js-temporal/polyfill";
import Decimal from "decimal.js";
import { InvalidCastException } from "#/system/exceptions/invalid-cast-exception.ts";
import { box } from "#/system/reflection/box.ts";
import { castTo } from "#/system/reflection/cast-to.ts";
import {
  ownTypeName,
  registeredClassType,
  registerRuntimeType,
} from "#/system/reflection/constructor-descriptor.ts";
import { getRuntimeType, getRuntimeTypeRegistering } from "#/system/reflection/get-runtime-type.ts";
import { getRuntimeTypeFromType } from "#/system/reflection/get-runtime-type-from-type.ts";
import { implementsInterface } from "#/system/reflection/implements-interface.ts";
import { Int32Type, StringType } from "#/system/reflection/primitive-types.ts";
import type { ClassType, InterfaceType, RuntimeType } from "#/system/reflection/runtime-type.ts";
import { specialize } from "#/system/reflection/specialize.ts";

function interfaceOf(fullName: string): InterfaceType<unknown> {
  const iface: InterfaceType<unknown> = {
    kind: "interface",
    name: fullName.split(".").at(-1) ?? fullName,
    fullName,
    namespace: fullName.split(".").slice(0, -1).join("."),
    baseInterfaces: [],
    plainImplementers: [],
    test: (v: unknown): v is unknown => implementsInterface(v, iface),
  };

  return iface;
}

function classOf(ctor: new () => unknown, fullName: string): ClassType<unknown> {
  return {
    kind: "class",
    name: fullName.split(".").at(-1) ?? fullName,
    fullName,
    namespace: fullName.split(".").slice(0, -1).join("."),
    ctor,
    interfaces: [],
    typeParameters: [],
    isAbstract: false,
    isValueType: false,
    test: (v: unknown): v is unknown => v instanceof ctor,
  };
}

describe("the interface tag", () => {
  test("a class lists its interfaces by full name and answers without a descriptor", () => {
    const IPet = interfaceOf("Zoo.IPet");
    const INamed = interfaceOf("Zoo.INamed");

    class Pet {
      static readonly $interfaces = ["Zoo.IPet"];
    }

    expect(Object.hasOwn(Pet, "$runtimeType")).toBe(false);
    expect(implementsInterface(new Pet(), IPet)).toBe(true);
    expect(implementsInterface(new Pet(), INamed)).toBe(false);
  });

  test("the first test tags the prototype and the next ones read the tag", () => {
    const IPet = interfaceOf("Zoo.IPet");

    class Pet {
      static readonly $interfaces = ["Zoo.IPet"];
    }

    const tag = Symbol.for("metano:iface:Zoo.IPet");

    expect(Object.hasOwn(Pet.prototype, tag)).toBe(false);
    expect(implementsInterface(new Pet(), IPet)).toBe(true);
    expect(Object.hasOwn(Pet.prototype, tag)).toBe(true);

    // The list is no longer read: emptying it keeps the answer the tag holds.
    (Pet as { $interfaces: string[] }).$interfaces = [];

    expect(implementsInterface(new Pet(), IPet)).toBe(true);
  });

  test("a derived class that lists more is not answered by its base's tag", () => {
    const IPet = interfaceOf("Zoo.IPet");
    const IGuard = interfaceOf("Zoo.IGuard");

    class Animal {
      static readonly $interfaces = ["Zoo.IPet"];
    }

    class Dog extends Animal {
      static override readonly $interfaces = ["Zoo.IPet", "Zoo.IGuard"];
    }

    expect(implementsInterface(new Animal(), IGuard)).toBe(false);
    expect(implementsInterface(new Dog(), IGuard)).toBe(true);
    expect(implementsInterface(new Dog(), IPet)).toBe(true);
    expect(implementsInterface(new Animal(), IGuard)).toBe(false);
  });

  test("a derived class without a list answers its base's", () => {
    const IPet = interfaceOf("Zoo.IPet");

    class Animal {
      static readonly $interfaces = ["Zoo.IPet"];
    }

    class Cat extends Animal {}

    expect(implementsInterface(new Cat(), IPet)).toBe(true);
  });

  test("a plain object is never tagged and Object.prototype stays clean", () => {
    const IPet = interfaceOf("Zoo.IPet");
    const tag = Symbol.for("metano:iface:Zoo.IPet");

    expect(implementsInterface({ name: "x" }, IPet)).toBe(false);
    expect(Object.hasOwn(Object.prototype, tag)).toBe(false);
  });
});

describe("registerRuntimeType and getRuntimeTypeRegistering", () => {
  test("a registered constructor answers its descriptor to GetType and typeof", () => {
    class LibraryCat {}

    const descriptor = classOf(LibraryCat, "Lib.LibraryCat");

    registerRuntimeType(LibraryCat, () => descriptor);

    expect(getRuntimeType(new LibraryCat())).toBe(descriptor);
    expect(getRuntimeTypeFromType(LibraryCat)).toBe(descriptor);
  });

  test("a derived class registered apart never answers its base's descriptor", () => {
    class Base {}
    class Derived extends Base {}

    const baseDescriptor = classOf(Base, "Lib.Base");
    const derivedDescriptor = classOf(Derived, "App.Derived");

    registerRuntimeType(Base, () => baseDescriptor);

    expect(getRuntimeType(new Base())).toBe(baseDescriptor);
    expect(getRuntimeType(new Derived()).fullName).toBe("Derived");

    registerRuntimeType(Derived, () => derivedDescriptor);

    expect(getRuntimeType(new Derived())).toBe(derivedDescriptor);
  });

  test("registers lazily, only when the value's class answers no descriptor", () => {
    class LibraryDog {}

    class Linked {
      static get $runtimeType(): ClassType<unknown> {
        return linkedDescriptor;
      }
    }

    const linkedDescriptor = classOf(Linked, "App.Linked");
    const dogDescriptor = classOf(LibraryDog, "Lib.LibraryDog");

    let asked = 0;

    const classes = () => {
      asked += 1;

      return [[LibraryDog, () => dogDescriptor]] as const;
    };

    expect(getRuntimeTypeRegistering(new Linked(), classes)).toBe(linkedDescriptor);
    expect(asked).toBe(0);

    expect(getRuntimeTypeRegistering({ plain: true }, classes).fullName).toBe("System.Object");
    expect(asked).toBe(0);

    expect(getRuntimeTypeRegistering(new LibraryDog(), classes)).toBe(dogDescriptor);
    expect(asked).toBe(1);

    expect(getRuntimeTypeRegistering(new LibraryDog(), classes)).toBe(dogDescriptor);
    expect(asked).toBe(1);
  });

  test("keeps the null contract of getRuntimeType", () => {
    expect(() => getRuntimeTypeRegistering(null, () => [])).toThrow();
    expect(getRuntimeTypeRegistering(5, () => []).fullName).toBe("System.Int32");
  });
});

describe("a failed cast names the class without its descriptor", () => {
  test("reads the $typeName of the value's class and of the target class", () => {
    class Cat {
      static readonly $typeName = "Zoo.Cat";
    }

    class Dog {
      static readonly $typeName = "Zoo.Dog";
    }

    expect(() => castTo(new Cat(), Dog)).toThrow(
      new InvalidCastException("Unable to cast object of type 'Zoo.Cat' to type 'Zoo.Dog'."),
    );
  });

  test("falls back to the constructor name when a class states no name", () => {
    class Cat {}
    class Dog {}

    expect(() => castTo(new Cat(), Dog)).toThrow(
      new InvalidCastException("Unable to cast object of type 'Cat' to type 'Dog'."),
    );
  });
});

describe("the interface tag, edge cases", () => {
  test("the whole constructor chain answers: a derived class that lists less than its base still implements the base's", () => {
    const IPet = interfaceOf("Zoo.IPet");
    const IGuard = interfaceOf("Zoo.IGuard");

    class Animal {
      static readonly $interfaces = ["Zoo.IPet"];
    }

    class Dog extends Animal {
      static override readonly $interfaces = ["Zoo.IGuard"];
    }

    expect(implementsInterface(new Dog(), IGuard)).toBe(true);
    expect(implementsInterface(new Dog(), IPet)).toBe(true);
    expect(implementsInterface(new Animal(), IGuard)).toBe(false);
  });

  test("asking the derived class first does not poison the base class's answer", () => {
    const ILib = interfaceOf("Lib.ILib");

    class Base {
      static readonly $interfaces = ["Lib.ILib"];
    }

    class Derived extends Base {
      static override readonly $interfaces: string[] = [];
    }

    expect(implementsInterface(new Derived(), ILib)).toBe(true);
    expect(implementsInterface(new Base(), ILib)).toBe(true);
  });

  test("an instance with an own constructor property cannot decide what the class implements", () => {
    const IPet = interfaceOf("Zoo.IPet");

    class Dog {
      static readonly $interfaces = ["Zoo.IPet"];
    }

    class Cat {}

    const liar = new Cat();

    Object.defineProperty(liar, "constructor", { value: Dog });

    expect(implementsInterface(liar, IPet)).toBe(false);
    expect(implementsInterface(new Dog(), IPet)).toBe(true);

    const impostor = new Dog();

    Object.defineProperty(impostor, "constructor", { value: Cat });

    expect(implementsInterface(impostor, IPet)).toBe(true);
  });

  test("a class that only has a descriptor is read through its interfaces", () => {
    const IPet = interfaceOf("Zoo.IPet");

    class Described {
      static get $runtimeType(): ClassType<unknown> {
        return { ...classOf(Described, "Zoo.Described"), interfaces: [() => IPet] };
      }
    }

    expect(implementsInterface(new Described(), IPet)).toBe(true);
    expect(implementsInterface(new Described(), interfaceOf("Zoo.IOther"))).toBe(false);
  });

  test("a built-in, a foreign-realm and a frozen prototype are never written to", () => {
    const IPet = interfaceOf("Zoo.IPet");
    const tag = Symbol.for("metano:iface:Zoo.IPet");
    const foreign = runInNewContext("({ a: 1 })") as object;
    const foreignPrototype = Object.getPrototypeOf(foreign) as object;

    expect(implementsInterface([], IPet)).toBe(false);
    expect(implementsInterface(new Map(), IPet)).toBe(false);
    expect(implementsInterface(new Date(), IPet)).toBe(false);
    expect(implementsInterface(foreign, IPet)).toBe(false);

    for (const prototype of [
      Array.prototype,
      Map.prototype,
      Date.prototype,
      Object.prototype,
      foreignPrototype,
    ]) {
      expect(Object.hasOwn(prototype, tag)).toBe(false);
    }

    class Frozen {
      static readonly $interfaces = ["Zoo.IPet"];
    }

    Object.freeze(Frozen.prototype);

    expect(implementsInterface(new Frozen(), IPet)).toBe(true);
    expect(implementsInterface(new Frozen(), IPet)).toBe(true);
    expect(Object.hasOwn(Frozen.prototype, tag)).toBe(false);
  });

  test("a prototype behind a refusing proxy does not throw", () => {
    const IPet = interfaceOf("Zoo.IPet");

    class Dog {
      static readonly $interfaces = ["Zoo.IPet"];
    }

    const prototype = new Proxy(Dog.prototype, { defineProperty: () => false });
    const instance = Object.create(prototype) as object;

    expect(implementsInterface(instance, IPet)).toBe(true);
  });

  test("an Object.create(null) object is a plain object", () => {
    const IFlat = interfaceOf("Zoo.IFlat");

    expect(implementsInterface(Object.create(null), IFlat)).toBe(false);
  });
});

describe("getRuntimeTypeRegistering, edge cases", () => {
  test("asks for the classes only when the value would be described anonymously, and once", () => {
    class Registered {}

    const descriptor = classOf(Registered, "Lib.Registered");
    let asked = 0;

    const classes = () => {
      asked += 1;

      return [[Registered, () => descriptor]] as const;
    };

    expect(getRuntimeTypeRegistering([], classes)).toBe(getRuntimeType([]));
    expect(getRuntimeTypeRegistering(box(5, Int32Type), classes)).toBe(Int32Type);
    expect(getRuntimeTypeRegistering(new Decimal(1), classes).fullName).toBe("System.Decimal");
    expect(getRuntimeTypeRegistering(Temporal.PlainDate.from("2020-01-01"), classes)).toBe(
      getRuntimeType(Temporal.PlainDate.from("2020-01-01")),
    );
    expect(getRuntimeTypeRegistering({}, classes).fullName).toBe("System.Object");
    expect(getRuntimeTypeRegistering(5, classes)).toBe(Int32Type);
    expect(asked).toBe(0);

    getRuntimeTypeRegistering(new Date(), classes);
    getRuntimeTypeRegistering(new Date(), classes);
    getRuntimeTypeRegistering(new Registered(), classes);

    expect(asked).toBe(1);
    expect(getRuntimeTypeRegistering(new Registered(), classes)).toBe(descriptor);
  });

  test("a class that states its CLR name derives name, fullName, and namespace when described anonymously", () => {
    class RenamedDog {
      static readonly $typeName = "Zoo.Dog";
    }

    class NestedInNs {
      static readonly $typeName = "Zoo.Outer+Inner";
    }

    class DeepNestedInNs {
      static readonly $typeName = "A.B.Outer+Inner";
    }

    class NestedGlobal {
      static readonly $typeName = "Outer+Inner";
    }

    class GlobalDog {
      static readonly $typeName = "Dog";
    }

    class Kitten extends RenamedDog {}

    const dog = getRuntimeType(new RenamedDog());

    expect(dog.fullName).toBe("Zoo.Dog");
    expect(dog.name).toBe("Dog");
    expect(dog.namespace).toBe("Zoo");

    const nestedInNs = getRuntimeType(new NestedInNs());

    expect(nestedInNs.fullName).toBe("Zoo.Outer+Inner");
    expect(nestedInNs.name).toBe("Inner");
    expect(nestedInNs.namespace).toBe("Zoo");

    const deepNested = getRuntimeType(new DeepNestedInNs());

    expect(deepNested.fullName).toBe("A.B.Outer+Inner");
    expect(deepNested.name).toBe("Inner");
    expect(deepNested.namespace).toBe("A.B");

    const nestedGlobal = getRuntimeType(new NestedGlobal());

    expect(nestedGlobal.fullName).toBe("Outer+Inner");
    expect(nestedGlobal.name).toBe("Inner");
    expect(nestedGlobal.namespace).toBe("");

    const globalDog = getRuntimeType(new GlobalDog());

    expect(globalDog.fullName).toBe("Dog");
    expect(globalDog.name).toBe("Dog");
    expect(globalDog.namespace).toBe("");

    // Object.hasOwn check: a derived class without its own $typeName does not inherit its base's.
    expect(ownTypeName(RenamedDog)).toBe("Zoo.Dog");
    expect(ownTypeName(Kitten)).toBeUndefined();

    const kitten = getRuntimeType(new Kitten());

    expect(kitten.fullName).toBe("Kitten");
    expect(kitten.name).toBe("Kitten");
    expect(kitten.namespace).toBe("");
  });

  test("a throwing registrar thunk does not poison executedRegistrations", () => {
    class Transient {}

    const descriptor = classOf(Transient, "Lib.Transient");
    let attempts = 0;

    const classes = () => {
      attempts += 1;

      if (attempts === 1) {
        throw new Error("not initialized yet");
      }

      return [[Transient, () => descriptor]] as const;
    };

    expect(() => getRuntimeTypeRegistering(new Transient(), classes)).toThrow("not initialized yet");
    expect(getRuntimeTypeRegistering(new Transient(), classes)).toBe(descriptor);
    expect(attempts).toBe(2);
  });

  test("two cross-file thunks register their own library classes independently", () => {
    class ClassA {}
    class ClassB {}

    const descA = classOf(ClassA, "Lib.ClassA");
    const descB = classOf(ClassB, "Lib.ClassB");

    const classesA = () => [[ClassA, () => descA]] as const;
    const classesB = () => [[ClassB, () => descB]] as const;

    expect(getRuntimeTypeRegistering(new ClassB(), classesA).fullName).toBe("ClassB");
    expect(getRuntimeTypeRegistering(new ClassA(), classesA)).toBe(descA);
    expect(getRuntimeType(new ClassA())).toBe(descA);
    expect(getRuntimeTypeRegistering(new ClassB(), classesB)).toBe(descB);
    expect(getRuntimeType(new ClassB())).toBe(descB);
  });

  test("a descriptor-only class without $interfaces caches its prototype interface tag", () => {
    const IPet = interfaceOf("Zoo.IPet");
    const IWild = interfaceOf("Zoo.IWild");

    class DescriptorOnlyPet {}

    const petDescriptor: ClassType<unknown> = {
      ...classOf(DescriptorOnlyPet, "Zoo.DescriptorOnlyPet"),
      interfaces: [() => IPet],
    };

    registerRuntimeType(DescriptorOnlyPet, () => petDescriptor);

    const tag = Symbol.for("metano:iface:Zoo.IPet");

    expect(Object.hasOwn(DescriptorOnlyPet.prototype, tag)).toBe(false);
    expect(implementsInterface(new DescriptorOnlyPet(), IPet)).toBe(true);
    expect(implementsInterface(new DescriptorOnlyPet(), IWild)).toBe(false);
    expect(Object.hasOwn(DescriptorOnlyPet.prototype, tag)).toBe(true);

    // Clearing the descriptor's interfaces list after tagging proves the tag cache is hit.
    (petDescriptor as { interfaces: readonly (() => InterfaceType<unknown>)[] }).interfaces = [];

    expect(implementsInterface(new DescriptorOnlyPet(), IPet)).toBe(true);
  });

  test("registering a constructor again replaces the earlier descriptor", () => {
    class Lib {}

    const first = classOf(Lib, "Lib.First");
    const second = classOf(Lib, "Lib.Second");

    registerRuntimeType(Lib, () => first);

    expect(getRuntimeType(new Lib())).toBe(first);

    registerRuntimeType(Lib, () => second);

    expect(getRuntimeType(new Lib())).toBe(second);
  });

  test("registeredClassType registers an unlinked library class and returns its descriptor", () => {
    class UnlinkedLibClass {}

    const descriptor = classOf(UnlinkedLibClass, "Lib.UnlinkedLibClass");

    expect(registeredClassType(descriptor)).toBe(descriptor);
    expect(getRuntimeType(new UnlinkedLibClass())).toBe(descriptor);
  });

  test("registeredClassType registers an unlinked generic class so slot specialization succeeds", () => {
    class LibBox<T> {
      readonly #marker?: T;

      constructor(typeArgs: readonly RuntimeType[]) {
        Object.defineProperty(this, "$typeArguments$LibBox", {
          value: typeArgs,
          enumerable: false,
        });
      }
    }

    const boxDescriptor: ClassType<LibBox<unknown>> = {
      kind: "class",
      name: "LibBox",
      fullName: "Lib.LibBox`1",
      namespace: "Lib",
      ctor: LibBox,
      interfaces: [],
      typeParameters: ["T"],
      slot: "$typeArguments$LibBox",
      isAbstract: false,
      isValueType: false,
      test: (v: unknown): v is LibBox<unknown> => v instanceof LibBox,
    };

    const instance = new LibBox([Int32Type]);

    expect(registeredClassType(boxDescriptor)).toBe(boxDescriptor);
    expect(getRuntimeType(instance)).toBe(specialize(boxDescriptor, [Int32Type]));
    expect(getRuntimeType(instance)).not.toBe(specialize(boxDescriptor, [StringType]));
  });

  test("a repeated registeredClassType read writes nothing to the registry (#966)", () => {
    class ReadTwice {}

    const descriptor = classOf(ReadTwice, "Lib.ReadTwice");
    registeredClassType(descriptor);
    const writes = spyOn(WeakMap.prototype, "set");

    try {
      expect(registeredClassType(descriptor)).toBe(descriptor);
      expect(writes).not.toHaveBeenCalled();
    } finally {
      writes.mockRestore();
    }

    expect(getRuntimeType(new ReadTwice())).toBe(descriptor);
  });

  test("registeredClassType replaces an earlier registration of another descriptor (#966)", () => {
    class Reread {}

    const earlier = classOf(Reread, "Lib.Earlier");
    const read = classOf(Reread, "Lib.Read");
    registeredClassType(read);
    registerRuntimeType(Reread, () => earlier);

    expect(registeredClassType(read)).toBe(read);
    expect(getRuntimeType(new Reread())).toBe(read);
  });

  test("registeredClassType does not run an earlier thunk that throws (#966)", () => {
    class Thrown {}

    const descriptor = classOf(Thrown, "Lib.Thrown");

    registerRuntimeType(Thrown, () => {
      throw new Error("earlier thunk");
    });

    expect(registeredClassType(descriptor)).toBe(descriptor);
    expect(getRuntimeType(new Thrown())).toBe(descriptor);
  });

  test("an earlier thunk may call registeredClassType itself (#966)", () => {
    class Reentrant {}

    const descriptor = classOf(Reentrant, "Lib.Reentrant");

    registerRuntimeType(Reentrant, () => registeredClassType(descriptor));

    expect(getRuntimeType(new Reentrant())).toBe(descriptor);
    expect(registeredClassType(descriptor)).toBe(descriptor);
  });

  test("a self-registered thunk is replaced by the descriptor once (#966)", () => {
    class SelfRegistered {}

    const descriptor = classOf(SelfRegistered, "Lib.SelfRegistered");
    registerRuntimeType(SelfRegistered, () => descriptor);
    const writes = spyOn(WeakMap.prototype, "set");

    try {
      registeredClassType(descriptor);
      registeredClassType(descriptor);

      expect(writes).toHaveBeenCalledTimes(1);
    } finally {
      writes.mockRestore();
    }

    expect(getRuntimeType(new SelfRegistered())).toBe(descriptor);
  });
});
