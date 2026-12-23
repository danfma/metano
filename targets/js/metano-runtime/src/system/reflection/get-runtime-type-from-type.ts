import { ArgumentException } from "../exceptions/argument-exception.ts";
import { ownRuntimeType } from "./constructor-descriptor.ts";
import type { RuntimeType } from "./runtime-type.ts";
import { specialize } from "./specialize.ts";
import {
  isClassValue,
  openClassOf,
  rejectSlotDescriptor,
  typeArgumentsOf,
} from "./specialize-class.ts";

/**
 * The hand-written counterpart of C# `typeof(Foo)`: a descriptor itself (`Foo$runtimeType`), a
 * class registered with `registerRuntimeType`, or a class whose own `$runtimeType` is a
 * descriptor (the runtime's collections and exceptions). A `specializeClass` specialization
 * answers its class's descriptor closed over its type arguments when the descriptor says the
 * class carries them (`carriesTypeArguments`). Anything else is an `ArgumentException`.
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
  if (!isClassValue(candidate)) {
    return undefined;
  }

  const open = openClassOf(candidate);

  if (open === candidate) {
    return undefined;
  }

  const descriptor = ownRuntimeType(open);

  if (descriptor?.kind === "class") {
    rejectSlotDescriptor(descriptor);
  }

  // Without the flag nothing reads an instance's arguments (`getRuntimeType`), so the class
  // answers its open descriptor here too.
  return descriptor?.kind === "class" && descriptor.carriesTypeArguments
    ? specialize(descriptor, typeArgumentsOf(candidate, open)!)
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
