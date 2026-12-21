/**
 * `System.String` splitting: `Split` over the `char`, `char[]`, `string` and `string[]`
 * separator overloads, with or without a `count` and `StringSplitOptions`.
 */
import { isDotNetWhiteSpace } from "../strings.ts";
import { requireNonNegative } from "./argument-checks.ts";
import { type SeparatorSet, StringSplitOptions, type TrimCharacters } from "./options.ts";
import { trimWhiteSpace } from "./trim.ts";

const REMOVE_EMPTY_ENTRIES = 1;
const TRIM_ENTRIES = 2;

/**
 * The separator found at `position`, as its length; `0` when none matches. A `null`
 * `separators` list stands for white space (`Split()` without separators); a string
 * list matches in order and ignores empty entries.
 */
function separatorLengthAt(
  value: string,
  position: number,
  separators: readonly string[] | null,
): number {
  if (separators === null) {
    return isDotNetWhiteSpace(value.charCodeAt(position)) ? 1 : 0;
  }

  for (const separator of separators) {
    if (separator.length > 0 && value.startsWith(separator, position)) {
      return separator.length;
    }
  }

  return 0;
}

/** The position after the separators that start at `position` (`position` when none does). */
function skipSeparators(
  value: string,
  position: number,
  separators: readonly string[] | null,
): number {
  let next = position;
  let length = separatorLengthAt(value, next, separators);

  while (length > 0) {
    next += length;
    length = separatorLengthAt(value, next, separators);
  }

  return next;
}

/**
 * The separators a `Split` argument means: a character or string is one separator, an
 * array is a list of them. A `null` or empty array stands for white space; a `null` or
 * empty single string for no separator at all, as in .NET.
 */
function separatorsOf(separator: SeparatorSet, isArray: boolean): readonly string[] | null {
  if (typeof separator === "string") {
    return [separator];
  }

  if (separator == null || separator.length === 0) {
    return isArray ? null : [];
  }

  return separator;
}

/**
 * C#'s `value.Split(...)`: one helper for the `char`, `char[]`, `string` and `string[]`
 * separator overloads, with or without a `count` and `StringSplitOptions`. Unlike
 * JavaScript's `split(separator, limit)`, the last piece keeps the rest of the string
 * when `count` is reached.
 *
 * `isArray` is `true` for the `char[]` and `string[]` overloads, where a missing or empty
 * list splits at white space; the single `string` overload splits nowhere then.
 *
 * @throws ArgumentOutOfRangeException when `count` is negative.
 */
export function stringSplit(
  value: string,
  separator: SeparatorSet,
  isArray: boolean,
  count = Number.MAX_SAFE_INTEGER,
  options: StringSplitOptions = StringSplitOptions.None,
): string[] {
  requireNonNegative("count", count);

  if (count === 0) {
    return [];
  }

  const separators = separatorsOf(separator, isArray);
  const removeEmpty = (options & REMOVE_EMPTY_ENTRIES) !== 0;
  const trimEntries = (options & TRIM_ENTRIES) !== 0;
  const pieces: string[] = [];

  const add = (piece: string): void => {
    const entry = trimEntries ? trimWhiteSpace(piece) : piece;

    if (!removeEmpty || entry.length > 0) {
      pieces.push(entry);
    }
  };

  let pieceStart = 0;
  let position = 0;

  while (position < value.length && pieces.length < count - 1) {
    const length = separatorLengthAt(value, position, separators);

    if (length === 0) {
      position++;
    } else {
      add(value.slice(pieceStart, position));
      position += length;
      pieceStart = position;
    }
  }

  // A split into one piece returns the string whole; a longer one skips the empty entries
  // that precede its last piece.
  if (removeEmpty && count > 1) {
    pieceStart = skipSeparators(value, pieceStart, separators);
  }

  add(value.slice(pieceStart));

  return pieces;
}

/**
 * C#'s `value.Split(params char[])`: splits at any of the given characters, or at white
 * space when there are none. The characters come as separate arguments or as arrays of
 * them.
 */
export function stringSplitChars(
  value: string,
  ...separators: readonly TrimCharacters[]
): string[] {
  return stringSplit(value, separators.flat(), true);
}
