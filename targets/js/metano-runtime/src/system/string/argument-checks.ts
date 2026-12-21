/**
 * The argument checks the `System.String` members share: .NET's exceptions, with .NET's
 * parameter names, for a `null` or an out-of-range argument where JavaScript clamps,
 * swaps or reads `undefined`.
 */
import { ArgumentNullException } from "../exceptions/argument-null-exception.ts";
import { ArgumentOutOfRangeException } from "../exceptions/argument-out-of-range-exception.ts";

/** `value`, or an ArgumentNullException named `paramName` when it is `null` or `undefined`. */
export function requireValue(value: string | null | undefined, paramName: string): string {
  if (value == null) {
    throw new ArgumentNullException(paramName);
  }

  return value;
}

export function outOfRange(
  paramName: string,
  message: string,
  actualValue?: number,
): ArgumentOutOfRangeException {
  return new ArgumentOutOfRangeException(paramName, actualValue, message);
}

export function requireNonNegative(paramName: string, value: number): void {
  if (value < 0) {
    throw outOfRange(paramName, `${paramName} ('${value}') must be a non-negative value.`, value);
  }
}
