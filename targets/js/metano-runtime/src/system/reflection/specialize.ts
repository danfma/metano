import { type MemoNode, memoNodeFor } from "../identity-memo.ts";
import type { ClassType, RuntimeType } from "./runtime-type.ts";
import { isSameConstruction } from "../same-construction.ts";
import { UnknownType } from "./well-known-types.ts";

let memo: MemoNode<ClassType<unknown>> | undefined;

/**
 * A closed specialization of an open generic class descriptor (`Box<Int32>`). Memoized on the
 * identity of the open type and of each argument, after the slot erasure below. Checks the
 * instance's `open.slot` when declared and forwards the arguments to `open.default` and
 * `open.create` when present.
 *
 * A class nested in generic types takes their arguments first (`Outer<Int32>.Inner<String>`
 * is `[Int32, String]`, `open.containerArity` counting the containers'), and its name shows
 * only its own. When it has a slot, which holds only its own arguments, the containers' read
 * `UnknownType`, so the descriptor is the one an instance's slot closes it over
 * (`getRuntimeType`).
 */
export function specialize<T>(open: ClassType<T>, args: ReadonlyArray<RuntimeType>): ClassType<T> {
  memo ??= {};

  const closedArgs = erasedForSlot(open, args);
  const own = closedArgs.slice(open.containerArity ?? 0);
  const node = memoNodeFor(memo, [open, ...closedArgs]);

  node.value ??= {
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
    test: (value: unknown): value is T =>
      open.test(value) &&
      (open.slot === undefined ||
        slotMatches(
          (value as Record<string, ReadonlyArray<RuntimeType> | undefined>)[open.slot],
          own,
        )),
  };

  return node.value as ClassType<T>;
}

/** `args` with `UnknownType` for each container argument a slotted class's slot does not hold. */
function erasedForSlot(
  open: ClassType<unknown>,
  args: ReadonlyArray<RuntimeType>,
): ReadonlyArray<RuntimeType> {
  const erasedCount = open.slot === undefined ? 0 : (open.containerArity ?? 0);

  return erasedCount === 0
    ? args
    : args.map((arg, position) => (position < erasedCount ? UnknownType : arg));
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
    slot === undefined ||
    args.every((expected, index) => {
      const actual = slot[index];

      return (
        actual === undefined ||
        actual.kind === "unknown" ||
        expected.kind === "unknown" ||
        isSameConstruction(actual, expected)
      );
    })
  );
}
