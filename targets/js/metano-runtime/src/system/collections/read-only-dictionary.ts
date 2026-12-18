/**
 * Mirrors `System.Collections.ObjectModel.ReadOnlyDictionary<TKey, TValue>`
 * (spec 001 FR-125): its own class (`instanceof Dictionary` is `false`, as
 * `is Dictionary<K, V>` in .NET), a live read-only view over another
 * dictionary. Reads, `count` and enumeration follow the source (a `Dictionary`
 * source throws on modification), lookups use the source's comparer, and every
 * mutator throws `NotSupportedException` (`Collection is read-only.`).
 */
import type { CollectionType, RuntimeType } from "../reflection/runtime-type.ts";
import { closeCollectionFor, emptyCollectionFor } from "./close-collection.ts";
import { collectionTypeName } from "./collection-type-name.ts";
import { KeyCollection, ValueCollection } from "./dictionary-views.ts";
import type { IDictionary, IReadOnlyDictionary } from "./interfaces.ts";
import { requireKey, throwArgumentNull, throwKeyNotFound, throwReadOnly } from "./throw-helpers.ts";

/**
 * What the view reads from its source. Every runtime dictionary has these, an
 * `ImmutableDictionary` (whose mutators are not `IDictionary`'s) included.
 */
export type DictionaryReads<K, V> = Pick<
  IReadOnlyDictionary<K, V>,
  "count" | "get" | "containsKey" | "tryGetValue" | typeof Symbol.iterator
>;

let ReadOnlyDictionary$rt: CollectionType<ReadOnlyDictionary<unknown, unknown>> | undefined;
let empty: ReadOnlyDictionary<unknown, unknown> | undefined;

/** What `Empty` reads: no entry, so an empty view pulls in no dictionary class. */
function noEntries<K, V>(): DictionaryReads<K, V> {
  return {
    count: 0,
    get: (key) => throwKeyNotFound(requireKey(key)),

    containsKey(key) {
      requireKey(key);

      return false;
    },

    tryGetValue(key, missingValue) {
      requireKey(key);

      return [false, missingValue];
    },

    [Symbol.iterator]: () => ([] as (readonly [K, V])[]).values(),
  };
}

export class ReadOnlyDictionary<K, V> implements IDictionary<K, V>, IReadOnlyDictionary<K, V> {
  declare readonly _source: DictionaryReads<K, V>;
  declare _keys: KeyCollection<K> | undefined;
  declare _values: ValueCollection<V> | undefined;
  declare readonly $typeArguments$ReadOnlyDictionary: readonly RuntimeType[] | undefined;

  /** `new ReadOnlyDictionary<K, V>(dictionary)`: `ArgumentNullException` (`dictionary`) for `null`. */
  constructor(dictionary: DictionaryReads<K, V>, typeArguments?: readonly RuntimeType[] | null) {
    if (dictionary === null || dictionary === undefined) {
      throwArgumentNull("dictionary");
    }

    Object.defineProperty(this, "_source", { value: dictionary });
    Object.defineProperty(this, "_keys", { value: undefined, writable: true });
    Object.defineProperty(this, "_values", { value: undefined, writable: true });
    Object.defineProperty(this, "$typeArguments$ReadOnlyDictionary", {
      value: typeArguments ?? undefined,
    });
  }

  /** `ReadOnlyDictionary<K, V>.Empty`: one instance per construction, built on first read. */
  static empty<K, V>(typeArguments?: readonly RuntimeType[] | null): ReadOnlyDictionary<K, V> {
    if (typeArguments) {
      return emptyCollectionFor(
        ReadOnlyDictionary.$openDescriptor,
        typeArguments,
        () => new ReadOnlyDictionary<K, V>(noEntries<K, V>(), typeArguments),
      );
    }

    empty ??= new ReadOnlyDictionary<unknown, unknown>(noEntries<unknown, unknown>());

    // The one empty instance serves every `K` / `V`: it holds no entry.
    return empty as ReadOnlyDictionary<K, V>;
  }

  /** The open descriptor, typed as the collection descriptor this class's closers take. */
  private static get $openDescriptor(): CollectionType<ReadOnlyDictionary<unknown, unknown>> {
    ReadOnlyDictionary$rt ??= {
      kind: "collection",
      collection: "ReadOnlyDictionary",
      name: "ReadOnlyDictionary",
      fullName: "System.Collections.ObjectModel.ReadOnlyDictionary",
      namespace: "System.Collections.ObjectModel",
      ctor: ReadOnlyDictionary,
      typeArguments: [],
      variance: ["invariant", "invariant"],
      interfaces: [
        { collection: "IDictionary", arguments: [0, 1] },
        { collection: "IReadOnlyDictionary", arguments: [0, 1] },
        { collection: "ICollection", arguments: null },
        { collection: "IReadOnlyCollection", arguments: null },
      ],
      test: (value: unknown): value is ReadOnlyDictionary<unknown, unknown> =>
        value instanceof ReadOnlyDictionary,
      closeFor: (instance) => closeCollectionFor(ReadOnlyDictionary.$openDescriptor, instance),
    };

    return ReadOnlyDictionary$rt;
  }

  static get $runtimeType(): RuntimeType<ReadOnlyDictionary<unknown, unknown>> {
    return ReadOnlyDictionary.$openDescriptor;
  }

  /** `protected IDictionary<K, V> Dictionary`: the wrapped source, for a subclass. */
  protected get dictionary(): IDictionary<K, V> {
    // C# only constructs the view over an `IDictionary`, so a subclass reads one.
    return this._source as IDictionary<K, V>;
  }

  get count(): number {
    return this._source.count;
  }

  get isReadOnly(): boolean {
    return true;
  }

  get keys(): KeyCollection<K> {
    return (this._keys ??= new KeyCollection<K>(this));
  }

  get values(): ValueCollection<V> {
    return (this._values ??= new ValueCollection<V>(this));
  }

  get(key: K): V {
    return this._source.get(key);
  }

  containsKey(key: K): boolean {
    return this._source.containsKey(key);
  }

  tryGetValue<D>(
    key: K,
    missingValue: D,
  ): readonly [found: true, value: V] | readonly [found: false, value: D] {
    return this._source.tryGetValue(key, missingValue);
  }

  getValueOrDefault(key: K): V | null;
  getValueOrDefault<D>(key: K, defaultValue: D): V | D;
  getValueOrDefault(key: K, defaultValue: unknown = null): unknown {
    return this.tryGetValue(key, defaultValue)[1];
  }

  set(_key: K, _value: V): never {
    return throwReadOnly();
  }

  /** `view[k] op= …`: the read throws first for a missing key, then the write. */
  update(key: K, _f: (current: V) => V): never {
    this.get(key);

    return throwReadOnly();
  }

  updateReturningOld(key: K, f: (current: V) => V): never {
    return this.update(key, f);
  }

  add(_key: K, _value: V): never {
    return throwReadOnly();
  }

  /** `CollectionExtensions.TryAdd`: `false` for a present key, else the `Add` throws. */
  tryAdd(key: K, _value: V): boolean {
    return this.containsKey(key) ? false : throwReadOnly();
  }

  remove(_key: K): never {
    return throwReadOnly();
  }

  clear(): never {
    return throwReadOnly();
  }

  /** `String(key)` → value. */
  toJSON(): Record<string, V> {
    const json: Record<string, V> = {};

    for (const [key, value] of this) {
      json[String(key)] = value;
    }

    return json;
  }

  /** The names of the nested `KeyCollection` / `ValueCollection` views. */
  viewTypeName(view: "KeyCollection" | "ValueCollection"): string {
    return collectionTypeName(
      `System.Collections.ObjectModel.ReadOnlyDictionary\`2+${view}`,
      ["TKey", "TValue"],
      this.$typeArguments$ReadOnlyDictionary,
    );
  }

  /** .NET's ``System.Collections.ObjectModel.ReadOnlyDictionary`2[TKey,TValue]`` text. */
  toString(): string {
    return collectionTypeName(
      "System.Collections.ObjectModel.ReadOnlyDictionary`2",
      ["TKey", "TValue"],
      this.$typeArguments$ReadOnlyDictionary,
    );
  }

  [Symbol.iterator](): Iterator<readonly [K, V]> {
    return this._source[Symbol.iterator]();
  }
}
