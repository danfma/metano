import { describe, expect, test } from "bun:test";
import { Dictionary } from "#/system/collections/dictionary.ts";
import { FrozenDictionary } from "#/system/collections/frozen-dictionary.ts";
import { ImmutableArray } from "#/system/collections/immutable-array.ts";
import { ReadOnlyDictionary } from "#/system/collections/read-only-dictionary.ts";
import { StringComparer } from "#/system/collections/string-comparer.ts";
import { Int32Type, StringType } from "#/system/reflection/primitive-types.ts";

// Messages and results read from .NET 10 (FrozenDictionaryProbes, #416).

const ignoreCase = {
  equals: (a: string, b: string): boolean => a.toLowerCase() === b.toLowerCase(),
  getHashCode: (value: string): number => value.toLowerCase().length,
};

const pairs: (readonly [string, number])[] = [
  ["a", 1],
  ["b", 2],
];

describe("FrozenDictionary", () => {
  test("is a snapshot of its source", () => {
    const source = Dictionary.of(pairs);
    const frozen = FrozenDictionary.from(source);

    source.set("c", 3);
    source.set("a", 100);

    expect(frozen.count).toBe(2);
    expect(frozen.get("a")).toBe(1);
    expect(frozen.containsKey("c")).toBe(false);
    expect([...frozen]).toEqual(pairs);
  });

  test("reads", () => {
    const frozen = FrozenDictionary.from(pairs);

    expect(frozen.tryGetValue("a", 0)).toEqual([true, 1]);
    expect(frozen.tryGetValue("z", 0)).toEqual([false, 0]);
    expect(frozen.getValueOrDefault("z")).toBeNull();
    expect(frozen.getValueOrDefault("z", 7)).toBe(7);
    expect(() => frozen.get("z")).toThrow("The given key 'z' was not present in the dictionary.");
  });

  test("keys and values are ImmutableArrays built once", () => {
    const frozen = FrozenDictionary.from(pairs);

    expect(frozen.keys).toBeInstanceOf(ImmutableArray);
    expect(frozen.keys).toBe(frozen.keys);
    expect(frozen.keys.length).toBe(2);
    expect([...frozen.keys]).toEqual(["a", "b"]);
    expect([...frozen.values]).toEqual([1, 2]);
  });

  test("the comparer is the one given, never the source's", () => {
    const source = Dictionary.of([["A", 1]], ignoreCase);
    const inherited = FrozenDictionary.from(source);
    const insensitive = FrozenDictionary.from(source, ignoreCase);

    expect(inherited.containsKey("a")).toBe(false);
    expect(inherited.comparer.equals("x", "X")).toBe(false);
    expect(insensitive.containsKey("a")).toBe(true);
    expect(insensitive.comparer).toBe(ignoreCase);
  });

  test("the last pair of a key wins", () => {
    const repeated: (readonly [string, number])[] = [
      ["a", 1],
      ["b", 2],
      ["a", 3],
    ];

    expect([...FrozenDictionary.from(repeated)]).toEqual([
      ["a", 3],
      ["b", 2],
    ]);
  });

  test("selectors project and reject a repeated key", () => {
    const words = ["one", "three"];

    expect([...FrozenDictionary.fromKeys(words, (w) => w[0])]).toEqual([
      ["o", "one"],
      ["t", "three"],
    ]);

    expect([
      ...FrozenDictionary.fromSelectors(
        words,
        (w) => w,
        (w) => w.length,
      ),
    ]).toEqual([
      ["one", 3],
      ["three", 5],
    ]);

    expect(() => FrozenDictionary.fromKeys(["a", "a"], (w) => w)).toThrow(
      "An item with the same key has already been added. Key: a",
    );
  });

  test("both selectors run before a null key is rejected, as .NET does", () => {
    const failingElement = () => {
      throw new Error("element selector ran");
    };

    expect(() => FrozenDictionary.fromSelectors(["a"], () => null, failingElement)).toThrow(
      "element selector ran",
    );

    expect(() => FrozenDictionary.fromSelectors(["a"], () => null, (w) => w)).toThrow(
      "Value cannot be null. (Parameter 'key')",
    );
  });

  test("the element selector runs before a duplicate key is rejected", () => {
    const visited: string[] = [];

    expect(() => FrozenDictionary.fromSelectors(
      ["a", "a"],
      (word) => word,
      (word) => {
        visited.push(word);

        return word.length;
      },
    )).toThrow("An item with the same key has already been added. Key: a");

    expect(visited).toEqual(["a", "a"]);
  });

  test("a failing key selector prevents the element selector from running", () => {
    let selected = false;

    expect(() => FrozenDictionary.fromSelectors(
      ["a"],
      () => { throw new Error("key selector failed"); },
      () => {
        selected = true;

        return 1;
      },
    )).toThrow("key selector failed");

    expect(selected).toBe(false);
  });

  test("all factories accept StringComparer.ordinalIgnoreCase without widening keys", () => {
    const comparer = StringComparer.ordinalIgnoreCase;
    const entries: [string, number][] = [["A", 1], ["a", 2]];
    const copied: FrozenDictionary<string, number> = FrozenDictionary.from(entries, comparer);
    const keyed: FrozenDictionary<string, string> = FrozenDictionary.fromKeys(["A"], (word) => word, comparer);
    const projected: FrozenDictionary<string, number> = FrozenDictionary.fromSelectors(["A"], (word) => word, (word) => word.length, comparer);

    expect(copied.count).toBe(1);
    expect(copied.get("a")).toBe(2);
    expect(keyed.get("a")).toBe("A");
    expect(projected.get("a")).toBe(1);
    expect(copied.comparer).toBe(comparer);
    expect(keyed.comparer).toBe(comparer);
    expect(projected.comparer).toBe(comparer);

    expect(() => FrozenDictionary.fromKeys(["A", "a"], (word) => word, comparer)).toThrow("same key");
    expect(() => FrozenDictionary.fromSelectors(["A", "a"], (word) => word, (word) => word.length, comparer)).toThrow("same key");
  });

  test("null arguments throw as .NET", () => {
    expect(() => FrozenDictionary.from(null)).toThrow(
      "Value cannot be null. (Parameter 'source')",
    );

    expect(() => FrozenDictionary.fromKeys(null, (w: string) => w)).toThrow(
      "Value cannot be null. (Parameter 'source')",
    );

    expect(() => FrozenDictionary.fromKeys(["a"], null as never)).toThrow(
      "Value cannot be null. (Parameter 'keySelector')",
    );

    expect(() => FrozenDictionary.fromSelectors(["a"], (w) => w, null as never)).toThrow(
      "Value cannot be null. (Parameter 'elementSelector')",
    );

    const frozen = FrozenDictionary.from<string | null, number>([["a", 1]]);

    expect(() => frozen.get(null)).toThrow("Value cannot be null. (Parameter 'key')");
    expect(() => frozen.containsKey(null)).toThrow("Value cannot be null. (Parameter 'key')");

    expect(() => FrozenDictionary.from([[null, 1]])).toThrow(
      "Value cannot be null. (Parameter 'key')",
    );
  });

  test("the receiver is reused only under the same comparer", () => {
    const frozen = FrozenDictionary.from(pairs);
    const insensitive = FrozenDictionary.from(pairs, ignoreCase);

    expect(FrozenDictionary.from(frozen)).toBe(frozen);
    expect(FrozenDictionary.from(insensitive, ignoreCase)).toBe(insensitive);
    expect(FrozenDictionary.from(insensitive)).not.toBe(insensitive);
  });

  test("an empty default source is the shared empty instance", () => {
    const empty = FrozenDictionary.empty<string, number>();

    expect(empty.count).toBe(0);
    expect(empty.keys.length).toBe(0);
    expect(FrozenDictionary.from(new Dictionary<string, number>())).toBe(empty);
    expect(FrozenDictionary.from([], ignoreCase)).not.toBe(empty as never);

    const typed = FrozenDictionary.empty([StringType, Int32Type]);

    expect(FrozenDictionary.from([], null, [StringType, Int32Type])).toBe(typed);
  });

  test("every mutator throws", () => {
    const frozen = FrozenDictionary.from(pairs);

    for (const action of [
      () => frozen.add("c", 3),
      () => frozen.set("a", 9),
      () => frozen.update("a", (current) => current + 9),
      () => frozen.updateReturningOld("a", (current) => current + 1),
      () => frozen.tryAdd("c", 3),
      () => frozen.remove("a"),
      () => frozen.clear(),
    ]) {
      expect(action).toThrow("Specified method is not supported.");
    }

    expect(frozen.isReadOnly).toBe(true);
    expect(frozen.tryAdd("a", 9)).toBe(false);
  });

  test("copyTo checks the destination as .NET", () => {
    const frozen = FrozenDictionary.from(pairs);
    const target = new Array<readonly [string, number]>(3);

    frozen.copyTo(target, 1);

    expect(target.slice(1)).toEqual(pairs);

    expect(() => frozen.copyTo(new Array(1), 0)).toThrow(
      "Capacity was less than the current Count of elements. (Parameter 'destination')",
    );

    expect(() => frozen.copyTo(target, -1)).toThrow(
      "Specified argument was out of the range of valid values.",
    );

    expect(() => frozen.copyTo(target, 2)).toThrow(
      "Capacity was less than the current Count of elements.",
    );
  });

  test("wraps in a ReadOnlyDictionary", () => {
    const view = new ReadOnlyDictionary(FrozenDictionary.from(pairs));

    expect(view.count).toBe(2);
    expect(view.get("b")).toBe(2);
  });

  test("text and JSON", () => {
    const frozen = FrozenDictionary.from(pairs, null, [StringType, Int32Type]);

    expect(frozen.toString()).toBe(
      "System.Collections.Frozen.FrozenDictionary`2[System.String,System.Int32]",
    );

    expect(JSON.stringify(frozen)).toBe('{"a":1,"b":2}');
  });
});
