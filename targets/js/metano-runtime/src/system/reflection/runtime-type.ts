/**
 * The shapes of the runtime type descriptors (spec 011, `contracts/runtime-types.md`).
 * Types only: a descriptor is a data literal the compiler (or a runtime class) writes
 * out, so declaring one imports no code from this module.
 */

/** The .NET primitive a {@link PrimitiveType} describes. */
export type PrimitiveName =
  | "Boolean"
  | "Byte"
  | "SByte"
  | "Int16"
  | "UInt16"
  | "Int32"
  | "UInt32"
  | "Int64"
  | "UInt64"
  | "Single"
  | "Double"
  | "Decimal"
  | "BigInteger"
  | "Char"
  | "String"
  | "Guid"
  | "DateTime"
  | "DateTimeOffset"
  | "DateOnly"
  | "TimeOnly"
  | "TimeSpan";

/** The discriminant of every {@link RuntimeType}. */
export type RuntimeTypeKind = RuntimeType["kind"];

/** The members every descriptor has. Assignability is `isAssignableFrom`, not a method. */
export interface RuntimeTypeBase<T> {
  readonly kind: string;
  /** The C# simple name; a specialization renders `List<String>`. */
  readonly name: string;
  /** The C# full name with its namespace. */
  readonly fullName: string;
  readonly namespace: string;
  /** A self-contained test of a value against the type. */
  test(value: unknown): value is T;
  /** The type's default value; absent means `null`. */
  default?: (typeArguments?: ReadonlyArray<RuntimeType>) => T;
  /** The public parameterless constructor (`new T()`); absent means `MissingMethodException`. */
  readonly create?: (typeArguments?: ReadonlyArray<RuntimeType>) => T;
}

/** A class, record or struct lowered to a class, or a runtime exception class. */
export interface ClassType<T> extends RuntimeTypeBase<T> {
  readonly kind: "class";
  readonly ctor: abstract new (...args: never[]) => T;
  readonly base?: () => ClassType<unknown>;
  /** Direct and inherited interfaces, deduplicated, in declaration order. */
  readonly interfaces: ReadonlyArray<() => InterfaceType<unknown>>;
  /** The open definition's type parameters. */
  readonly typeParameters: ReadonlyArray<string>;
  /** The type arguments of a specialization. */
  readonly typeArguments?: ReadonlyArray<RuntimeType>;
  /**
   * The number of type parameters of the generic types the class is nested in, which come
   * first in {@link typeParameters} and {@link typeArguments}: its own follow them, and its
   * specialization holds only those. Absent: 0.
   */
  readonly containerArity?: number;
  /**
   * Instances carry type arguments on their prototype chain (`specializeClass`, or a base
   * the class states in `$baseTypeArguments`), so `getRuntimeType` and `isType` read them.
   */
  readonly carriesTypeArguments?: true;
  readonly isAbstract: boolean;
  /** A C# struct lowered to a class. */
  readonly isValueType: boolean;
}

export interface InterfaceType<T> extends RuntimeTypeBase<T> {
  readonly kind: "interface";
  readonly baseInterfaces: ReadonlyArray<() => InterfaceType<unknown>>;
  /** The `[PlainObject]` implementers, in a deterministic order. */
  readonly plainImplementers: ReadonlyArray<() => PlainObjectType<unknown>>;
}

export interface PlainObjectType<T> extends RuntimeTypeBase<T> {
  readonly kind: "plainObject";
  readonly guard: (value: unknown) => value is T;
}

export interface PrimitiveType<T> extends RuntimeTypeBase<T> {
  readonly kind: "primitive";
  readonly primitive: PrimitiveName;
}

export interface EnumType<T> extends RuntimeTypeBase<T> {
  readonly kind: "enum" | "stringEnum";
  readonly values: ReadonlyArray<T>;
  /** Parallel to {@link values}. */
  readonly names: ReadonlyArray<string>;
  readonly isFlags: boolean;
  /** The C# underlying type; absent for `Int32`. `Enum.Parse` / `ToObject` work in its width. */
  readonly underlying?: PrimitiveName;
  /**
   * A `[StringEnum]`'s members' C# values, parallel to {@link values}; absent when they are
   * their positions (0, 1, …).
   */
  readonly ordinals?: ReadonlyArray<number>;
}

/** A native array; the element type is erased. */
export interface ArrayType extends RuntimeTypeBase<unknown[]> {
  readonly kind: "array";
}

/**
 * An interface a collection class implements, by kind, with its type arguments as
 * indices into the instance's `$typeArguments$<Class>` slot (`null`: a wildcard, as
 * `Dictionary` tested as `IReadOnlyCollection<KeyValuePair<K, V>>`). Data, so a class's
 * descriptor literal imports nothing (spec 011 D30).
 */
export interface CollectionInterfaceEntry {
  readonly collection: CollectionKindName;
  readonly arguments: ReadonlyArray<number> | null;
}

export interface CollectionType<T> extends RuntimeTypeBase<T> {
  readonly kind: "collection";
  readonly collection: CollectionKindName;
  /** Class kinds: the collection interfaces the class implements (nominal interface tests). */
  readonly interfaces?: ReadonlyArray<CollectionInterfaceEntry>;
  /**
   * Class kinds: this descriptor closed over the type arguments an instance (or any object
   * with the class's `$typeArguments$<Class>` slot) carries, memoized; the open descriptor
   * when the slot is absent. `getRuntimeType` closes an instance's descriptor through it
   * without importing `system/collections` (D30).
   */
  readonly closeFor?: (instance: object) => CollectionType<T>;
  /** Classes only. */
  readonly ctor?: abstract new (
    ...args: never[]
  ) => T;
  /** `UnknownType` is the wildcard. */
  readonly typeArguments: ReadonlyArray<RuntimeType>;
  readonly variance: ReadonlyArray<"invariant" | "covariant">;
}

/** The collection a {@link CollectionType} describes. */
export type CollectionKindName =
  | "List"
  | "Dictionary"
  | "HashSet"
  | "Queue"
  | "Stack"
  | "ImmutableList"
  | "ImmutableArray"
  | "ImmutableListBuilder"
  | "ImmutableArrayBuilder"
  | "ImmutableHashSetBuilder"
  | "ImmutableDictionaryBuilder"
  | "SortedListView"
  | "ReadOnlyList"
  | "ImmutableHashSet"
  | "ImmutableDictionary"
  | "ReadOnlyDictionary"
  | "FrozenDictionary"
  | "SortedSet"
  | "SortedDictionary"
  | "SortedList"
  | "ConcurrentDictionary"
  | "IImmutableList"
  | "IImmutableSet"
  | "IImmutableDictionary"
  | "IList"
  | "ICollection"
  | "IReadOnlyList"
  | "IReadOnlyCollection"
  | "IDictionary"
  | "IReadOnlyDictionary"
  | "ISet"
  | "IReadOnlySet"
  | "KeyCollection"
  | "ValueCollection";

export interface TupleType<T = unknown[]> extends RuntimeTypeBase<T> {
  readonly kind: "tuple";
  readonly elements: ReadonlyArray<RuntimeType>;
}

export interface NullableType<T> extends RuntimeTypeBase<T | null> {
  readonly kind: "nullable";
  readonly inner: () => RuntimeType<T>;
}

export interface UnionType<T> extends RuntimeTypeBase<T> {
  readonly kind: "union";
  readonly cases: ReadonlyArray<() => RuntimeType>;
}

export interface DelegateType extends RuntimeTypeBase<(...args: never[]) => unknown> {
  readonly kind: "delegate";
}

/** The wildcard: its test always passes. */
export interface UnknownType extends RuntimeTypeBase<unknown> {
  readonly kind: "unknown";
}

/** `System.Object`: its test is `value != null`. */
export interface ObjectType extends RuntimeTypeBase<object> {
  readonly kind: "object";
}

/** A memoized nominal descriptor for concrete types without a emitted descriptor (#711). */
export interface OpaqueType extends RuntimeTypeBase<never> {
  readonly kind: "opaque";
  /** Set where the compiler could not describe the type ({@link unsupportedType}). */
  readonly isUndescribed?: true;
}

export type RuntimeType<T = unknown> =
  | ClassType<T>
  | InterfaceType<T>
  | PlainObjectType<T>
  | PrimitiveType<T>
  | EnumType<T>
  | ArrayType
  | CollectionType<T>
  | TupleType<T>
  | NullableType<unknown>
  | UnionType<T>
  | DelegateType
  | UnknownType
  | ObjectType
  | OpaqueType;
