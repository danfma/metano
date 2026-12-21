/**
 * `System.String` searches: `IndexOf`, `LastIndexOf`, `StartsWith`, `EndsWith` and
 * `Contains`. They take counts, start indexes and comparisons that JavaScript's methods
 * read differently. Searches are ordinal; a case-insensitive comparison folds both sides
 * (see `case-folding.ts`).
 */
import { outOfRange, requireValue } from "./argument-checks.ts";
import { comparable } from "./case-folding.ts";
import type { StringComparison } from "./options.ts";

const INDEX_OUT_OF_RANGE_MESSAGE =
  "Index was out of range. Must be non-negative and less than or equal to the size of the collection.";

const COUNT_OUT_OF_RANGE_MESSAGE =
  "Count must be positive and count must refer to a location within the string/array/collection.";

/**
 * C#'s `value.IndexOf(text)` family: `(text)`, `(text, startIndex)`,
 * `(text, startIndex, count)` and the same with a trailing `StringComparison`. The
 * search covers `count` characters from `startIndex`, and the result is an index into
 * `value`.
 *
 * @throws ArgumentNullException when `text` is `null`.
 * @throws ArgumentOutOfRangeException when `startIndex` or `count` is outside the string.
 */
export function stringIndexOf(
  value: string,
  text: string,
  startIndex = 0,
  count?: number,
  comparison?: StringComparison,
): number {
  requireValue(text, "value");

  if (startIndex < 0 || startIndex > value.length) {
    throw outOfRange("startIndex", INDEX_OUT_OF_RANGE_MESSAGE);
  }

  const window = count ?? value.length - startIndex;

  if (window < 0 || window > value.length - startIndex) {
    throw outOfRange("count", COUNT_OUT_OF_RANGE_MESSAGE);
  }

  const found = comparable(value, comparison).indexOf(comparable(text, comparison), startIndex);

  return found !== -1 && found + text.length <= startIndex + window ? found : -1;
}

/**
 * C#'s `value.LastIndexOf(text)` family: `(text)`, `(text, startIndex)`,
 * `(text, startIndex, count)` and the same with a trailing `StringComparison`. Unlike
 * JavaScript's `lastIndexOf`, the search starts at `startIndex` and runs backwards over
 * `count` characters, and a match must lie wholly inside that window.
 *
 * @throws ArgumentNullException when `text` is `null`.
 * @throws ArgumentOutOfRangeException when `startIndex` or `count` is outside the string.
 */
export function stringLastIndexOf(
  value: string,
  text: string,
  startIndex?: number,
  count?: number,
  comparison?: StringComparison,
): number {
  requireValue(text, "value");

  if (value.length === 0) {
    return text.length === 0 ? 0 : -1;
  }

  const last = startIndex === undefined ? value.length - 1 : Math.min(startIndex, value.length - 1);

  if (startIndex !== undefined && (startIndex < 0 || startIndex > value.length)) {
    throw outOfRange(
      "startIndex",
      "Index was out of range. Must be non-negative and less than the size of the collection.",
    );
  }

  const window = count ?? last + 1;

  if (window < 0 || window > last + 1) {
    throw outOfRange("count", COUNT_OUT_OF_RANGE_MESSAGE);
  }

  if (text.length === 0) {
    return startIndex === undefined && count === undefined ? value.length : last + 1;
  }

  const lowest = last - window + 1;
  const latestStart = last - text.length + 1;

  if (latestStart < lowest) {
    return -1;
  }

  const found = comparable(value, comparison).lastIndexOf(
    comparable(text, comparison),
    latestStart,
  );

  return found >= lowest ? found : -1;
}

/**
 * C#'s `value.StartsWith(prefix, comparison)`.
 *
 * @throws ArgumentNullException when `prefix` is `null`.
 */
export function stringStartsWith(
  value: string,
  prefix: string,
  comparison: StringComparison,
): boolean {
  requireValue(prefix, "value");

  return comparable(value, comparison).startsWith(comparable(prefix, comparison));
}

/**
 * C#'s `value.EndsWith(suffix, comparison)`.
 *
 * @throws ArgumentNullException when `suffix` is `null`.
 */
export function stringEndsWith(
  value: string,
  suffix: string,
  comparison: StringComparison,
): boolean {
  requireValue(suffix, "value");

  return comparable(value, comparison).endsWith(comparable(suffix, comparison));
}

/**
 * C#'s `value.Contains(text, comparison)`.
 *
 * @throws ArgumentNullException when `text` is `null`.
 */
export function stringContains(value: string, text: string, comparison: StringComparison): boolean {
  requireValue(text, "value");

  return comparable(value, comparison).includes(comparable(text, comparison));
}
