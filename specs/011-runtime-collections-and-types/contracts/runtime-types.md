# Contract: `metano-runtime/system/reflection` and `metano-runtime/system/exceptions/*`

**Normative for**: FR-013–FR-029, FR-035, FR-036, FR-046–FR-053, NFR-003, NFR-006–NFR-009. Every emitted descriptor is a **typed data literal** in an exported const (`Foo$runtimeType` for a class too, since #960 / D32; only the runtime's own collections and exceptions keep a lazy `static get $runtimeType()`) that imports nothing from this module (except `implementsInterface` in an interface `test`); no `new Function`, no `eval`, no module-scope side effect, no computed-symbol class key (a `Symbol` key for the descriptor was considered and rejected: esbuild keeps every class with a computed-symbol member, research R13), no factory call at module scope. Thunks (`() => …`) break cycles and cross-module references. The memoized factories below (`nullableType`, `specialize`, `withImplementers`, the collection factories) are called only inside functions and getters. The shapes below are the ones research R13 measured as dropped by bun, esbuild, Rollup and webpack when unused, and as pulling no runtime code when used.

## `RuntimeType`

```ts
export interface RuntimeTypeBase<T> {
  readonly kind: RuntimeTypeKind;
  readonly name: string;        // C# simple name; a specialization renders "List<String>"
  readonly fullName: string;    // C# full name with namespace; type arguments by fullName
  readonly namespace: string;
  test(value: unknown): value is T;          // self-contained, duck-typed; isType delegates to it
  default?(): T;                             // value types only (numbers, bool, char, enums, decimal, Guid, Temporal, tuples, structs); absent on reference types (StringType has no default) -> null
  create?(typeArguments?: ReadonlyArray<RuntimeType>): T; // public parameterless ctor (new T()) on classes, value-type primitives, tuples, structs; absent -> MissingMethodException via createInstance
  // assignability is NOT a method: isAssignableFrom(target, source) in this module reads base / baseInterfaces / interfaces / typeArguments
}
export type ClassType<T> = RuntimeTypeBase<T> & {
  readonly kind: "class";
  readonly ctor: abstract new (...args: any[]) => T;
  readonly base?: () => ClassType<unknown>;
  readonly interfaces: ReadonlyArray<() => InterfaceType<unknown>>;   // direct + inherited, deduped, declaration order
  readonly typeParameters: ReadonlyArray<string>;                       // open definition only; a class nested in generic types lists theirs first (#915)
  readonly typeArguments?: ReadonlyArray<RuntimeType>;                  // specialization only; the containers' first, UnknownType for a slotted class's (#915)
  readonly containerArity?: number;                                     // count of the containers' type parameters leading typeParameters (#915); absent: 0. A name shows only the class's own arguments
  readonly carriesTypeArguments?: true;                                 // instances carry type arguments on the prototype chain (#724); absent: nothing walks it
  readonly slot?: string;                                               // "$typeArguments$<TS class name>" when the class defines a slot (never inferred from ctor.name); holds the class's own arguments only
  readonly isAbstract: boolean;
  readonly isValueType: boolean;                                        // C# struct lowered to a class
};
export type InterfaceType<T> = RuntimeTypeBase<T> & {
  readonly kind: "interface";
  readonly baseInterfaces: ReadonlyArray<() => InterfaceType<unknown>>;
  readonly plainImplementers: ReadonlyArray<() => PlainObjectType<unknown>>; // OD-8, deterministic order
};
export type PlainObjectType<T> = RuntimeTypeBase<T> & { readonly kind: "plainObject"; readonly guard: (v: unknown) => v is T; };
export type PrimitiveType<T> = RuntimeTypeBase<T> & { readonly kind: "primitive"; readonly primitive: PrimitiveName; };
export type EnumType<T> = RuntimeTypeBase<T> & { readonly kind: "enum" | "stringEnum"; readonly values: ReadonlyArray<T>; readonly names: ReadonlyArray<string>; /* parallel to values; boxed toString (FR-051) */ readonly isFlags: boolean; readonly underlying?: PrimitiveName; /* the C# underlying type, omitted for Int32: Enum.Parse / ToObject work in its width */ readonly ordinals?: ReadonlyArray<number>; /* a [StringEnum]'s members' C# values, parallel to values; omitted when they are the positions 0, 1, … */ };
export type ArrayType = RuntimeTypeBase<unknown[]> & { readonly kind: "array"; };              // erased element
export type CollectionType<T> = RuntimeTypeBase<T> & {
  readonly kind: "collection";
  readonly collection: "List" | "Dictionary" | "HashSet" | "Queue" | "Stack" | "ImmutableList" | "ReadOnlyList" | "ImmutableHashSet" | "ImmutableDictionary"
    | "SortedSet" | "SortedDictionary" | "SortedList" | "ConcurrentDictionary" // the 011h classes (FR-054)
    | "IImmutableList" | "IImmutableSet" | "IImmutableDictionary"
    | "IList" | "ICollection" | "IReadOnlyList" | "IReadOnlyCollection" | "IDictionary" | "IReadOnlyDictionary" | "ISet" | "IReadOnlySet"
    | "KeyCollection" | "ValueCollection";
  readonly ctor?: abstract new (...args: any[]) => T;                   // classes only
  readonly typeArguments: ReadonlyArray<RuntimeType>;                   // UnknownType = wildcard
  readonly variance: ReadonlyArray<"invariant" | "covariant">;          // identity vs assignability per argument (FR-008)
  readonly interfaces?: ReadonlyArray<{ readonly collection: string; readonly arguments: ReadonlyArray<number> | null }>; // class kinds: implemented interfaces by kind, arguments as slot indices (null = wildcard); data (D30)
  readonly closeFor?: (instance: object) => CollectionType<T>;          // class kinds: closed over an instance's $typeArguments$<Class> slot, memoized; what getRuntimeType calls (D30, W4-24 (f))
};
export type TupleType<T = unknown[]> = RuntimeTypeBase<T> & { readonly kind: "tuple"; readonly elements: ReadonlyArray<RuntimeType>; }; // ValueTuple; value type (invariant in covariant collection tests)
export type NullableType<T> = RuntimeTypeBase<T | null> & { readonly kind: "nullable"; readonly inner: () => RuntimeType<T>; };
export type UnionType<T> = RuntimeTypeBase<T> & { readonly kind: "union"; readonly cases: ReadonlyArray<() => RuntimeType>; }; // spec 010
export type DelegateType = RuntimeTypeBase<Function> & { readonly kind: "delegate"; };       // test: typeof function
export type UnknownType = RuntimeTypeBase<unknown> & { readonly kind: "unknown"; };            // wildcard; test always true
export type ObjectType = RuntimeTypeBase<object> & { readonly kind: "object"; };               // System.Object; test: v != null
export type OpaqueType = RuntimeTypeBase<never> & { readonly kind: "opaque"; };                // memoized nominal descriptor for concrete types without a descriptor (#711)
export type RuntimeType<T = unknown> = ClassType<T> | InterfaceType<T> | PlainObjectType<T> | PrimitiveType<T> | EnumType<T>
  | ArrayType | CollectionType<T> | TupleType<T> | NullableType<any> | UnionType<T> | DelegateType | UnknownType | ObjectType | OpaqueType;
```

`PrimitiveName` = `"Boolean" | "Byte" | "SByte" | "Int16" | "UInt16" | "Int32" | "UInt32" | "Int64" | "UInt64" | "Single" | "Double" | "Decimal" | "BigInteger" | "Char" | "String" | "Guid" | "DateTime" | "DateTimeOffset" | "DateOnly" | "TimeOnly" | "TimeSpan"`.

### Exported constants (plain literals, one per export, no factory call)

`BooleanType`, `ByteType`, …, `Int32Type`, `Int64Type`, `DoubleType`, `DecimalType`, `StringType`, `GuidType`, `DateTimeType`, …, `TimeSpanType`; `UnknownType`, `ObjectType`, `ArrayType`, `DelegateType`. The `Type` suffix keeps them from shadowing `String`, `Boolean`, `Symbol` and `Array`. Each is `export const Int32Type: PrimitiveType<number> = { kind: "primitive", name: "Int32", fullName: "System.Int32", namespace: "System", primitive: "Int32", test: isInt32, is: …, default: () => 0 };` (a literal referencing the `type-checking` helper; measured ≤ 0.2 KB gz with `isInt32`). Temporal constants test by tag: `test: (v) => Object.prototype.toString.call(v) === "[object Temporal.PlainDate]"` (the `Symbol.toStringTag` the polyfill and the native API expose); no `instanceof Temporal.*` anywhere in the runtime (the polyfill alone is 43–47 KB gz, research R13).

### Factories (memoized; never called at module scope)

There is **no** `classType` / `interfaceType` / `plainObjectType` / `enumType` / `unionType`: the compiler writes those descriptors out as literals (the `kind`, `name`, `fullName`, `namespace`, the thunks and a `test` closure), so a generated module that declares a descriptor imports nothing from `system/reflection`. Measured: one thrown exception costs 0.35 KB gz with a literal getter and 0.58 KB with a factory call in the getter (research R13); the ≤ 0.5 KB budget of NFR-008 holds only with the literal.

```ts
export function nullableType<T>(inner: RuntimeType<T>): NullableType<T>;         // memoized on inner
export function opaqueType(fullName: string): OpaqueType;                        // memoized on fullName; equal only to itself (#711 concrete types without a descriptor)
export function tupleType(elements: ReadonlyArray<RuntimeType>): TupleType;      // memoized on elements; invariant in collection covariance (#711)
// specialize: one function behind two signatures. Generated code uses the second to state the closed type, which TypeScript cannot derive from open and args (#910).
export function specialize<T>(open: ClassType<T>, args: ReadonlyArray<RuntimeType>): ClassType<T>;
export function specialize<Closed>(open: ClassType<unknown>, args: ReadonlyArray<RuntimeType>): ClassType<Closed>; // memoized on (open, ...args), after reconciling the arguments to the descriptor's shape (Compatibility, below) and reading a slotted class's container arguments as UnknownType; named by its own arguments (past open.containerArity); test checks open.test(v) && slotMatches(the instance's arguments, own arguments), the instance's arguments read from its prototype chain, else from open.slot ("Prototype specialization", below), each entry, UnknownType on either side matching anything, compared by isSameConstruction (the same descriptor, two descriptors of one primitive (`DecimalType` and `DecimalDefaultType`), or two built separately whose parts match in turn: nullable inner, tuple elements, a collection's or class's type arguments, UnknownType at a nested class's container position matching anything and every other position exactly); forwards the arguments to open.default and open.create when present
export function withImplementers<T>(iface: InterfaceType<T>, implementers: ReadonlyArray<PlainObjectType<unknown>>): InterfaceType<T>; // memoized; FR-019 cross-package
```

The collection factories (`listType`, `dictionaryType`, `hashSetType`, `queueType`, `stackType`, `immutableListType`, `readOnlyListType`, `immutableHashSetType`, `immutableDictionaryType`, `sortedSetType`, `sortedDictionaryType`, `sortedListType`, `concurrentDictionaryType` (stage 011h, FR-054), and the interface ones `iListType`, `iReadOnlyListType`, …) live in **`system/collections/descriptors.ts`**, next to the classes they name, so `reflection` never imports `collections` and the dependency graph stays acyclic (data-model.md § 4). Memoization: a `Map` per factory keyed by the tuple of argument identities (nested `Map`s), so `listType(StringType) === listType(StringType)` and `Type ==` is `===`.

### Operations

```ts
export const isType = <T>(value: unknown, type: RuntimeType<T>): value is T => type.test(value);  // no dispatch on kind
export function createInstance<T>(type: RuntimeType<T>): T;                        // FR-024: calls type.create(); throws MissingMethodException when absent
export function isAssignableFrom(target: RuntimeType, source: RuntimeType): boolean;  // Type.IsAssignableFrom; reads the data (including CollectionType classes & interfaces for nested collection covariance); type arguments and class specializations compared by isSameConstruction
export function asType<T>(value: unknown, type: RuntimeType<T>): T | null;   // FR-026
export function castTo<T>(value: unknown, type: RuntimeType<T>): T;          // FR-026; InvalidCastException
export function getRuntimeType(value: unknown): RuntimeType;                       // FR-018; the lowering of GetType()
export function registerRuntimeType(ctor: Constructor, getDescriptor: () => RuntimeType): void; // FR-018 / D32: associates ctor with its descriptor lazily
export function registeredClassType<T>(descriptor: ClassType<T>): ClassType<T>;      // FR-018 / D32: registers descriptor.ctor and returns descriptor at downstream reads of referenced library classes
export function getRuntimeTypeRegistering(value: unknown, classes: () => ReadonlyArray<readonly [Constructor, () => RuntimeType]>): RuntimeType; // FR-018 / D32: registers library classes on first anonymous fallback
export function getRuntimeTypeFromType(ctorOrDescriptor: unknown): RuntimeType;    // FR-047; hand-written counterpart of typeof(Foo); a specializeClass specialization answers the closed descriptor; ArgumentException otherwise
export function getNumberType(n: number): PrimitiveType<number>;                   // FR-048: Int32Type | DoubleType (a bigint answers Int64Type / UInt64Type / BigIntegerType by range)
export function enumFromRaw<E>(type: EnumType<E>, raw: unknown, ignoreCase?: boolean): E;   // FR-049: .NET-faithful Enum.ToObject (an integral number or bigint, wrapped to the underlying width) / Enum.Parse (the whole text as an in-range integer, else comma-separated names OR-ed in the underlying width; ArgumentException for an unknown name, OverflowException out of range); a [StringEnum] maps numbers through its ordinals, and an undeclared one returns String(raw)
export function box<T>(value: T, type: RuntimeType<T>): Boxed<T>;                   // FR-050: system/reflection/box.ts
export function unbox(value: unknown): unknown;                                    // FR-050 / FR-051: a box (brand field `$boxed === true`, not instanceof) -> raw, anything else unchanged; an object with an own `$boxed: true` is taken for a box (documented limit)
export function boxNullable<T>(value: T | null, type: RuntimeType<T>): Boxed<T> | null; // FR-050: evaluate-once form of `c === null ? null : box(c, type)`
export function tryFilter(filter: () => boolean): boolean;                  // FR-015: false when the filter throws
```

`getRuntimeType`, in order: `null` / `undefined` → throws `NullReferenceException`; a `Boxed` → its descriptor (`box.type`); `typeof === "number"` → `getNumberType(v)` (an integer in the int32 range → `Int32Type`; anything else → `DoubleType`; byte / short / int and `1.0` / `1` are indistinguishable); `"bigint"` → `Int64Type` inside the int64 range, `UInt64Type` inside the uint64 range, else `BigIntegerType` (spec 012 maps `long` / `ulong` / `BigInteger` to `bigint`); an object whose `Symbol.toStringTag` is `"Decimal"` → `DecimalType` (never `instanceof`, so decimal.js is not bundled); `"string"` → `StringType`; `"boolean"` → `BooleanType`; `"function"` → `DelegateType`; `Array.isArray` → `ArrayType`; the descriptor `ownRuntimeType(value.constructor)` finds (the constructor's registration, `registerRuntimeType` — including `registeredClassType(LibFoo$runtimeType)`, which downstream packages emit at reads of referenced library class descriptors such as `typeof(Lib.Foo)`, reified type arguments, folded struct `GetType()`, and questioned collection slots — first, else `Object.hasOwn(value.constructor, "$runtimeType")` → that getter's value (a runtime collection's or reified class's getter specializes from the **most-derived** `$typeArguments$<Class>` slot when present, after `UnknownType` for each of `containerArity` container arguments the slot does not hold); prototype `Object.prototype` / `null` → `ObjectType`; any other constructor → a memoized anonymous `ClassType` (`WeakMap`) whose `fullName`, `name` (after the last `.` or `+`), and `namespace` (before the last `.`, or `""` when none) are derived from the constructor's own `$typeName` (`Object.hasOwn(ctor, "$typeName")`) when present, else `constructor.name` with `namespace: ""`.

Each descriptor's `test` is self-contained: `class` → `v instanceof ctor` (plus pairwise type-argument comparison for a specialization of a reified class); `interface` → `implementsInterface(v, iface)` answers a class instance through a prototype symbol tag (`Symbol.for("metano:iface:" + iface.fullName)`) computed as the union of `$interfaces` over the constructor chain (falling back to descriptor `interfaces` for a descriptor-only class), and evaluates `plainImplementers` guards for plain objects; `plainObject` → `guard`; `primitive` → the validating helper; `collection` → `instanceof ctor` (or, for an interface kind, `instanceof` any implementing class) and per-argument identity / assignability by `variance` with an absent `$typeArguments$<Class>` or `UnknownType` as wildcard; `array` → `asArray(v) !== null` (`asArray` returns the backing array of a fixed-size adopted `List`, else the array itself, else `null`); `nullable` → `v === null || inner().test(v)`; `union` → OR of cases; `enum` → an integral number within the underlying type's range for a numeric enum, `[Flags]` included, and membership of `v` in `values` for a `stringEnum` (`isType` / `asType` / `castTo` have already unwrapped a `Boxed`; the literal imports at most the underlying type's validator; `(Color)99` is `true`, as in .NET; FR-049, amended in stage 011b); `delegate` → `typeof === "function"`; `unknown` → `true`; `object` → `v != null`.

### `Boxed` (FR-050, FR-051)

```ts
// system/reflection/box.ts: one small class; no module-scope effect; shaken when no boxing conversion exists
export class Boxed<T> {
  constructor(readonly value: T, readonly type: RuntimeType<T>) {}
  toString(): string { /* .NET enum formatting: the member name, "99" for an undeclared value, the whole number for a flags value with an undeclared bit (`(Perms)9` -> "9", as .NET 10 prints) */ }
  valueOf(): T { return this.value; }
  toJSON(): T { return this.value; }
}
```

`box(Color.Red, Color$runtimeType)` is emitted at a C# boxing conversion of an enum or `[InlineWrapper]` value (to `object`, `ValueType` or `Enum` only; a conversion to an interface, an enum without a descriptor and an interop-bound `object` slot stay raw); generic instantiations, plain numbers, strings and booleans stay raw; a nullable operand is `c === null ? null : box(c, E$runtimeType)` or `boxNullable`. `castTo`, `asType` and `isType` unwrap a `Boxed` **once**, before delegating to `.test` (so `o is Color c` and `(Color)o` work on both a box and a raw value; the enum `test` is an import-free membership test, FR-049; the compiler routes every direct `.test()` call through `isType`). With boxing on, a test on an operand of static type `object`, `ValueType` or `Enum` (`is E`, a type pattern, a constant pattern, a `switch` arm or `case` label) is `isBoxOf(v, E$runtimeType)` (a constant pattern adds `unbox(v) === C`), so a raw number there is not an `E`, as a boxed `int` is not in .NET; an interface operand uses `isType`, which accepts a box or a raw value (FR-049 as amended by stage 011b B3). `defaultEquals(box, box)` is `true` only for the **same type (compared by `fullName`, not descriptor identity) and an equal value**; `defaultEquals(box, raw)` is `false`, as in .NET, and `defaultHashCode(box)` is the hash of `box.value`, as .NET hashes a boxed enum like its raw value; `toString(box)` renders the enum member name (`names[values.indexOf(value)]`; for `isFlags` the comma-joined names of the set bits, `Read, Write`); the JSON writer serializes `box.value`. Generated code calls `unbox(v)` at `[Import]` / `[Emit]` / `Js.Code` / `dynamic` / `AsDynamic()` / `JsArray` / native-callback boundaries only when the argument's static type can hold a box and the compilation has a boxing conversion (shallow; FR-051).

### Compatibility: a nested type's descriptor across compiler versions (#915)

A class nested in generic types (`Outer<T>.Inner<U>`) is described in one of two shapes, and a library and the app that uses it may be generated by compilers that disagree on which:

| | before #915 | since #915 |
|---|---|---|
| `typeParameters` | the class's own (`["U"]`) | the containers' first, then its own (`["T", "U"]`) |
| `containerArity` | absent | the count of the containers' parameters (`1`) |
| a call site writes | `specialize(Inner$runtimeType, [StringType])` | `specialize(Inner$runtimeType, [Int32Type, StringType])` |
| `slot` | the class's own arguments | the class's own arguments (unchanged) |

`specialize` reconciles the two on a memo miss, so a memo hit costs nothing extra, and every argument list that means one construction names one descriptor:

- a descriptor with no `containerArity` and parameters, called with more arguments than it has parameters, drops the leading ones (the containers' arguments a newer call site writes, which an older descriptor does not know);
- a descriptor with a `containerArity`, called with exactly its own arguments (an older call site, or an instance's slot), gets `UnknownType` at the containers' positions;
- a descriptor that declares no parameters takes its arguments as given.

So with a library generated before #915 and an app generated since, `typeof`, `GetType()`, `IsAssignableFrom` and a collection `is` over the library's nested types agree across the packages as they do within one version. The reverse differs in one place: with a library generated since #915 and an app generated before, `GetType()` and type tests agree, but `typeof(Outer<int>.Inner<string>) ==` is `false` across the packages for a nested type **without a type-argument slot** (a struct, or a class that never reads its type arguments), because the older call site never wrote the container's `Int32Type` and a `==` compares descriptor identity (the `UnknownType` it pads is not the library's `Int32Type`). A slotted class agrees in both directions: its descriptor reads the containers' positions as `UnknownType` whatever a call site writes. `new T()` through a descriptor of another assembly is MS0001 either way. Regenerate a library with the compiler of the app that uses it. A runtime older than the compiler is unsupported (the runtime knows nothing of `containerArity`), and the peer range a generated package declares, `^<compiler version>`, enforces it for a published compiler. The two reconciling rules in `specialize` are a cross-version shim: remove them at the next major version, once libraries generated before #915 are no longer supported. A nested type with no type parameters of its own reads its open descriptor in both shapes, so there is nothing to reconcile.

## The interface tag (#960, D32)

`implementsInterface(value, iface)` answers a class instance by a boolean property on the instance's prototype, keyed `Symbol.for("metano:iface:" + iface.fullName)`, that it defines (`Reflect.defineProperty`, non-enumerable) the first time the pair is asked; every later test is one property read. Contract:

- The answer is the **union** over the constructor chain of the own `$interfaces` lists (full names; a list includes the interfaces its class inherits) and, for a constructor with no `$interfaces`, of its descriptor's `interfaces` (so a descriptor-only class works too). The constructor is read from `prototype.constructor`, never from the instance.
- Only the prototype of a Metano class is tagged: one whose constructor chain has an own `$interfaces` or an own or registered descriptor. A built-in (`Array.prototype`, `Map.prototype`, `Date.prototype`, `Temporal.*`), a third-party, or a foreign-realm `Object.prototype` is never written to, and on a frozen or refusing-proxy Metano prototype `Reflect.defineProperty` returns `false` without throwing (leaving the answer uncached); `Object.prototype` is never touched: a plain object is matched against the interface's `plainImplementers`.
- The key is `Symbol.for`, so the symbol is shared by every copy of the runtime, never garbage collected, and bounded by the number of distinct interface full names a program tests. Two interfaces of unrelated assemblies or versions that share a CLR `fullName` therefore match each other's tests, whereas `isAssignableFrom` compares descriptors by identity; a descriptor-only class shares the slot with the same name.
- A `false` is cached on the instance's own prototype only (a derived class may implement more than its base); a `true` is inherited through the chain.

## Emission shapes

```ts
// class (reached, since #960 / D32): an exported DATA LITERAL before the class, reading it through a getter; no reflection import, and the class never names it
import type { ClassType } from "metano-runtime/system/reflection";
export const Circle$runtimeType: ClassType<Circle> = {
  kind: "class", name: "Circle", fullName: "Geometry.Circle", namespace: "Geometry", get ctor() { return Circle; },
  base: () => Shape$runtimeType, interfaces: [() => IHasArea$runtimeType], typeParameters: [], isAbstract: false, isValueType: false,
  create: () => new Circle(),           // only with a public parameterless ctor
  test: (v: unknown): v is Circle => v instanceof Circle,
};
export class Circle extends Shape implements IHasArea {
  static override readonly $typeName = "Geometry.Circle";        // where the CLR full name is not the TS name, in a compilation that casts or is a library, and on a reached class: what a failed cast reports
  static readonly $interfaces = ["Geometry.IHasArea"];            // plain data: what `x is IHasArea` finds the class by (tagged on the prototype at the first test)
  static override get $runtimeType(): ClassType<Circle> { return Circle$runtimeType; }   // the link: in a compilation that asks GetType(), and in a program for a reached class that is no exception
  …
}
// a class of a referenced library carries no link: a file whose GetType() can meet one declares the registrations it passes
function $registerRuntimeTypes() { return [[LibCircle, () => LibCircle$runtimeType]] as const; }
getRuntimeTypeRegistering(shape, $registerRuntimeTypes);   // asks the function once, only for a value whose class would be described anonymously
// interface (reached): a separate exported literal in the interface's file; no annotation needed; the ONE descriptor that imports a reflection function
export interface IHasArea { readonly area: number; }
export const IHasArea$runtimeType: InterfaceType<IHasArea> = {
  kind: "interface", name: "IHasArea", fullName: "Geometry.IHasArea", namespace: "Geometry", baseInterfaces: [], plainImplementers: [() => AreaDto$runtimeType],
  test: (v: unknown): v is IHasArea => implementsInterface(v, IHasArea$runtimeType),   // the one reflection import an interface descriptor needs
};
// plain object (reached)
export interface AreaDto { area: number; }
export function isAreaDto(value: unknown): value is AreaDto { … }       // synthesized guard (TypeGuardBuilder)
export const AreaDto$runtimeType: PlainObjectType<AreaDto> = { kind: "plainObject", name: "AreaDto", fullName: "Geometry.AreaDto", namespace: "Geometry", guard: isAreaDto, test: isAreaDto };
// numeric enum (FR-044) + descriptor when reached
export const Color = { Red: 0, Green: 1 } as const;
export type Color = typeof Color[keyof typeof Color];
export const Color$runtimeType: EnumType<Color> = { kind: "enum", name: "Color", fullName: "Geometry.Color", namespace: "Geometry", values: [0, 1], names: ["Red", "Green"], isFlags: false, test: (v): v is Color => isInt32(v) };   // the .NET rule (FR-049): an integral number in the underlying range, through the underlying type's validator (its only import); isType / asType / castTo unwrap a Boxed before calling it
// [Flags] numeric enum (FR-044)
export const Perms = { Read: 1, Write: 2, Execute: 4 } as const;
export type Perms = number & { readonly __enum?: "Perms" };   // FR-044 brand: bitwise ops type-check, cross-enum assignment is rejected
// [StrictUnionGuard] base (FR-029): the strict guard lives in ITS OWN module, shape.guard.ts; shape.ts never imports a variant
// shape.guard.ts
import { Shape } from "./shape";
import { isCircleDto } from "./circle-dto";   // variant modules run `class CircleDto extends Shape` at load
import { isSquareDto } from "./square-dto";
const variants = [() => isCircleDto, () => isSquareDto];
export function isShape(value: unknown): value is Shape { … /* instanceof fast path, discriminator match, then variants[i]()(value) */ }
// shape.ts: the base, its descriptor literal (no variant data) — importing it first, unbundled, must not throw
// reified method
export function isA<T>(o: unknown, T$type: RuntimeType<T>): boolean { return isType(o, T$type); }
isA(x, Circle$runtimeType); isA(5, Int32Type); isA(xs, listType(StringType));
// reified class: one non-enumerable string-keyed slot PER DECLARING CLASS, each defined exactly once
export class Box<T> {
  declare readonly $typeArguments$Box: readonly [RuntimeType<T>];
  constructor(value: T, $typeArgs: readonly [RuntimeType<T>]) {
    Object.defineProperty(this, "$typeArguments$Box", { value: $typeArgs, enumerable: false });
    this.value = value;
  }
  holds(o: unknown): boolean { return isType(o, this.$typeArguments$Box[0]); }
  static accepts<T>(o: unknown, T$type: RuntimeType<T>): boolean { return isType(o, T$type); }   // statics get their own parameter
}
new Box(1, [Int32Type]);
export class IntBox extends Box<number> { constructor(v: number) { super(v, [Int32Type]); } }            // closes T: no slot of its own
export class Pair<U> extends Box<List<U>> {
  declare readonly $typeArguments$Pair: readonly [RuntimeType<U>];
  constructor(v: List<U>, $typeArgs: readonly [RuntimeType<U>]) {
    super(v, [listType($typeArgs[0])]);                                                    // Box's slot, defined by Box's ctor
    Object.defineProperty(this, "$typeArguments$Pair", { value: $typeArgs, enumerable: false }); // Pair's slot, defined once here
  }
}
```

A base ctor and a derived ctor never define the same slot, so no `TypeError` from a second `defineProperty`, and `Box<T>`'s and `Pair<U>`'s arguments coexist. `getRuntimeType` specializes from the most-derived slot (`$typeArguments$Pair` for a `Pair`, `$typeArguments$Box` for an `IntBox`, which inherits Box's slot through its `super` call). `copyRecordWith` (`record-copy.ts`) copies every own property named `$typeArguments$*` explicitly after `Object.assign` (which copies enumerable own properties only), so `with` keeps them.

## Prototype specialization (`system/reflection/specialize-class.ts`, #724)

Preparation for keeping a generic class's type arguments on a specialized prototype instead of on each instance. The runtime has it; generated code still writes the slot above, and calls only `isSameClass`: a synthesized `equals` uses it on a record that carries type arguments, or has a derived record that does, and compares prototypes everywhere else. While the arguments stay in the slot, `isSameClass` does not read them, so instances closed over different arguments compare as before.

```ts
export function specializeClass<C extends { readonly prototype: object }>(ctor: C, typeArguments: ReadonlyArray<RuntimeType> | undefined): C;
export function typeArgumentOf<T>(instance: object, declaring: { readonly prototype: object }, index: number): RuntimeType<T>;   // NotSupportedException on the open form
export function typeArgumentsOf<A extends ReadonlyArray<RuntimeType>>(target: { readonly prototype: object }, declaring: { readonly prototype: object }): A | undefined;
export function specializationOf<C extends { readonly prototype: object }>(receiver: unknown, declaring: C): C;           // a static factory's class
export function isSameClass(left: object, right: unknown): boolean;                                                      // synthesized equals
```

- `specializeClass(Box, [Int32Type])` is a subclass of `Box` without its own `constructor` property, so `obj.constructor === Box`. It is memoized on the identity of the class and of each argument, and copies no static. With `undefined` it is `Box`; a specialization passed in is closed over the new arguments. `specializationOf(Hand, Box)`, for a class `Hand` written over a specialization of `Box`, answers the open `Box`.
- The arguments live on the prototype under `Symbol.for("metano:type-arguments")`, a chain `{ of, args, base?, owner? }` looked up by constructor and position. A class that derives from a generic one states its base's arguments in `static $baseTypeArguments(ownTypeArguments?)`; the chain computed from it is cached on that class's prototype with `owner` set, so a derived class never reads its base's cache; a prototype that is not extensible takes no cache.
- `getRuntimeType` and a specialized descriptor's `test` look for an instance's arguments only for a descriptor with `slot` or `carriesTypeArguments`: the `$typeArguments$<Class>` slot first, then, with the flag, the prototype chain. Any other generic class is asked nothing. Generated code does not set the flag yet.
- `isSameClass` is true for two instances of one class whose type arguments match; a side without arguments matches any, and an object without a prototype is of no class.

## Exceptions (`metano-runtime/system/exceptions/*`)

One module per class; `index.ts` re-exports them; `to-exception.ts` holds `toException`. Each class has the lazy `$runtimeType` getter of FR-018 returning a **literal** (never an eager static, never a factory call: an exception module imports nothing from `system/reflection` beyond types), with `base` thunks forming the hierarchy so `isAssignableFrom` works through `base` while `catch` / `is` use `instanceof` and never touch the descriptor.

```ts
export class Exception extends Error {
  constructor(message?: string | null, innerException?: Error | null);
  readonly innerException: Exception | Error | null;   // also set as `cause`
  get stackTrace(): string | null;                      // `stack`
  readonly name: string;                                // class name, set by every subclass
  toString(): string;                                   // "<fullName>: <message>" (+ " ---> <inner>" as .NET)
  static get $runtimeType(): ClassType<Exception>;
}
export class SystemException extends Exception {}
export class InvalidOperationException extends SystemException {}
export class ArgumentException extends SystemException { constructor(message?, paramName?, innerException?); readonly paramName: string | null; }
export class ArgumentNullException extends ArgumentException { constructor(paramName?, message?); }
export class ArgumentOutOfRangeException extends ArgumentException { constructor(paramName?, actualValue?, message?); readonly actualValue: unknown; }
export class KeyNotFoundException extends SystemException {}
export class IndexOutOfRangeException extends SystemException {}
export class FormatException extends SystemException {}
export class ArithmeticException extends SystemException {}
export class OverflowException extends ArithmeticException {}
export class DivideByZeroException extends ArithmeticException {}
export class NotSupportedException extends SystemException {}   // spec 009 moves here
export class NotImplementedException extends SystemException {}
export class InvalidCastException extends SystemException {}
export class NullReferenceException extends SystemException {}   // produced by toException from a TypeError (FR-052)
export class MissingMethodException extends SystemException {}
export class ObjectDisposedException extends InvalidOperationException {}
export class OperationCanceledException extends SystemException {}
export class TaskCanceledException extends OperationCanceledException {}
export class JsonException extends Exception {}                 // spec 009 moves here (System.Text.Json.JsonException : Exception)
export function toException(value: unknown): Exception;         // FR-015 / FR-052 normalisation: Exception passes through; DOMException "AbortError" → TaskCanceledException; TypeError → NullReferenceException (innerException = cause = the original TypeError, message and stack preserved); any other Error → Exception wrapping it; any other value → Exception(String(value))
```

Default messages are those of `IrExceptionConstructionExtractor.DefaultMessages` (e.g. `Operation is not valid due to the current state of the object.`, `Value cannot be null.`, `Specified argument was out of the range of valid values.`); the `(Parameter 'x')` suffix is appended as .NET does. **Budget** (NFR-008): one class with its literal getter ≤ 0.65 KB gz (research R13 measured 0.35 KB for the literal shape on a probe; the real class is re-measured by FR-043); an unused class is 0 bytes.

## Typed catch (FR-015)

```ts
try { … }
catch (e$) {
  const e0 = toException(e$);                                  // any typed arm: normalize once (FR-015, FR-052)
  if (e0 instanceof ArgumentNullException) { const e = e0; … }
  else if (e0 instanceof ArgumentException && tryFilter(() => e0.message.length > 3)) { const e = e0; … }   // when filter
  else { const e = e0; … }                                      // catch (Exception e) / catch
}
// catch (Exception e) when (f(e)) is an ordinary arm, not a catch-all:
catch (e$) {
  const e0 = toException(e$);
  if (tryFilter(() => isTransient(e0))) { const e = e0; … }
  else if (e0 instanceof FormatException) { … }
  else throw e$;
}
// throw; inside an arm → throw e$;   (always the ORIGINAL caught value, never a converted wrapper)
// Every arm tests the normalized value, so a TypeError is seen as the NRE (FR-052):
catch (e$) {
  const e0 = toException(e$);
  if (e0 instanceof NullReferenceException) { const e = e0; … }
  else throw e$;
}
```

Dart renders the same chain with `is` tests inside one `catch (e$)` (FR-038, deferred to after 3.0.0 by D28).

## JSON link (FR-028)

```ts
interface TypeSpec<T> { …; readonly runtimeType?: () => RuntimeType<T>; }   // additive; no longer emitted (#960 / D32): the runtime never read it
type ListDescriptor = { kind: "list"; element: TypeDescriptor };            // + dictionary, queue, stack; from 011h: immutableList, readOnlyList, immutableHashSet, sortedSet, immutableDictionary, concurrentDictionary, sortedDictionary, sortedList
type DictionaryDescriptor = { kind: "dictionary"; key: TypeDescriptor; value: TypeDescriptor }; // replaces "map"
```
