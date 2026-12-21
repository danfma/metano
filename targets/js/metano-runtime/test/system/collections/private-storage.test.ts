import { describe, expect, test } from "bun:test";

import {
  ConcurrentDictionary,
  Dictionary,
  FrozenDictionary,
  HashSet,
  ImmutableArray,
  ImmutableArrayBuilder,
  ImmutableDictionary,
  ImmutableDictionaryBuilder,
  ImmutableHashSet,
  ImmutableHashSetBuilder,
  ImmutableList,
  ImmutableListBuilder,
  List,
  Queue,
  ReadOnlyDictionary,
  ReadOnlyList,
  SortedDictionary,
  SortedList,
  SortedSet,
  Stack,
} from "#/system/collections/index.ts";
import { HashCore } from "#/system/collections/hash-core.ts";
import { ImmutableHashStorage } from "#/system/collections/immutable-storage.ts";
import { Lookup } from "#/system/linq/lookup.ts";
import { getRuntimeType } from "#/system/reflection/get-runtime-type.ts";
import { Int32Type } from "#/system/reflection/primitive-types.ts";

const dictionary = Dictionary.of([[1, 2]] as [number, number][]);
const sortedList = SortedList.of([[1, 2]] as [number, number][]);
const sortedSet = SortedSet.of([1, 2, 3]);

/** One instance of every runtime collection class whose state lives in `#private` fields. */
const instances: readonly [string, object][] = [
  ["List", List.of([1])],
  ["FixedSizeList", List.adopt([1], { fixedSize: true })],
  ["HashCore", new HashCore<number, number>()],
  ["ImmutableHashStorage", new ImmutableHashStorage<number, number>(null)],
  ["HashSet", HashSet.of([1])],
  ["Dictionary", dictionary],
  ["ConcurrentDictionary", new ConcurrentDictionary<number, number>()],
  ["Queue", new Queue<number>([1])],
  ["Stack", new Stack<number>([1])],
  ["SortedSet", SortedSet.of([1])],
  ["SortedSet view", sortedSet.getViewBetween(1, 2)],
  ["SortedDictionary", new SortedDictionary<number, number>([[1, 2]])],
  ["SortedList", sortedList],
  ["SortedList.keys", sortedList.keys],
  ["KeyCollection", dictionary.keys],
  ["ValueCollection", dictionary.values],
  ["ReadOnlyList", new ReadOnlyList<number>([1])],
  ["ReadOnlyDictionary", new ReadOnlyDictionary(dictionary)],
  ["FrozenDictionary", FrozenDictionary.from([[1, 2]] as [number, number][])],
  ["ImmutableList", ImmutableList.of([1])],
  ["ImmutableArray", ImmutableArray.of([1])],
  ["ImmutableDictionary", ImmutableDictionary.from([[1, 2]] as [number, number][])],
  ["ImmutableHashSet", ImmutableHashSet.of([1])],
  ["ImmutableListBuilder", new ImmutableListBuilder<number>()],
  ["ImmutableArrayBuilder", new ImmutableArrayBuilder<number>()],
  ["ImmutableDictionaryBuilder", new ImmutableDictionaryBuilder<number, number>()],
  ["ImmutableHashSetBuilder", new ImmutableHashSetBuilder<number>()],
  ["Lookup", new Lookup<number, number>(new HashCore<number, number[]>())],
];

describe("collection storage in #private fields", () => {
  test.each(instances)("%s has no own properties of any kind", (_name, instance) => {
    expect(Reflect.ownKeys(instance)).toEqual([]);
    expect(Object.keys(instance)).toEqual([]);
    expect(Object.getOwnPropertyNames(instance)).toEqual([]);
    expect({ ...instance }).toEqual({});
  });

  test.each(instances)("%s serializes without exposing its storage", (_name, instance) => {
    const json = JSON.stringify({ instance });

    expect(json).not.toContain("_items");
    expect(json).not.toContain("_store");
    expect(json).not.toContain("_version");
    expect(json).not.toContain("typeArguments");
  });
});

describe("the prototype accessors generated code and reflection read", () => {
  test("List._items is the backing array and _version counts the changes", () => {
    const items = [1, 2];
    const list = List.adopt(items);

    expect(list._items).toBe(items);
    expect(list._version).toBe(0);

    list.add(3);

    expect(list._items).toBe(items);
    expect(list._version).toBe(1);
  });

  test("the accessors are inherited from the prototype, not own properties", () => {
    const descriptor = Object.getOwnPropertyDescriptor(List.prototype, "_items");

    expect(descriptor?.get).toBeInstanceOf(Function);
    expect(descriptor?.set).toBeUndefined();
    expect(descriptor?.enumerable).toBe(false);
  });

  test("the accessors are read-only: a write does not change the list", () => {
    const list = List.of([1]);

    expect(() => {
      (list as unknown as { _items: number[] })._items = [9];
    }).toThrow(TypeError);

    expect(list.toArray()).toEqual([1]);
  });

  test("_version and the type-argument slot are read-only too", () => {
    const list = List.of([1], [Int32Type]);

    expect(() => {
      (list as unknown as { _version: number })._version = 9;
    }).toThrow(TypeError);

    expect(() => {
      (list as unknown as { $typeArguments$List: unknown }).$typeArguments$List = [];
    }).toThrow(TypeError);

    expect(list._version).toBe(0);
    expect(list.$typeArguments$List).toEqual([Int32Type]);
  });

  test("the type-argument slot is present through `in` and undefined without descriptors", () => {
    const list = List.of([1]);

    expect("$typeArguments$List" in list).toBe(true);
    expect(list.$typeArguments$List).toBeUndefined();
  });

  test("the accessors the other runtime classes read answer the storage", () => {
    const entries = new HashCore<number, number>();

    entries.set(1, 2);

    expect(dictionary.keys._source).toBe(dictionary);
    expect(entries._entries).toBeInstanceOf(Map);
    expect(entries._entries.get(1)).toBe(2);
    expect(sortedSet.getViewBetween(1, 2)._owner).toBe(sortedSet);
    expect(sortedSet._owner).toBe(sortedSet);
    expect(sortedList._keys).toEqual([1]);
    expect(sortedList._values).toEqual([2]);
  });

  test("a closed collection is recognized through the type-argument accessor", () => {
    const list = List.of([1], [Int32Type]);

    expect(list.$typeArguments$List).toEqual([Int32Type]);
    expect(getRuntimeType(list).typeArguments).toEqual([Int32Type]);
  });

  test("a subclass shares the base class storage", () => {
    class Names extends List<string> {}

    const names = new Names(["a"], [Int32Type]);

    names.add("b");

    expect(names.toArray()).toEqual(["a", "b"]);
    expect(names._version).toBe(1);
    expect(names.$typeArguments$List).toEqual([Int32Type]);
    expect(Reflect.ownKeys(names)).toEqual([]);
  });

  test("a receiver the constructor never ran for fails the brand check", () => {
    const list = List.of([1]);
    const impostor = Object.create(list) as List<number>;

    // The `#private` brand check rejects a receiver the constructor never ran for.
    expect(() => impostor.add(2)).toThrow(TypeError);
  });

  test("a Proxy receiver fails the brand check", () => {
    const proxied = new Proxy(List.of([1]), {});

    expect(() => proxied.add(2)).toThrow(TypeError);
  });
});
