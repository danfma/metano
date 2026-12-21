/**
 * `System.Collections.Generic.HashSet<T>` (spec 011 FR-001, FR-006, D18, D30;
 * contracts/runtime-collections.md § `HashSet<T>`). Elements key through
 * `elementEquals` / `elementHashCode` (records by value, other objects by
 * reference) or a user `IEqualityComparer<T>`, over the shared `hash-core`, and
 * enumerate in insertion order.
 */
import type { CollectionType, RuntimeType } from "../reflection/runtime-type.ts";
import { closeCollectionFor } from "./close-collection.ts";
import { collectionTypeName } from "./collection-type-name.ts";
import { copyInto } from "./copy-to.ts";
import type { IEqualityComparer } from "./default-comparer.ts";
import { HashCore } from "./hash-core.ts";
import type { IReadOnlySet, ISet } from "./interfaces.ts";
import * as algebra from "./set-algebra.ts";
import { throwArgumentNull, throwModified, throwNegative } from "./throw-helpers.ts";

/* `findKey(item) as T` follows `has(item)`, so a stored element exists. */

let HashSet$rt: CollectionType<HashSet<unknown>> | undefined;

function openDescriptor(): CollectionType<HashSet<unknown>> {
  return (HashSet$rt ??= {
    kind: "collection",
    collection: "HashSet",
    name: "HashSet",
    fullName: "System.Collections.Generic.HashSet",
    namespace: "System.Collections.Generic",
    ctor: HashSet,
    typeArguments: [],
    variance: ["invariant"],
    interfaces: [
      { collection: "ISet", arguments: [0] },
      { collection: "IReadOnlySet", arguments: [0] },
      { collection: "ICollection", arguments: [0] },
      { collection: "IReadOnlyCollection", arguments: [0] },
    ],
    test: (value: unknown): value is HashSet<unknown> => value instanceof HashSet,
    closeFor: (instance) => closeCollectionFor(openDescriptor(), instance),
  });
}

export class HashSet<T> implements ISet<T>, IReadOnlySet<T> {
  readonly #store: HashCore<T, T>;
  #version: number;
  readonly #typeArguments: readonly RuntimeType[] | undefined;

  constructor(
    items?: Iterable<T> | null,
    comparer?: IEqualityComparer<T> | null,
    typeArguments?: readonly RuntimeType[] | null,
  ) {
    this.#store = new HashCore<T, T>(comparer);
    this.#version = 0;
    this.#typeArguments = typeArguments ?? undefined;

    if (items !== null && items !== undefined) {
      for (const item of items) {
        this.#store.set(item, item);
      }
    }
  }

  /** Read by the other runtime collection classes (`_store`). */
  get _store(): HashCore<T, T> {
    return this.#store;
  }

  /** The enumeration version, read by the enumerators of the runtime collections. */
  get _version(): number {
    return this.#version;
  }

  /** The type-argument slot that `getRuntimeType` and the reflection helpers read. */
  get $typeArguments$HashSet(): readonly RuntimeType[] | undefined {
    return this.#typeArguments;
  }

  /** A collection initializer or expression; duplicates collapse. */
  static of<T>(
    items: readonly T[],
    comparer?: IEqualityComparer<T> | null,
    typeArguments?: readonly RuntimeType[] | null,
  ): HashSet<T> {
    return new HashSet<T>(items, comparer, typeArguments);
  }

  /** `new HashSet<T>(collection[, comparer])`. */
  static from<T>(
    items: Iterable<T>,
    comparer?: IEqualityComparer<T> | null,
    typeArguments?: readonly RuntimeType[] | null,
  ): HashSet<T> {
    if (items === null || items === undefined) {
      throwArgumentNull("collection");
    }

    return new HashSet<T>(items, comparer, typeArguments);
  }

  /** `new HashSet<T>(capacity[, comparer])`: the capacity is evaluated and validated once. */
  static withCapacity<T>(
    capacity: number,
    comparer?: IEqualityComparer<T> | null,
    typeArguments?: readonly RuntimeType[] | null,
  ): HashSet<T> {
    if (capacity < 0) {
      throwNegative("capacity");
    }

    return new HashSet<T>(null, comparer, typeArguments);
  }

  /** The runtime type descriptor of the open `HashSet<T>`: a data literal, built on first read. */
  static get $runtimeType(): RuntimeType {
    return openDescriptor();
  }

  get count(): number {
    return this.#store.size;
  }

  get isReadOnly(): boolean {
    return false;
  }

  /** `true` when `item` was added; only an addition invalidates a running enumeration. */
  add(item: T): boolean {
    const added = this.#store.set(item, item);

    if (added) {
      this._bump();
    }

    return added;
  }

  remove(item: T): boolean {
    return this.#store.delete(item);
  }

  contains(item: T): boolean {
    return this.#store.has(item);
  }

  clear(): void {
    this.#store.clear();
  }

  /** `TryGetValue(equalValue, out actualValue)`: the stored element equal to `equalValue`. */
  tryGetValue<D>(
    equalValue: T,
    missingValue: D,
  ): readonly [found: true, value: T] | readonly [found: false, value: D] {
    return this.#store.has(equalValue)
      ? [true, this.#store.findKey(equalValue) as T]
      : [false, missingValue];
  }

  removeWhere(match: (item: T) => boolean): number {
    if (match === null || match === undefined) {
      throwArgumentNull("match");
    }

    let removed = 0;

    for (const item of Array.from(this.#store.keys())) {
      if (match(item) && this.#store.delete(item)) {
        removed++;
      }
    }

    return removed;
  }

  unionWith(other: Iterable<T>): void {
    for (const item of Array.from(requireOther(other))) {
      this.add(item);
    }
  }

  intersectWith(other: Iterable<T>): void {
    const kept = this._distinct(requireOther(other));

    for (const item of Array.from(this.#store.keys())) {
      if (!kept.contains(item)) {
        this.#store.delete(item);
      }
    }
  }

  exceptWith(other: Iterable<T>): void {
    for (const item of Array.from(requireOther(other))) {
      this.#store.delete(item);
    }
  }

  symmetricExceptWith(other: Iterable<T>): void {
    if (requireOther(other) === this) {
      this.clear();

      return;
    }

    for (const item of this._distinct(other)) {
      if (!this.#store.delete(item)) {
        this.add(item);
      }
    }
  }

  isSubsetOf(other: Iterable<T>): boolean {
    return algebra.isSubsetOf(this, other, (items) => this._distinct(items));
  }

  isSupersetOf(other: Iterable<T>): boolean {
    return algebra.isSupersetOf(this, other);
  }

  isProperSubsetOf(other: Iterable<T>): boolean {
    return algebra.isProperSubsetOf(this, other, (items) => this._distinct(items));
  }

  isProperSupersetOf(other: Iterable<T>): boolean {
    return algebra.isProperSupersetOf(this, other, (items) => this._distinct(items));
  }

  overlaps(other: Iterable<T>): boolean {
    return algebra.overlaps(this, other);
  }

  setEquals(other: Iterable<T>): boolean {
    return algebra.setEquals(this, other, (items) => this._distinct(items));
  }

  copyTo(array: T[], arrayIndex?: number): void {
    copyInto(this.toArray(), array, arrayIndex ?? 0);
  }

  /** A detached copy, in enumeration order (FR-055). */
  toArray(): T[] {
    return Array.from(this.#store.keys());
  }

  /** Initializer elements after a capacity / copy / comparer constructor, chainable. */
  initAdd(items: readonly T[]): this {
    for (const item of items) {
      this.add(item);
    }

    return this;
  }

  toJSON(): T[] {
    return this.toArray();
  }

  toString(): string {
    return collectionTypeName("System.Collections.Generic.HashSet`1", ["T"], this.#typeArguments);
  }

  [Symbol.iterator](): IterableIterator<T> {
    return new HashSetIterator(this);
  }

  /** `items` as a set with this set's comparer, deduplicated by its rule. */
  private _distinct(items: Iterable<T>): HashSet<T> {
    return items instanceof HashSet && items.#store.comparer === this.#store.comparer
      ? items
      : new HashSet<T>(items, this.#store.comparer);
  }

  private _bump(): void {
    if (typeof __METANO_CHECKS__ === "undefined" || __METANO_CHECKS__) {
      this.#version++;
    }
  }
}

/** `HashSet<T>`'s enumerator: insertion order; an addition makes the next step throw. */
class HashSetIterator<T> implements IterableIterator<T> {
  private readonly _set: HashSet<T>;
  private readonly _expectedVersion: number;
  private readonly _keys: Iterator<T>;

  constructor(set: HashSet<T>) {
    this._set = set;
    this._expectedVersion =
      typeof __METANO_CHECKS__ === "undefined" || __METANO_CHECKS__ ? set._version : 0;
    this._keys = set._store.keys();
  }

  next(): IteratorResult<T> {
    if (
      (typeof __METANO_CHECKS__ === "undefined" || __METANO_CHECKS__) &&
      this._set._version !== this._expectedVersion
    ) {
      throwModified();
    }

    return this._keys.next();
  }

  [Symbol.iterator](): IterableIterator<T> {
    return this;
  }
}

function requireOther<T>(other: Iterable<T>): Iterable<T> {
  if (other === null || other === undefined) {
    throwArgumentNull("other");
  }

  return other;
}
