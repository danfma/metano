/**
 * `System.String` trimming: `Trim`, `TrimStart` and `TrimEnd`, which remove the given
 * characters, or .NET's white space when there are none.
 */
import { isDotNetWhiteSpace } from "../strings.ts";
import type { TrimCharacters } from "./options.ts";

/** The characters a trim removes: the given ones, or white space when there are none. */
function trimPredicate(characters: readonly TrimCharacters[]): (unit: string) => boolean {
  const set = characters.flat();

  return set.length === 0
    ? (unit) => isDotNetWhiteSpace(unit.charCodeAt(0))
    : (unit) => set.includes(unit);
}

function trimmed(
  value: string,
  characters: readonly TrimCharacters[],
  atStart: boolean,
  atEnd: boolean,
): string {
  const removes = trimPredicate(characters);
  let start = 0;
  let end = value.length;

  while (atStart && start < end && removes(value[start] as string)) {
    start++;
  }

  while (atEnd && end > start && removes(value[end - 1] as string)) {
    end--;
  }

  return value.slice(start, end);
}

/** `value` without .NET's white space at both ends: what `StringSplitOptions.TrimEntries` applies. */
export function trimWhiteSpace(value: string): string {
  return trimmed(value, [], true, true);
}

/**
 * C#'s `value.Trim(trimChar)` / `value.Trim(params char[])`: removes the given
 * characters from both ends, or .NET's white space when none are given. The characters
 * come as separate arguments or as arrays of them.
 */
export function stringTrim(value: string, ...characters: readonly TrimCharacters[]): string {
  return trimmed(value, characters, true, true);
}

/** C#'s `value.TrimStart(trimChar)` / `value.TrimStart(params char[])`. */
export function stringTrimStart(value: string, ...characters: readonly TrimCharacters[]): string {
  return trimmed(value, characters, true, false);
}

/** C#'s `value.TrimEnd(trimChar)` / `value.TrimEnd(params char[])`. */
export function stringTrimEnd(value: string, ...characters: readonly TrimCharacters[]): string {
  return trimmed(value, characters, false, true);
}
