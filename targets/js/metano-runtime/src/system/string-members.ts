/**
 * Runtime helpers for the `System.String` members whose C# arguments or results differ
 * from the closest JavaScript built-in (#661): `Substring(start, length)` takes a length
 * where `substring` takes an end index, `Remove` / `Insert` / `PadLeft` / `ToCharArray`
 * have no JavaScript namesake, `IndexOf` / `LastIndexOf` / `Split` / `Trim` take counts,
 * start indexes, character sets and comparisons that JavaScript's methods read
 * differently, and every one of them throws .NET's exceptions for a bad argument where
 * JavaScript clamps or swaps. The compiler maps each member here declaratively
 * (`Metano/Runtime/Strings.cs`); every helper reads its arguments once.
 *
 * A barrel over the focused modules under `string/` (`options`, `slice`, `pad`, `join`,
 * `search`, `trim`, `split`, `replace`; the internal `argument-checks` and `case-folding`
 * back them but are not re-exported), so a program that calls `Split` and `Substring`
 * bundles neither `Replace` nor `PadLeft`.
 *
 * Searches are ordinal. The culture-sensitive `StringComparison` members behave as
 * their ordinal counterparts (JavaScript has no culture-aware substring search), and a
 * case-insensitive search folds each code point by its ordinal uppercase, as
 * `OrdinalIgnoreCase` does (`ordinalUppercaseOf`, shared with `StringComparer`).
 * `Equals` and `Compare` with a comparison live in `string-comparison.ts`.
 */
export * from "./string/join.ts";
export * from "./string/options.ts";
export * from "./string/pad.ts";
export * from "./string/replace.ts";
export * from "./string/search.ts";
export * from "./string/slice.ts";
export * from "./string/split.ts";
export { stringTrim, stringTrimEnd, stringTrimStart } from "./string/trim.ts";
