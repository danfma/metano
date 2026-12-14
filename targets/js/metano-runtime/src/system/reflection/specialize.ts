import { type MemoNode, memoNodeFor } from "../identity-memo.ts";
import type { ClassType, RuntimeType } from "./runtime-type.ts";
import { slotEntryMatches } from "../same-construction.ts";
import { UnknownType } from "./well-known-types.ts";

let memo: MemoNode<ClassType<unknown>> | undefined;

/**
 * A closed specialization of an open generic class descriptor (`Box<Int32>`). Memoized on the
 * identity of the open type and of each argument. Checks the instance's `open.slot` when
 * declared and forwards the arguments to `open.default` and `open.create` when present.
 *
 * A class nested in generic types takes their arguments first (`Outer<Int32>.Inner<String>`
 * is `[Int32, String]`, `open.containerArity` counting the containers'), and its name shows
 * only its own. A slot holds only a class's own arguments, so for a slotted class the
 * containers' positions read `UnknownType` and an instance's slot (`getRuntimeType`) closes
 * the same descriptor as the full list does. The compiler's side of this rule:
 * `CarriesContainerArguments` (the arguments a default value is built over) and
 * `IrToTsClassEmitter.SlotTypeArguments` (the slot an instance carries).
 *
 * A memo hit costs one lookup. Only a miss shapes the arguments to the descriptor
 * ({@link shapedArguments}), so every argument list that means one construction names one
 * descriptor, even when the call site and the descriptor come from compilers that disagree on
 * whether the containers' arguments are written (`contracts/runtime-types.md`,
 * "Compatibility").
 */
export function specialize<T>(open: ClassType<T>, args: ReadonlyArray<RuntimeType>): ClassType<T> {
  const root = (memo ??= {});
  const asGiven = memoNodeFor(root, [open, ...args]);

  return (asGiven.value ??= canonicalSpecialization(root, asGiven, open, args)) as ClassType<T>;
}

function canonicalSpecialization(
  root: MemoNode<ClassType<unknown>>,
  asGiven: MemoNode<ClassType<unknown>>,
  open: ClassType<unknown>,
  args: ReadonlyArray<RuntimeType>,
): ClassType<unknown> {
  const shaped = shapedArguments(open, args);
  const node = shaped === args ? asGiven : memoNodeFor(root, [open, ...shaped]);

  return (node.value ??= closeOver(open, shaped));
}

function closeOver(
  open: ClassType<unknown>,
  closedArgs: ReadonlyArray<RuntimeType>,
): ClassType<unknown> {
  const own = closedArgs.slice(open.containerArity ?? 0);

  return {
    ...open,
    name: withArguments(
      open.name,
      own.map((arg) => arg.name),
    ),
    fullName: withArguments(
      open.fullName,
      own.map((arg) => arg.fullName),
    ),
    typeArguments: closedArgs,
    ...(open.default !== undefined ? { default: () => open.default!(closedArgs) } : {}),
    ...(open.create !== undefined ? { create: () => open.create!(closedArgs) } : {}),
    test: (value: unknown): value is unknown =>
      open.test(value) &&
      (open.slot === undefined ||
        slotMatches(
          (value as Record<string, ReadonlyArray<RuntimeType> | undefined>)[open.slot],
          own,
        )),
  };
}

/**
 * `args` in the descriptor's own shape: the containers' arguments first, `UnknownType` for
 * the ones a slot does not hold. Two call-site shapes that compilers of different versions
 * produce are reconciled first (the containers' arguments being written only since #915): a
 * call site that writes the containers' arguments against a descriptor that predates them
 * drops them, and a call site that gives only the class's own arguments (an instance's slot,
 * or a call site that predates them) gets `UnknownType` at the containers' positions. Returns
 * `args` itself when nothing changes.
 */
function shapedArguments(
  open: ClassType<unknown>,
  args: ReadonlyArray<RuntimeType>,
): ReadonlyArray<RuntimeType> {
  const containerArity = open.containerArity ?? 0;
  const declared = open.typeParameters.length;

  if (containerArity === 0) {
    // A descriptor that declares no parameters has nothing to reconcile.
    return declared > 0 && args.length > declared ? args.slice(args.length - declared) : args;
  }

  const complete =
    args.length === declared - containerArity
      ? [...new Array<RuntimeType>(containerArity).fill(UnknownType), ...args]
      : args;

  return open.slot === undefined
    ? complete
    : complete.map((arg, position) => (position < containerArity ? UnknownType : arg));
}

/** `name<arg,...>`, or `name` alone for a class with no type arguments of its own. */
function withArguments(name: string, args: ReadonlyArray<string>): string {
  return args.length === 0 ? name : `${name}<${args.join(",")}>`;
}

function slotMatches(
  slot: ReadonlyArray<RuntimeType> | undefined,
  args: ReadonlyArray<RuntimeType>,
): boolean {
  return (
    slot === undefined || args.every((expected, index) => slotEntryMatches(slot[index], expected))
  );
}
