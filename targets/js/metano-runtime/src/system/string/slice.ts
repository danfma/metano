/**
 * `System.String` members that cut or splice by index: `Substring`, `Remove`, `Insert` and
 * `ToCharArray`. `Substring(start, length)` takes a length where JavaScript's `substring`
 * takes an end index; the others have no JavaScript namesake. Each throws .NET's
 * exceptions for a bad range.
 */
import { outOfRange, requireNonNegative, requireValue } from "./argument-checks.ts";

/**
 * Throws unless `startIndex` is inside `value` (`0` to its length). .NET reads a negative
 * index as the unsigned number it wraps to (`4294967295` for `-1`) in this message.
 */
function requireStartIndexInside(value: string, startIndex: number): void {
  const unsigned = startIndex >>> 0;

  if (unsigned > value.length) {
    throw outOfRange(
      "startIndex",
      `startIndex ('${unsigned}') must be less than or equal to '${value.length}'.`,
      unsigned,
    );
  }
}

/**
 * C#'s `value.Substring(startIndex)` and `value.Substring(startIndex, length)`: the
 * `length` characters from `startIndex`, or the rest of the string.
 *
 * @throws ArgumentOutOfRangeException when an argument is negative or the range ends
 *   beyond the string.
 */
export function stringSubstring(value: string, startIndex: number, length?: number): string {
  requireNonNegative("startIndex", startIndex);

  if (startIndex > value.length) {
    throw outOfRange("startIndex", "startIndex cannot be larger than length of string.");
  }

  if (length === undefined) {
    return value.slice(startIndex);
  }

  requireNonNegative("length", length);

  if (length > value.length - startIndex) {
    throw outOfRange("length", "Index and length must refer to a location within the string.");
  }

  return value.slice(startIndex, startIndex + length);
}

/**
 * C#'s `value.Remove(startIndex)` and `value.Remove(startIndex, count)`: the string
 * without the `count` characters from `startIndex`, or without everything from it.
 *
 * @throws ArgumentOutOfRangeException when an argument is negative or the range ends
 *   beyond the string.
 */
export function stringRemove(value: string, startIndex: number, count?: number): string {
  if (count === undefined) {
    if (startIndex < 0) {
      throw outOfRange("startIndex", "StartIndex cannot be less than zero.");
    }

    if (startIndex > value.length) {
      throw outOfRange("startIndex", "startIndex cannot be larger than length of string.");
    }

    return value.slice(0, startIndex);
  }

  requireNonNegative("startIndex", startIndex);
  requireNonNegative("count", count);

  if (count > value.length - startIndex) {
    throw outOfRange(
      "count",
      `count ('${count}') must be less than or equal to '${value.length - startIndex}'.`,
      count,
    );
  }

  return value.slice(0, startIndex) + value.slice(startIndex + count);
}

/**
 * C#'s `value.Insert(startIndex, text)`.
 *
 * @throws ArgumentNullException when `text` is `null`.
 * @throws ArgumentOutOfRangeException when `startIndex` is outside the string.
 */
export function stringInsert(value: string, startIndex: number, text: string): string {
  requireValue(text, "value");

  requireStartIndexInside(value, startIndex);

  return value.slice(0, startIndex) + text + value.slice(startIndex);
}

/**
 * C#'s `value.ToCharArray()` and `value.ToCharArray(startIndex, length)`: the UTF-16 code
 * units, each as a one-character string.
 *
 * @throws ArgumentOutOfRangeException when the range is outside the string.
 */
export function stringToCharArray(value: string, startIndex = 0, length?: number): string[] {
  requireStartIndexInside(value, startIndex);

  const window = length ?? value.length - startIndex;

  requireNonNegative("length", window);

  if (startIndex > value.length - window) {
    throw outOfRange(
      "startIndex",
      `startIndex ('${startIndex}') must be less than or equal to '${value.length - window}'.`,
      startIndex,
    );
  }

  return value.slice(startIndex, startIndex + window).split("");
}
