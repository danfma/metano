import { describe, expect, test } from "bun:test";
import { InvalidCastException } from "#/system/exceptions/invalid-cast-exception.ts";
import { castTo } from "#/system/reflection/cast-to.ts";
import { registerRuntimeType } from "#/system/reflection/constructor-descriptor.ts";
import {
  getRuntimeType,
  getRuntimeTypeRegistering,
} from "#/system/reflection/get-runtime-type.ts";
import { getRuntimeTypeFromType } from "#/system/reflection/get-runtime-type-from-type.ts";
import { implementsInterface } from "#/system/reflection/implements-interface.ts";
import type { ClassType, InterfaceType } from "#/system/reflection/runtime-type.ts";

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
