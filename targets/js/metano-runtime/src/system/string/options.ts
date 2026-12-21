/**
 * The enums and argument shapes the `System.String` members share (#661). A leaf module,
 * with no import, so a comparer or a hash that only names a `StringComparison` does not
 * load the string members.
 */

/**
 * Mirror of `System.StringComparison`. The numeric values match the .NET enum, so a
 * value read from serialized C# data keeps its meaning.
 */
export const StringComparison = {
  CurrentCulture: 0,
  CurrentCultureIgnoreCase: 1,
  InvariantCulture: 2,
  InvariantCultureIgnoreCase: 3,
  Ordinal: 4,
  OrdinalIgnoreCase: 5,
} as const;

export type StringComparison = (typeof StringComparison)[keyof typeof StringComparison];

/**
 * Mirror of `System.StringSplitOptions` (a flags enum). The numeric values match the
 * .NET enum.
 */
export const StringSplitOptions = {
  None: 0,
  RemoveEmptyEntries: 1,
  TrimEntries: 2,
} as const;

export type StringSplitOptions = (typeof StringSplitOptions)[keyof typeof StringSplitOptions];

/** One character a trim removes, or an array of them (a `char[]` argument spread). */
export type TrimCharacters = string | readonly string[];

/** The separators a split accepts: one character or string, or a list of them. */
export type SeparatorSet = string | readonly string[] | null | undefined;
