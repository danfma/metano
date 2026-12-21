/**
 * The case-insensitive side of the ordinal searches: `OrdinalIgnoreCase` folds each code
 * point by its ordinal uppercase (`ordinalUppercaseOf`, shared with `StringComparer`).
 * The culture-sensitive `StringComparison` members behave as their ordinal counterparts,
 * since JavaScript has no culture-aware substring search.
 */
import { ordinalUppercaseOf } from "../json/ordinal-ignore-case.ts";
import { StringComparison } from "./options.ts";

/** `true` for the `StringComparison` members that ignore case. */
export function ignoresCase(comparison: StringComparison | undefined): boolean {
  return (
    comparison === StringComparison.CurrentCultureIgnoreCase ||
    comparison === StringComparison.InvariantCultureIgnoreCase ||
    comparison === StringComparison.OrdinalIgnoreCase
  );
}

/**
 * `value` with each code point replaced by its ordinal uppercase when that has the same
 * UTF-16 length, so the result has the length of `value` and an index into one is an
 * index into the other.
 */
export function foldCase(value: string): string {
  let folded = "";

  for (const character of value) {
    const upper = ordinalUppercaseOf(character);

    folded += upper.length === character.length ? upper : character;
  }

  return folded;
}

/** `value` as the search compares it: folded when `comparison` ignores case. */
export function comparable(value: string, comparison: StringComparison | undefined): string {
  return ignoresCase(comparison) ? foldCase(value) : value;
}
