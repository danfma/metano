/**
 * Closed specializations of generic classes (spec 011 FR-024, issue #724): the type arguments
 * live on the prototype, not on each instance. `specializeClass(Box, [Int32Type])` answers a
 * memoized subclass of `Box` that differs only by the chain of type arguments on its prototype,
 * so every constructor, field initializer and virtual call already sees them.
 *
 * A chain names, per class of an instance's hierarchy, the arguments it is closed over. A class
 * deriving from a generic one states its base's arguments in a static
 * `$baseTypeArguments(ownTypeArguments)`, which computes them from the ones it is given and
 * must not ask for its own class's chain (C# type arguments cannot require it); a chain
 * computed from it is cached on that class's prototype with its `owner`, so a derived class
 * never reads its base's cache.
 */
import { NotSupportedException } from "../exceptions/not-supported-exception.ts";
import { type MemoNode, memoNodeFor } from "../identity-memo.ts";
import { isSameConstruction } from "../same-construction.ts";
import type { ClassType, RuntimeType } from "./runtime-type.ts";

/** A class, abstract or with a private constructor or not: all that specializing reads of it. */
type ClassValue = { readonly prototype: object };

/** A function with a prototype: what {@link specializeClass} and a class statement answer. */
export function isClassValue(candidate: unknown): candidate is ClassValue {
  return (
    typeof candidate === "function" &&
    candidate.prototype !== undefined &&
    candidate.prototype !== null
  );
}

interface TypeArgumentLink {
  readonly of: object;
  readonly args: ReadonlyArray<RuntimeType> | undefined;
  readonly base: TypeArgumentLink | undefined;
  /** The prototype a lazily computed chain was cached on; absent on a specialization's. */
  readonly owner?: object;
}

type Linked = Readonly<Record<symbol, TypeArgumentLink | undefined>>;

type DeclaresBaseArguments = {
  $baseTypeArguments(typeArguments?: ReadonlyArray<RuntimeType>): ReadonlyArray<RuntimeType>;
};

const TYPE_ARGUMENTS = /* @__PURE__ */ Symbol.for("metano:type-arguments");

let specializations: WeakMap<object, MemoNode<object>> | undefined;

/**
 * `ctor` closed over `typeArguments`: `new (specializeClass(Box, [Int32Type]))<number>(1)`.
 * Memoized on the identity of the class and of each argument. Its instances answer `Box` as
 * their `constructor`. With `undefined` or no argument it is `ctor`; a specialization passed
 * in is closed over the new arguments instead of its own.
 */
export function specializeClass<C extends ClassValue>(
  ctor: C,
  typeArguments: ReadonlyArray<RuntimeType> | undefined,
): C {
  // Closed over nothing, a class would match every construction in `isSameClass`.
  if (typeArguments === undefined || typeArguments.length === 0) {
    return ctor;
  }

  const memos = (specializations ??= new WeakMap());
  const node = memoNodeFor(memos.get(ctor) ?? ensureMemoRoot(memos, ctor), typeArguments);

  return (node.value ??= createSpecialization(openClassOf(ctor), [...typeArguments])) as C;
}

/** The memo root of `ctor`'s class, which a specialization shares. */
function ensureMemoRoot(
  memos: WeakMap<object, MemoNode<object>>,
  ctor: ClassValue,
): MemoNode<object> {
  const open = openClassOf(ctor);
  const root = memos.get(open) ?? {};

  memos.set(open, root);
  memos.set(ctor, root);

  return root;
}

/**
 * The `index`-th type argument `declaring` is closed over on `instance`: what a member reading
 * its class's `T` asks. An instance created without type arguments throws.
 */
export function typeArgumentOf<T>(
  instance: object,
  declaring: ClassValue,
  index: number,
): RuntimeType<T> {
  const argument = argumentsIn(chainOf(Object.getPrototypeOf(instance)), declaring)?.[index];

  if (argument === undefined) {
    throw new NotSupportedException(missingArgumentsMessage(declaring));
  }

  return argument as RuntimeType<T>;
}

/**
 * The type arguments `declaring` is closed over on the class `target` (a constructor's
 * `new.target`), or `undefined` when `target` was never given any.
 */
export function typeArgumentsOf<A extends ReadonlyArray<RuntimeType>>(
  target: ClassValue,
  declaring: ClassValue,
): A | undefined {
  return argumentsIn(chainOf(target.prototype), declaring) as A | undefined;
}

/**
 * The class a static factory of `declaring` constructs, given its `this`: `receiver` when it is
 * a specialization of `declaring`, else `declaring` (no receiver, or a derived class: a class
 * written over a specialization of `Box`, `class Hand extends specializeClass(Box, [..])`,
 * gets the open `Box`, not the specialization it extends).
 */
export function specializationOf<C extends ClassValue>(receiver: unknown, declaring: C): C {
  return isClassValue(receiver) && openClassOf(receiver) === declaring
    ? (receiver as C)
    : declaring;
}

/**
 * The runtime-type test of a synthesized record `equals`: `right` is an instance of the exact
 * class of `left`, closed over the same type arguments. A side without type arguments matches
 * any, and so does an argument that describes no type ({@link argumentsCanBeEqual}).
 */
export function isSameClass(left: object, right: unknown): boolean {
  if (right === null || right === undefined) {
    return false;
  }

  const own: object = Object.getPrototypeOf(left);
  const other: object | null = Object.getPrototypeOf(right);

  return (
    own === other ||
    // `Object.create(null)` is an instance of no class.
    (other !== null &&
      classPrototypeOf(own) === classPrototypeOf(other) &&
      argumentsCanBeEqual(chainOf(own)?.args, chainOf(other)?.args))
  );
}

/** The class `ctor` specializes, or `ctor` itself when it is not a specialization. */
export function openClassOf<C extends ClassValue>(ctor: C): C {
  return isSpecializationPrototype(ctor.prototype)
    ? ((ctor.prototype as Linked)[TYPE_ARGUMENTS]!.of as C)
    : ctor;
}

/**
 * Throws for a class descriptor that keeps its type arguments in a per-instance slot, as
 * Metano wrote them before version 6: nothing reads the slot, so every construction of the
 * class would match.
 */
export function rejectSlotDescriptor(open: ClassType<unknown>): void {
  if (typeof (open as { readonly slot?: unknown }).slot === "string") {
    throw new NotSupportedException(
      `\`${open.name}\` was generated by Metano < 6; regenerate the package.`,
    );
  }
}

/**
 * The type arguments on the prototype chain of an instance of the class `open` describes,
 * which declares `carriesTypeArguments`.
 */
export function instanceTypeArguments(
  instance: object,
  open: ClassType<unknown>,
): ReadonlyArray<RuntimeType> | undefined {
  return argumentsIn(chainOf(Object.getPrototypeOf(instance)), open.ctor);
}

function createSpecialization(open: ClassValue, args: ReadonlyArray<RuntimeType>): ClassValue {
  const specialized = class extends (open as unknown as new () => object) {};

  // Instances read `constructor` through the prototype, so it stays the open class.
  delete (specialized.prototype as { constructor?: unknown }).constructor;
  Object.defineProperty(specialized.prototype, TYPE_ARGUMENTS, { value: linkOf(open, args) });

  return specialized;
}

/** The chain of the class `ctor` closed over `args`, cached on `owner` when there is one. */
function linkOf(
  ctor: object,
  args: ReadonlyArray<RuntimeType> | undefined,
  owner?: object,
): TypeArgumentLink {
  const base = Object.hasOwn(ctor, "$baseTypeArguments")
    ? linkOf(Object.getPrototypeOf(ctor), (ctor as DeclaresBaseArguments).$baseTypeArguments(args))
    : chainOf(Object.getPrototypeOf((ctor as ClassValue).prototype), false);

  return { of: ctor, args, base, owner };
}

/**
 * The chain of an object's prototype: the one it has or inherits from a specialization, else
 * the one the closest class stating `$baseTypeArguments` computes. Only the prototype the read
 * starts from takes the cache: a walk up can end on a built-in's, `Error.prototype` say.
 */
function chainOf(prototype: object | null, isStart = true): TypeArgumentLink | undefined {
  // A class extending `null` has a prototype without one.
  if (prototype === null) {
    return undefined;
  }

  const known = (prototype as Linked)[TYPE_ARGUMENTS];

  if (known !== undefined && (known.owner === undefined || known.owner === prototype)) {
    return known;
  }

  const parent: object | null = Object.getPrototypeOf(prototype);

  // The end of the chain, `Object.prototype` or one made with a null prototype.
  if (parent === null) {
    return undefined;
  }

  const ctor: unknown = Object.hasOwn(prototype, "constructor") ? prototype.constructor : undefined;

  const found =
    typeof ctor === "function" && Object.hasOwn(ctor, "$baseTypeArguments")
      ? linkOf(ctor, undefined, prototype)
      : chainOf(parent, false);

  // A specialization's chain: the read above finds it by prototype inheritance.
  if (found !== undefined && found.owner === undefined) {
    return found;
  }

  return isStart ? cacheChain(prototype, found) : found;
}

/**
 * Caches `found` on `prototype` as its own, so that the next read is one lookup; a miss too,
 * or an instance without arguments would walk its classes on every read. `Reflect` answers
 * false where `Object` throws: a frozen or sealed prototype takes no cache, and its chain is
 * computed on every read.
 */
function cacheChain(prototype: object, found: TypeArgumentLink | undefined): TypeArgumentLink {
  // The fields of `linkOf`, in its order: a spread here is a second hidden class, which slows
  // every read of an inherited argument. A miss names the prototype as `of`: no class matches it.
  const chain: TypeArgumentLink = {
    of: found?.of ?? prototype,
    args: found?.args,
    base: found?.base,
    owner: prototype,
  };

  Reflect.defineProperty(prototype, TYPE_ARGUMENTS, { value: chain });

  return chain;
}

function argumentsIn(
  chain: TypeArgumentLink | undefined,
  declaring: object,
): ReadonlyArray<RuntimeType> | undefined {
  for (let link = chain; link !== undefined; link = link.base) {
    if (link.of === declaring) {
      return link.args;
    }
  }

  return undefined;
}

function isSpecializationPrototype(prototype: object): boolean {
  return (
    Object.hasOwn(prototype, TYPE_ARGUMENTS) &&
    (prototype as Linked)[TYPE_ARGUMENTS]?.owner === undefined
  );
}

function classPrototypeOf(prototype: object): object {
  return isSpecializationPrototype(prototype) ? Object.getPrototypeOf(prototype) : prototype;
}

/**
 * The arguments of two instances of one class, as record `equals` compares them: an absent
 * list or entry matches anything, and so does a part that describes no type, at any depth.
 * Looser than {@link isSameConstruction}, which type tests and `GetType()` keep.
 */
function argumentsCanBeEqual(
  left: ReadonlyArray<RuntimeType> | undefined,
  right: ReadonlyArray<RuntimeType> | undefined,
): boolean {
  return (
    left === undefined ||
    right === undefined ||
    right.every(
      (type, position) =>
        left[position] === undefined || type === undefined || canBeSame(left[position], type),
    )
  );
}

function canBeSame(left: RuntimeType, right: RuntimeType): boolean {
  if (left === right || isUndescribed(left) || isUndescribed(right)) {
    return true;
  }

  const leftParts = partsOf(left);
  const rightParts = partsOf(right);

  if (leftParts === undefined || rightParts === undefined) {
    return isSameConstruction(left, right);
  }

  return (
    isSameDefinition(left, right) &&
    leftParts.length === rightParts.length &&
    leftParts.every((part, position) => canBeSame(part, rightParts[position] as RuntimeType))
  );
}

/**
 * `UnknownType` or an `unsupportedType`: its identity depends on how one site wrote the type,
 * so two values of one C# type could differ in it.
 */
function isUndescribed(type: RuntimeType): boolean {
  return type.kind === "unknown" || (type.kind === "opaque" && type.isUndescribed === true);
}

/** The descriptors a construction is built over, or `undefined` for one built over none. */
function partsOf(descriptor: RuntimeType): ReadonlyArray<RuntimeType> | undefined {
  switch (descriptor.kind) {
    case "class":
    case "collection":
      return descriptor.typeArguments;
    case "tuple":
      return descriptor.elements;
    case "nullable":
      return [descriptor.inner()];
    case "primitive":
    case "interface":
    case "plainObject":
    case "enum":
    case "stringEnum":
    case "array":
    case "union":
    case "delegate":
    case "unknown":
    case "object":
    case "opaque":
      return undefined;
    default: {
      // A new descriptor kind must be placed above: it fails to compile here.
      descriptor satisfies never;

      return undefined;
    }
  }
}

/** One kind over one class, whatever its parts. */
function isSameDefinition(left: RuntimeType, right: RuntimeType): boolean {
  const one = left as { readonly ctor?: unknown; readonly collection?: unknown };
  const other = right as { readonly ctor?: unknown; readonly collection?: unknown };

  return left.kind === right.kind && one.ctor === other.ctor && one.collection === other.collection;
}

function missingArgumentsMessage(declaring: ClassValue): string {
  const name = (declaring as { readonly name?: string }).name ?? "The class";

  return `\`${name}\` was created without its type arguments; use \`new (specializeClass(${name}, [Int32Type]))(...)\`.`;
}
