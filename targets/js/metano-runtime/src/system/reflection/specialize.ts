import { type MemoNode, memoNodeFor } from "../identity-memo.ts";
import { slotMatches } from "../same-construction.ts";
import { UnknownType } from "./well-known-types.ts";
import type { ClassType, RuntimeType } from "./runtime-type.ts";
import { instanceTypeArguments, rejectSlotDescriptor } from "./specialize-class.ts";

let memo: MemoNode<ClassType<unknown>> | undefined;

/**
 * A closed specialization of an open generic class descriptor (`Box<Int32>`). Memoized on the
 * identity of the open type and of each argument. For a `carriesTypeArguments` class it
 * checks the type arguments on the instance's prototype ({@link instanceTypeArguments}), and
 * forwards the arguments to `open.default` and `open.create` when present.
 *
 * A class nested in generic types takes their arguments first (`Outer<Int32>.Inner<String>`
 * is `[Int32, String]`, `open.containerArity` counting the containers'), and its name shows
 * only its own. A specialization holds only a class's own arguments, so for a carrying class
 * the containers' positions read `UnknownType` and an instance (`getRuntimeType`) closes the
 * same descriptor as the full list does. The compiler's side of this rule:
 * `CarriesContainerArguments` (the arguments a default value is built over) and
 * `IrToTsRuntimeTypeReferences.OwnTypeArgumentsOf` (the arguments a class is closed over).
 *
 * A memo hit costs one lookup. Only a miss shapes the arguments to the descriptor
 * ({@link shapedArguments}), so every argument list that means one construction names one
 * descriptor, even when the call site and the descriptor come from compilers that disagree on
 * whether the containers' arguments are written (`contracts/runtime-types.md`,
 * "Compatibility").
 *
 * The result describes `T`, the open descriptor's type, unless the call site states the
 * closed type (`specialize<Box<number>>(Box$runtimeType, [Int32Type])`, which generated
 * code does): TypeScript cannot derive it from `open` and `args` (#910).
 */
export function specialize<T>(open: ClassType<T>, args: ReadonlyArray<RuntimeType>): ClassType<T>;
export function specialize<Closed>(
  open: ClassType<unknown>,
  args: ReadonlyArray<RuntimeType>,
): ClassType<Closed>;
export function specialize(
  open: ClassType<unknown>,
  args: ReadonlyArray<RuntimeType>,
): ClassType<unknown> {
  const root = (memo ??= {});
  const asGiven = memoNodeFor(root, [open, ...args]);

  return (asGiven.value ??= canonicalSpecialization(root, asGiven, open, args));
}

function canonicalSpecialization(
  root: MemoNode<ClassType<unknown>>,
  asGiven: MemoNode<ClassType<unknown>>,
  open: ClassType<unknown>,
  args: ReadonlyArray<RuntimeType>,
): ClassType<unknown> {
  rejectSlotDescriptor(open);

  const shaped = shapedArguments(open, args);
  const node = shaped === args ? asGiven : memoNodeFor(root, [open, ...shaped]);

  return (node.value ??= closeOver(open, shaped));
}

function closeOver<T>(open: ClassType<T>, closedArgs: ReadonlyArray<RuntimeType>): ClassType<T> {
  const own = closedArgs.slice(open.containerArity ?? 0);
  const { default: makeDefault, create, carriesTypeArguments } = open;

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
    ...(makeDefault !== undefined ? { default: () => makeDefault(closedArgs) } : {}),
    ...(create !== undefined ? { create: () => create(closedArgs) } : {}),
    test: (value: unknown): value is T =>
      open.test(value) &&
      // An unflagged class carries nothing to compare. Read here: the call to
      // `instanceTypeArguments` costs on this hot path (about 1 ns a test).
      (!carriesTypeArguments || argumentsMatch(value, open, own)),
  };
}

/** Whether `value`'s arguments are `own`; a hand-written `test` may accept null, which has none. */
function argumentsMatch(
  value: unknown,
  open: ClassType<unknown>,
  own: ReadonlyArray<RuntimeType>,
): boolean {
  return (
    value === null ||
    value === undefined ||
    slotMatches(instanceTypeArguments(value as object, open), own)
  );
}

/**
 * `args` in the descriptor's own shape: the containers' arguments first,
 * `UnknownType` for the ones a specialization does not hold. The version
 * reconciliation comes first ({@link withoutArgumentsUnknownToDescriptor},
 * {@link withContainerPlaceholders}), then the erasure of the containers' positions
 * ({@link erasedContainers}). Returns `args` itself when nothing changes.
 */
function shapedArguments(
  open: ClassType<unknown>,
  args: ReadonlyArray<RuntimeType>,
): ReadonlyArray<RuntimeType> {
  const containerArity = open.containerArity ?? 0;
  const declaredArity = open.typeParameters.length;

  if (containerArity === 0) {
    return withoutArgumentsUnknownToDescriptor(args, declaredArity);
  }

  const padded = withContainerPlaceholders(args, containerArity, declaredArity);

  return open.carriesTypeArguments ? erasedContainers(padded, containerArity) : padded;
}

/**
 * Cross-version shim, a descriptor generated before #915 (no `containerArity`, its own
 * parameters only) called by a call site generated since, which writes the containers'
 * arguments first: drops the leading arguments the descriptor does not know. A descriptor that
 * declares no parameters has nothing to reconcile. See "Compatibility" in
 * `specs/011-runtime-collections-and-types/contracts/runtime-types.md`; removable once
 * libraries generated before #915 are no longer supported.
 */
function withoutArgumentsUnknownToDescriptor(
  args: ReadonlyArray<RuntimeType>,
  declaredArity: number,
): ReadonlyArray<RuntimeType> {
  return declaredArity > 0 && args.length > declaredArity
    ? args.slice(args.length - declaredArity)
    : args;
}

/**
 * Cross-version shim, a descriptor generated since #915 called by a call site generated
 * before (or by an instance), which gives only the class's own arguments: puts
 * `UnknownType` at the containers' positions. See "Compatibility" in
 * `specs/011-runtime-collections-and-types/contracts/runtime-types.md`; removable together
 * with {@link withoutArgumentsUnknownToDescriptor}.
 */
function withContainerPlaceholders(
  args: ReadonlyArray<RuntimeType>,
  containerArity: number,
  declaredArity: number,
): ReadonlyArray<RuntimeType> {
  return args.length === declaredArity - containerArity
    ? [...new Array<RuntimeType>(containerArity).fill(UnknownType), ...args]
    : args;
}

/** A carrying class holds only its own arguments: the containers' positions read `UnknownType`. */
function erasedContainers(
  args: ReadonlyArray<RuntimeType>,
  containerArity: number,
): ReadonlyArray<RuntimeType> {
  return args.map((arg, position) => (position < containerArity ? UnknownType : arg));
}

/** `name<arg,...>`, or `name` alone for a class with no type arguments of its own. */
function withArguments(name: string, args: ReadonlyArray<string>): string {
  return args.length === 0 ? name : `${name}<${args.join(",")}>`;
}
