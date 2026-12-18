import { describe, expect, test } from "bun:test";
import { Dictionary } from "#/system/collections/dictionary.ts";
import { ReadOnlyDictionary } from "#/system/collections/read-only-dictionary.ts";
import { Int32Type, StringType } from "#/system/reflection/primitive-types.ts";

// Messages and results read from .NET 10 (ReadOnlyDictionaryProbes, #416).

/** Reads the protected `Dictionary`, as a C# subclass does. */
class Exposed extends ReadOnlyDictionary<string, number> {
  get wrapped(): unknown {
    return this.dictionary;
  }
}

const source = (): Dictionary<string, number> =>
  Dictionary.of([
    ["a", 1],
    ["b", 2],
  ]);

describe("ReadOnlyDictionary", () => {
  test("is a live view over its source", () => {
    const wrapped = source();
    const view = new ReadOnlyDictionary(wrapped);

    wrapped.set("c", 3);
    wrapped.remove("a");

    expect(view.count).toBe(2);

    expect([...view]).toEqual([
      ["b", 2],
      ["c", 3],
    ]);

    expect([...view.keys]).toEqual(["b", "c"]);
    expect([...view.values]).toEqual([2, 3]);
    expect(view.keys).toBe(view.keys);
    expect(view.values).toBe(view.values);
    expect(new Exposed(wrapped).wrapped).toBe(wrapped);
  });

  test("reads delegate to the source", () => {
    const view = new ReadOnlyDictionary(source());

    expect(view.get("b")).toBe(2);
    expect(view.containsKey("a")).toBe(true);
    expect(view.containsKey("z")).toBe(false);
    expect(view.tryGetValue("a", 0)).toEqual([true, 1]);
    expect(view.tryGetValue("z", 0)).toEqual([false, 0]);
    expect(view.getValueOrDefault("a")).toBe(1);
    expect(view.getValueOrDefault("z")).toBeNull();
    expect(view.getValueOrDefault("z", 9)).toBe(9);
    expect(view.keys.count).toBe(2);
    expect(view.keys.contains("b")).toBe(true);
    expect(() => view.get("z")).toThrow("The given key 'z' was not present in the dictionary.");
  });

  test("null arguments throw as .NET", () => {
    const view = new ReadOnlyDictionary(Dictionary.of<string | null, number>([["a", 1]]));

    expect(() => new ReadOnlyDictionary(null as never)).toThrow(
      "Value cannot be null. (Parameter 'dictionary')",
    );

    expect(() => view.get(null)).toThrow("Value cannot be null. (Parameter 'key')");
    expect(() => view.containsKey(null)).toThrow("Value cannot be null. (Parameter 'key')");
    expect(() => view.tryGetValue(null, 0)).toThrow("Value cannot be null. (Parameter 'key')");
  });

  test("every mutator throws and leaves the source alone", () => {
    const wrapped = source();
    const view = new ReadOnlyDictionary(wrapped);

    for (const action of [
      () => view.add("c", 3),
      () => view.set("a", 9),
      () => view.update("a", (current) => current + 9),
      () => view.updateReturningOld("a", (current) => current + 1),
      () => view.tryAdd("c", 3),
      () => view.remove("a"),
      () => view.remove("z"),
      () => view.clear(),
    ]) {
      expect(action).toThrow("Collection is read-only.");
    }

    expect(view.isReadOnly).toBe(true);

    expect([...wrapped]).toEqual([
      ["a", 1],
      ["b", 2],
    ]);
  });

  test("a compound write of a missing key throws the read's error first", () => {
    expect(() => new ReadOnlyDictionary(source()).update("z", (current) => current + 1)).toThrow(
      "The given key 'z' was not present in the dictionary.",
    );
  });

  test("tryAdd of a present key is false, as CollectionExtensions.TryAdd", () => {
    expect(new ReadOnlyDictionary(source()).tryAdd("a", 9)).toBe(false);
  });

  test("an enumeration sees the source change", () => {
    const wrapped = source();
    const view = new ReadOnlyDictionary(wrapped);

    expect(() => {
      for (const [key] of view) {
        wrapped.set(`${key}!`, 1);
      }
    }).toThrow("Collection was modified; enumeration operation may not execute.");
  });

  test("empty is one instance per construction", () => {
    const empty = ReadOnlyDictionary.empty<string, number>();

    expect(empty.count).toBe(0);
    expect(empty.containsKey("a")).toBe(false);
    expect(ReadOnlyDictionary.empty()).toBe(empty as never);

    const typed = ReadOnlyDictionary.empty([StringType, Int32Type]);

    expect(ReadOnlyDictionary.empty([StringType, Int32Type])).toBe(typed);
  });

  test("text and JSON", () => {
    const view = new ReadOnlyDictionary(source(), [StringType, Int32Type]);

    expect(view.toString()).toBe(
      "System.Collections.ObjectModel.ReadOnlyDictionary`2[System.String,System.Int32]",
    );

    expect(view.keys.toString()).toBe(
      "System.Collections.ObjectModel.ReadOnlyDictionary`2+KeyCollection[System.String,System.Int32]",
    );

    expect(view.values.toString()).toBe(
      "System.Collections.ObjectModel.ReadOnlyDictionary`2+ValueCollection[System.String,System.Int32]",
    );

    expect(JSON.stringify(view)).toBe('{"a":1,"b":2}');
  });
});
