/** `string.Join` over a range of an array. */
import { ArgumentNullException } from "../exceptions/argument-null-exception.ts";
import { outOfRange, requireNonNegative } from "./argument-checks.ts";

/**
 * C#'s `string.Join(separator, values, startIndex, count)`: joins `count` strings from
 * `startIndex`. A `null` separator joins with no text.
 *
 * @throws ArgumentOutOfRangeException when `startIndex` or `count` is outside the array.
 */
export function stringJoinRange(
  separator: string | null,
  values: readonly (string | null | undefined)[],
  startIndex: number,
  count: number,
): string {
  if (values == null) {
    throw new ArgumentNullException("value");
  }

  requireNonNegative("startIndex", startIndex);
  requireNonNegative("count", count);

  if (startIndex > values.length - count) {
    throw outOfRange(
      "startIndex",
      `startIndex ('${startIndex}') must be less than or equal to '${values.length - count}'.`,
      startIndex,
    );
  }

  return values.slice(startIndex, startIndex + count).join(separator ?? "");
}
