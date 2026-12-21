/** `System.String` padding: `PadLeft` and `PadRight`, which throw for a negative width. */
import { requireNonNegative } from "./argument-checks.ts";

/**
 * C#'s `value.PadLeft(totalWidth)` and `value.PadLeft(totalWidth, paddingChar)`.
 *
 * @throws ArgumentOutOfRangeException when `totalWidth` is negative.
 */
export function stringPadLeft(value: string, totalWidth: number, paddingChar = " "): string {
  requireNonNegative("totalWidth", totalWidth);

  return value.padStart(totalWidth, paddingChar);
}

/**
 * C#'s `value.PadRight(totalWidth)` and `value.PadRight(totalWidth, paddingChar)`.
 *
 * @throws ArgumentOutOfRangeException when `totalWidth` is negative.
 */
export function stringPadRight(value: string, totalWidth: number, paddingChar = " "): string {
  requireNonNegative("totalWidth", totalWidth);

  return value.padEnd(totalWidth, paddingChar);
}
