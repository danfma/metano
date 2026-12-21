/**
 * `System.Collections.Generic.Queue<T>` (spec 011 FR-001, FR-006;
 * contracts/runtime-collections.md § `Queue<T>`): an array and a head index. `enqueue`
 * pushes, `dequeue` reads at the head and advances it; the consumed prefix is dropped once
 * it is at least half of the array, so both stay amortized O(1), interleaved too (2.x
 * lowered `Dequeue` to `shift`, O(n)).
 */
import type { CollectionType, RuntimeType } from "../reflection/runtime-type.ts";
import { closeCollectionFor } from "./close-collection.ts";
import { collectionTypeName } from "./collection-type-name.ts";
import { copyInto } from "./copy-to.ts";
import { elementEquals } from "./default-comparer.ts";
import type { IReadOnlyCollection } from "./interfaces.ts";
import {
  throwArgumentNull,
  throwEmptyQueue,
  throwModified,
  throwNegative,
} from "./throw-helpers.ts";

/*
 * Element reads cast `items[i] as T`: every read is of a slot from `#head` to the end of
 * the array, which hold the queued elements (the consumed slots before `#head` hold
 * `undefined` and are never read).
 */

/** A consumed prefix shorter than this is never compacted (it is cheaper to keep it). */
const MINIMUM_COMPACTION = 32;

let Queue$rt: CollectionType<Queue<unknown>> | undefined;

function openDescriptor(): CollectionType<Queue<unknown>> {
  return (Queue$rt ??= {
    kind: "collection",
    collection: "Queue",
    name: "Queue",
    fullName: "System.Collections.Generic.Queue",
    namespace: "System.Collections.Generic",
    ctor: Queue,
    typeArguments: [],
    variance: ["invariant"],
    interfaces: [{ collection: "IReadOnlyCollection", arguments: [0] }],
    test: (value: unknown): value is Queue<unknown> => value instanceof Queue,
    closeFor: (instance) => closeCollectionFor(openDescriptor(), instance),
  });
}

export class Queue<T> implements IReadOnlyCollection<T> {
  /** The queued elements are `#items[#head..]`; the slots before `#head` are consumed. */
  readonly #items: (T | undefined)[];
  #head: number;
  #version: number;
  readonly #typeArguments: readonly RuntimeType[] | undefined;

  constructor(items?: Iterable<T> | null, typeArguments?: readonly RuntimeType[] | null) {
    const initial = items === null || items === undefined ? [] : Array.from(items);

    this.#items = initial;
    this.#head = 0;
    this.#version = 0;
    this.#typeArguments = typeArguments ?? undefined;
  }

  /** The enumeration version, read by the enumerators of the runtime collections. */
  get _version(): number {
    return this.#version;
  }

  /** The type-argument slot that `getRuntimeType` and the reflection helpers read. */
  get $typeArguments$Queue(): readonly RuntimeType[] | undefined {
    return this.#typeArguments;
  }

  /** `new Queue<T>(collection)`: enqueues in order. */
  static from<T>(items: Iterable<T>, typeArguments?: readonly RuntimeType[] | null): Queue<T> {
    if (items === null || items === undefined) {
      throwArgumentNull("collection");
    }

    return new Queue<T>(items, typeArguments);
  }

  static withCapacity<T>(
    capacity: number,
    typeArguments?: readonly RuntimeType[] | null,
  ): Queue<T> {
    if (capacity < 0) {
      throwNegative("capacity");
    }

    return new Queue<T>(null, typeArguments);
  }

  /** The runtime type descriptor of the open `Queue<T>`: a data literal, built on first read. */
  static get $runtimeType(): RuntimeType {
    return openDescriptor();
  }

  get count(): number {
    return this.#items.length - this.#head;
  }

  enqueue(item: T): void {
    this.#items.push(item);
    this._bump();
  }

  dequeue(): T {
    const items = this.#items;
    const head = this.#head;

    if (head === items.length) {
      throwEmptyQueue();
    }

    return this._take(items, head);
  }

  peek(): T {
    if (this.#head === this.#items.length) {
      throwEmptyQueue();
    }

    return this.#items[this.#head] as T;
  }

  /** `TryDequeue(out item)`: `missingValue` is what C# stores when the queue is empty. */
  tryDequeue<D>(
    missingValue: D,
  ): readonly [found: true, value: T] | readonly [found: false, value: D] {
    const items = this.#items;
    const head = this.#head;

    return head === items.length ? [false, missingValue] : [true, this._take(items, head)];
  }

  tryPeek<D>(
    missingValue: D,
  ): readonly [found: true, value: T] | readonly [found: false, value: D] {
    return this.#head === this.#items.length
      ? [false, missingValue]
      : [true, this.#items[this.#head] as T];
  }

  contains(item: T): boolean {
    for (const queued of this) {
      if (elementEquals(queued, item)) {
        return true;
      }
    }

    return false;
  }

  clear(): void {
    this.#items.length = 0;
    this.#head = 0;
    this._bump();
  }

  copyTo(array: T[], arrayIndex?: number): void {
    copyInto(this.toArray(), array, arrayIndex ?? 0);
  }

  /** A detached copy, front to back (FR-055). */
  toArray(): T[] {
    return this.#items.slice(this.#head) as T[];
  }

  toJSON(): T[] {
    return this.toArray();
  }

  toString(): string {
    return collectionTypeName("System.Collections.Generic.Queue`1", ["T"], this.#typeArguments);
  }

  /** Front to back. */
  [Symbol.iterator](): IterableIterator<T> {
    return new QueueIterator(this);
  }

  /** The element `offset` places behind the head. Internal. */
  _at(offset: number): T {
    return this.#items[this.#head + offset] as T;
  }

  /** Removes the element at `head` of `items` (the caller's one read of `#items` and `#head`). */
  private _take(items: (T | undefined)[], head: number): T {
    const item = items[head] as T;
    const next = head + 1;

    items[head] = undefined;
    this.#head = next;
    this._compact(items, next);
    this._bump();

    return item;
  }

  /** Drops the consumed prefix once it is at least half of the array (amortized O(1)). */
  private _compact(items: (T | undefined)[], head: number): void {
    if (head === items.length) {
      items.length = 0;
      this.#head = 0;
    } else if (head >= MINIMUM_COMPACTION && head * 2 >= items.length) {
      items.splice(0, head);
      this.#head = 0;
    }
  }

  private _bump(): void {
    if (typeof __METANO_CHECKS__ === "undefined" || __METANO_CHECKS__) {
      this.#version++;
    }
  }
}

/** `Queue<T>`'s enumerator: front to back, any change makes the next step throw. */
class QueueIterator<T> implements IterableIterator<T> {
  private readonly _queue: Queue<T>;
  private readonly _expectedVersion: number;
  private _offset = 0;

  constructor(queue: Queue<T>) {
    this._queue = queue;
    this._expectedVersion =
      typeof __METANO_CHECKS__ === "undefined" || __METANO_CHECKS__ ? queue._version : 0;
  }

  next(): IteratorResult<T> {
    const queue = this._queue;

    if (
      (typeof __METANO_CHECKS__ === "undefined" || __METANO_CHECKS__) &&
      queue._version !== this._expectedVersion
    ) {
      throwModified();
    }

    if (this._offset >= queue.count) {
      return { done: true, value: undefined };
    }

    return { done: false, value: queue._at(this._offset++) };
  }

  [Symbol.iterator](): IterableIterator<T> {
    return this;
  }
}
