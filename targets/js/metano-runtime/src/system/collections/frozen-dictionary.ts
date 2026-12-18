/**
 * Mirrors `System.Collections.Frozen.FrozenDictionary<TKey, TValue>` (spec 001
 * FR-125): a snapshot over its own `hash-core`, never changed after it is
 * built. Keys by `elementEquals` / `elementHashCode` or the comparer given to
 * the factory (a source dictionary's comparer is not inherited, as on .NET).
 * Entries enumerate in insertion order; .NET leaves the order unspecified.
 * Every mutator throws `NotSupportedException`.
 */
import { ArgumentOutOfRangeException } from "../exceptions/argument-out-of-range-exception.ts";
import type { CollectionType, RuntimeType } from "../reflection/runtime-type.ts";
import {
  canReuseCollectionTypeArguments,
  closeCollectionFor,
  collectionCopyTypeArguments,
  emptyCollectionFor,
} from "./close-collection.ts";
import { collectionTypeName } from "./collection-type-name.ts";
import {
  defaultEqualityComparerFor,
  type IEqualityComparer,
  normalizedComparer,
} from "./default-comparer.ts";
import { HashCore } from "./hash-core.ts";
import { ImmutableArray } from "./immutable-array.ts";
import type { IDictionary, IReadOnlyDictionary } from "./interfaces.ts";
import {
  requireKey,
  throwArgumentNull,
  throwDestinationTooShort,
  throwDuplicateKey,
  throwKeyNotFound,
  throwNotSupported,
} from "./throw-helpers.ts";

let FrozenDictionary$rt: CollectionType<FrozenDictionary<unknown, unknown>> | undefined;
let empty: FrozenDictionary<unknown, unknown> | undefined;

export class FrozenDictionary<K, V> implements IDictionary<K, V>, IReadOnlyDictionary<K, V> {
  declare readonly _store: HashCore<K, V>;
  declare _keys: ImmutableArray<K> | undefined;
  declare _values: ImmutableArray<V> | undefined;
  declare readonly $typeArguments$FrozenDictionary: readonly RuntimeType[] | undefined;

  /** Internal: the factories fill `store` and hand it over; nothing writes to it afterwards. */
  constructor(store: HashCore<K, V>, typeArguments: readonly RuntimeType[] | null | undefined) {
    Object.defineProperty(this, "_store", { value: store });
    Object.defineProperty(this, "_keys", { value: undefined, writable: true });
    Object.defineProperty(this, "_values", { value: undefined, writable: true });
    Object.defineProperty(this, "$typeArguments$FrozenDictionary", {
      value: typeArguments ?? undefined,
    });
  }

  /** `FrozenDictionary<K, V>.Empty`: one instance per construction, built on first read. */
  static empty<K, V>(typeArguments?: readonly RuntimeType[] | null): FrozenDictionary<K, V> {
    if (typeArguments) {
      return emptyCollectionFor(
        FrozenDictionary.$openDescriptor,
        typeArguments,
        () => new FrozenDictionary<K, V>(new HashCore<K, V>(), typeArguments),
      );
    }

    empty ??= new FrozenDictionary<unknown, unknown>(new HashCore<unknown, unknown>(), undefined);

    // The one empty instance serves every `K` / `V`: it holds no entry.
    return empty as FrozenDictionary<K, V>;
  }

  /**
   * `ToFrozenDictionary()` / `FrozenDictionary.Create`: the last pair of a key
   * wins. `source` itself comes back when it is already frozen with that comparer.
   */
  static from<K, V>(
    source: Iterable<readonly [K, V]> | null | undefined,
    comparer?: IEqualityComparer<NoInfer<K>> | null,
    typeArguments?: readonly RuntimeType[] | null,
  ): FrozenDictionary<K, V> {
    if (source === null || source === undefined) {
      throwArgumentNull("source");
    }

    const frozen = source instanceof FrozenDictionary ? source : undefined;

    if (
      frozen !== undefined &&
      canReuseCollectionTypeArguments(frozen.$typeArguments$FrozenDictionary, typeArguments) &&
      frozen._store.comparer === normalizedComparer(comparer)
    ) {
      // `instanceof` cannot narrow the type arguments: a frozen source of pairs holds `[K, V]`s.
      return frozen as FrozenDictionary<K, V>;
    }

    const store = new HashCore<K, V>(comparer);

    for (const [key, value] of source) {
      store.set(requireKey(key), value);
    }

    return FrozenDictionary.sealed(
      store,
      collectionCopyTypeArguments(frozen?.$typeArguments$FrozenDictionary, typeArguments),
    );
  }

  /** `ToFrozenDictionary(keySelector[, comparer])`: each element is its value; a repeated key throws. */
  static fromKeys<S, K>(
    source: Iterable<S> | null | undefined,
    keySelector: (item: S) => K,
    comparer?: IEqualityComparer<NoInfer<K>> | null,
    typeArguments?: readonly RuntimeType[] | null,
  ): FrozenDictionary<K, S> {
    return FrozenDictionary.keyed(source, keySelector, (item: S) => item, comparer, typeArguments);
  }

  /** `ToFrozenDictionary(keySelector, elementSelector[, comparer])`: a repeated key throws. */
  static fromSelectors<S, K, V>(
    source: Iterable<S> | null | undefined,
    keySelector: (item: S) => K,
    elementSelector: (item: S) => V,
    comparer?: IEqualityComparer<NoInfer<K>> | null,
    typeArguments?: readonly RuntimeType[] | null,
  ): FrozenDictionary<K, V> {
    return FrozenDictionary.keyed(source, keySelector, elementSelector, comparer, typeArguments);
  }

  /** The open descriptor, typed as the collection descriptor this class's closers take. */
  private static get $openDescriptor(): CollectionType<FrozenDictionary<unknown, unknown>> {
    FrozenDictionary$rt ??= {
      kind: "collection",
      collection: "FrozenDictionary",
      name: "FrozenDictionary",
      fullName: "System.Collections.Frozen.FrozenDictionary",
      namespace: "System.Collections.Frozen",
      ctor: FrozenDictionary,
      typeArguments: [],
      variance: ["invariant", "invariant"],
      interfaces: [
        { collection: "IDictionary", arguments: [0, 1] },
        { collection: "IReadOnlyDictionary", arguments: [0, 1] },
        { collection: "ICollection", arguments: null },
        { collection: "IReadOnlyCollection", arguments: null },
      ],
      test: (value: unknown): value is FrozenDictionary<unknown, unknown> =>
        value instanceof FrozenDictionary,
      closeFor: (instance) => closeCollectionFor(FrozenDictionary.$openDescriptor, instance),
    };

    return FrozenDictionary$rt;
  }

  static get $runtimeType(): RuntimeType<FrozenDictionary<unknown, unknown>> {
    return FrozenDictionary.$openDescriptor;
  }

  get count(): number {
    return this._store.size;
  }

  get isReadOnly(): boolean {
    return true;
  }

  get comparer(): IEqualityComparer<K> {
    return this._store.comparer ?? defaultEqualityComparerFor<K>();
  }

  get keys(): ImmutableArray<K> {
    return (this._keys ??= ImmutableArray.of(
      Array.from(this._store.keys()),
      this.$typeArguments$FrozenDictionary?.slice(0, 1),
    ));
  }

  get values(): ImmutableArray<V> {
    return (this._values ??= ImmutableArray.of(
      Array.from(this._store.values()),
      this.$typeArguments$FrozenDictionary?.slice(1, 2),
    ));
  }

  get(key: K): V {
    const value = this._store.get(requireKey(key));

    if (value === undefined && !this._store.has(key)) {
      throwKeyNotFound(key);
    }

    // Present (checked above): `undefined` only when `undefined` was stored.
    return value as V;
  }

  containsKey(key: K): boolean {
    return this._store.has(requireKey(key));
  }

  tryGetValue<D>(
    key: K,
    missingValue: D,
  ): readonly [found: true, value: V] | readonly [found: false, value: D] {
    const value = this._store.get(requireKey(key));

    return value !== undefined || this._store.has(key) ? [true, value as V] : [false, missingValue];
  }

  getValueOrDefault(key: K): V | null;
  getValueOrDefault<D>(key: K, defaultValue: D): V | D;
  getValueOrDefault(key: K, defaultValue: unknown = null): unknown {
    return this.tryGetValue(key, defaultValue)[1];
  }

  /** `CopyTo(destination, destinationIndex)`, checked as .NET slices the array into a span. */
  copyTo(destination: (readonly [K, V])[], destinationIndex = 0): void {
    if (destination === null || destination === undefined) {
      throwArgumentNull("destination");
    }

    if (destinationIndex < 0 || destinationIndex > destination.length) {
      throw new ArgumentOutOfRangeException();
    }

    if (destination.length - destinationIndex < this.count) {
      throwDestinationTooShort();
    }

    let position = destinationIndex;

    for (const entry of this) {
      destination[position++] = entry;
    }
  }

  set(_key: K, _value: V): never {
    return throwNotSupported();
  }

  /** `frozen[k] op= …`: the read throws first for a missing key, then the write. */
  update(key: K, _f: (current: V) => V): never {
    this.get(key);

    return throwNotSupported();
  }

  updateReturningOld(key: K, f: (current: V) => V): never {
    return this.update(key, f);
  }

  add(_key: K, _value: V): never {
    return throwNotSupported();
  }

  /** `CollectionExtensions.TryAdd`: `false` for a present key, else the `Add` throws. */
  tryAdd(key: K, value: V): boolean {
    return this.containsKey(key) ? false : this.add(key, value);
  }

  remove(_key: K): never {
    return throwNotSupported();
  }

  clear(): never {
    return throwNotSupported();
  }

  /** `String(key)` → value. */
  toJSON(): Record<string, V> {
    const json: Record<string, V> = {};

    for (const [key, value] of this) {
      json[String(key)] = value;
    }

    return json;
  }

  /** The type's name; .NET prints the internal implementation class it picked. */
  toString(): string {
    return collectionTypeName(
      "System.Collections.Frozen.FrozenDictionary`2",
      ["TKey", "TValue"],
      this.$typeArguments$FrozenDictionary,
    );
  }

  [Symbol.iterator](): Iterator<readonly [K, V]> {
    return this._store[Symbol.iterator]();
  }

  /** The selector factories, checking `source`, then each selector, as .NET does. */
  private static keyed<S, K, V>(
    source: Iterable<S> | null | undefined,
    keySelector: (item: S) => K,
    elementSelector: (item: S) => V,
    comparer: IEqualityComparer<K> | null | undefined,
    typeArguments: readonly RuntimeType[] | null | undefined,
  ): FrozenDictionary<K, V> {
    if (source === null || source === undefined) {
      throwArgumentNull("source");
    }

    if (typeof keySelector !== "function") {
      throwArgumentNull("keySelector");
    }

    if (typeof elementSelector !== "function") {
      throwArgumentNull("elementSelector");
    }

    const store = new HashCore<K, V>(comparer);

    for (const item of source) {
      // .NET runs both selectors before `Add` rejects the key.
      const candidate = keySelector(item);
      const value = elementSelector(item);
      const key = requireKey(candidate);

      if (store.has(key)) {
        throwDuplicateKey(key);
      }

      store.set(key, value);
    }

    return FrozenDictionary.sealed(store, typeArguments);
  }

  /** `store` as a dictionary; an empty one under the default comparer is `Empty`. */
  private static sealed<K, V>(
    store: HashCore<K, V>,
    typeArguments: readonly RuntimeType[] | null | undefined,
  ): FrozenDictionary<K, V> {
    return store.size === 0 && store.comparer === null
      ? FrozenDictionary.empty<K, V>(typeArguments)
      : new FrozenDictionary<K, V>(store, typeArguments);
  }
}
