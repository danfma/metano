import { ArgumentException } from "../exceptions/argument-exception.ts";
import { ownRuntimeType } from "./constructor-descriptor.ts";
import type { RuntimeType } from "./runtime-type.ts";
import { specialize } from "./specialize.ts";
import { openClassOf, typeArgumentsOf } from "./specialize-class.ts";

/**
 * The hand-written counterpart of C# `typeof(Foo)`: a descriptor itself (`Foo$runtimeType`), a
 * class registered with `registerRuntimeType`, or a class whose own `$runtimeType` is a
 * descriptor (the runtime's collections and exceptions). A `specializeClass` specialization
 * answers its class's descriptor closed over its type arguments. Anything else is an
 * `ArgumentException`.
 */
export function getRuntimeTypeFromType(constructorOrDescriptor: unknown): RuntimeType {
  const own =
    ownRuntimeType(constructorOrDescriptor) ?? specializedRuntimeType(constructorOrDescriptor);

  if (own !== undefined) {
    return own;
  }

  if (isRuntimeType(constructorOrDescriptor)) {
    return constructorOrDescriptor;
  }

  throw new ArgumentException(
    "The value is neither a class with a runtime type descriptor nor a runtime type descriptor.",
    "constructorOrDescriptor",
  );
}

function specializedRuntimeType(candidate: unknown): RuntimeType | undefined {
  if (typeof candidate !== "function" || candidate.prototype === undefined) {
    return undefined;
  }

  const open = openClassOf(candidate);

  if (open === candidate) {
    return undefined;
  }

  const descriptor = ownRuntimeType(open);

  return descriptor?.kind === "class"
    ? specialize(descriptor, typeArgumentsOf<ReadonlyArray<RuntimeType>>(candidate, open) ?? [])
    : descriptor;
}

function isRuntimeType(value: unknown): value is RuntimeType {
  return (
    value !== null &&
    typeof value === "object" &&
    typeof (value as { readonly kind?: unknown }).kind === "string" &&
    typeof (value as { readonly test?: unknown }).test === "function"
  );
}
