import { NullReferenceException } from "../exceptions/null-reference-exception.ts";
import {
  type Constructor,
  hasPlainPrototype,
  ownRuntimeType,
  registerRuntimeType,
} from "./constructor-descriptor.ts";
import { isBoxed } from "./is-boxed.ts";
import { getNumberType } from "./get-number-type.ts";
import {
  BigIntegerType,
  BooleanType,
  DecimalType,
  Int64Type,
  StringType,
  UInt64Type,
} from "./primitive-types.ts";
import type { ClassType, RuntimeType } from "./runtime-type.ts";
import { specialize } from "./specialize.ts";
import { instanceTypeArguments } from "./specialize-class.ts";
import { toStringTag } from "./to-string-tag.ts";
import {
  DateOnlyType,
  DateTimeOffsetType,
  DateTimeType,
  TimeOnlyType,
  TimeSpanType,
} from "./temporal-types.ts";
import { ArrayType, DelegateType, ObjectType } from "./well-known-types.ts";
import { isDecimal, isInt64, isUInt64 } from "../../type-checking/index.ts";

type Registrations = () => ReadonlyArray<readonly [Constructor, () => RuntimeType]>;

let anonymousTypes: WeakMap<Constructor, ClassType<unknown>> | undefined;
let executedRegistrations: WeakSet<Registrations> | undefined;

/** C# `value.GetType()`: the runtime descriptor of a value; `null` and `undefined` throw. */
export function getRuntimeType(value: unknown): RuntimeType {
  if (value === null || value === undefined) {
    throw new NullReferenceException();
  }

  if (isBoxed(value)) {
    return value.type;
  }

  switch (typeof value) {
    case "number":
      return getNumberType(value);
    case "bigint":
      return getBigIntType(value);
    case "string":
      return StringType;
    case "boolean":
      return BooleanType;
    case "function":
      return DelegateType;
    default:
      return getObjectType(value);
  }
}

/**
 * C# `value.GetType()` in a program that can meet classes of a referenced library: a value that is
 * a box, a number, a decimal, a Temporal value, an array, a plain object, a constructor-registered
 * class or an instance of a linked class answers as {@link getRuntimeType} does and asks nothing.
 * Only a value whose class would be described anonymously asks `classes` for the referenced
 * library `(constructor, descriptor thunk)` pairs the compilation mentions and registers each
 * ({@link registerRuntimeType}), marking `classes` executed after every entry is registered so a
 * throwing registrar thunk still retries on a later call. A file whose `GetType()` never meets an
 * anonymous class keeps none of those descriptors.
 */
export function getRuntimeTypeRegistering(value: unknown, classes: Registrations): RuntimeType {
  const type = getRuntimeType(value);

  if (!isAnonymousType(value, type)) {
    return type;
  }

  executedRegistrations ??= new WeakSet();

  if (executedRegistrations.has(classes)) {
    return type;
  }

  for (const [ctor, descriptor] of classes()) {
    registerRuntimeType(ctor, descriptor);
  }

  executedRegistrations.add(classes);

  return getRuntimeType(value);
}

function isAnonymousType(value: unknown, type: RuntimeType): boolean {
  if (typeof value !== "object" || value === null) {
    return false;
  }

  const ctor = (value as { readonly constructor?: unknown }).constructor;

  return anonymousTypes?.get(ctor as Constructor) === type;
}

function getBigIntType(value: bigint): RuntimeType {
  if (isInt64(value)) {
    return Int64Type;
  }

  return isUInt64(value) ? UInt64Type : BigIntegerType;
}

function getObjectType(value: object): RuntimeType {
  const ctor = (value as { readonly constructor?: unknown }).constructor;

  return (
    getDecimalType(value) ??
    getTaggedType(toStringTag(value)) ??
    (Array.isArray(value) ? ArrayType : undefined) ??
    closedFor(value, ownRuntimeType(ctor)) ??
    (hasPlainPrototype(value) ? ObjectType : getAnonymousType(ctor))
  );
}

/**
 * A runtime collection's or generic class's descriptor closed over the type arguments the
 * instance carries (FR-008, FR-024): a specialization's prototype or an instance slot. Either
 * holds a class's own type arguments only: of a class nested in generic types, `specialize`
 * pads the containers' positions.
 */
function closedFor(value: object, own: RuntimeType | undefined): RuntimeType | undefined {
  if (own?.kind === "class") {
    if (own.carriesTypeArguments) {
      return closedOver(own, instanceTypeArguments(value, own));
    }

    // Read here, not through `instanceTypeArguments`: that call costs a slotted class 6 ns on Bun.
    if (own.slot !== undefined) {
      return closedOver(
        own,
        (value as Record<string, ReadonlyArray<RuntimeType> | undefined>)[own.slot],
      );
    }
  }

  return (
    (own as { closeFor?: (instance: object) => RuntimeType } | undefined)?.closeFor?.(value) ?? own
  );
}

function closedOver(
  own: ClassType<unknown>,
  typeArguments: ReadonlyArray<RuntimeType> | undefined,
): RuntimeType {
  return typeArguments !== undefined ? specialize(own, typeArguments) : own;
}

function getDecimalType(value: object): RuntimeType | undefined {
  return isDecimal(value) ? DecimalType : undefined;
}

/** Temporal values, recognized by their `Symbol.toStringTag`. */
function getTaggedType(tag: string): RuntimeType | undefined {
  switch (tag) {
    case "[object Temporal.PlainDateTime]":
      return DateTimeType;
    case "[object Temporal.ZonedDateTime]":
      return DateTimeOffsetType;
    case "[object Temporal.PlainDate]":
      return DateOnlyType;
    case "[object Temporal.PlainTime]":
      return TimeOnlyType;
    case "[object Temporal.Duration]":
      return TimeSpanType;
    default:
      return undefined;
  }
}

/** A class the compiler never described: a descriptor named by its constructor, one per constructor. */
function getAnonymousType(found: unknown): RuntimeType {
  if (typeof found !== "function") {
    return ObjectType;
  }

  anonymousTypes ??= new WeakMap();

  const ctor = found as Constructor;
  const known = anonymousTypes.get(ctor);

  if (known !== undefined) {
    return known;
  }

  // A class that states its CLR name (`$typeName`, "Zoo.Dog") keeps its name, fullName and namespace.
  const typeName = Object.hasOwn(ctor, "$typeName")
    ? (ctor as unknown as { readonly $typeName: string }).$typeName
    : undefined;

  const dot = typeName?.lastIndexOf(".") ?? -1;

  const name = typeName?.slice(Math.max(dot, typeName.lastIndexOf("+")) + 1) ?? ctor.name;

  const namespace = typeName?.slice(0, Math.max(dot, 0)) ?? "";

  const created: ClassType<unknown> = {
    kind: "class",
    name,
    fullName: typeName ?? ctor.name,
    namespace,
    ctor,
    interfaces: [],
    typeParameters: [],
    isAbstract: false,
    isValueType: false,
    test: (candidate: unknown): candidate is unknown => candidate instanceof ctor,
  };

  anonymousTypes.set(ctor, created);

  return created;
}
