// `Split` and `Substring` alone, imported from the package root as a generated program does
// (the shape of `DomWidgetRenderer`, #958): the other string members stay out of the bundle.
import { stringSplit, stringSubstring } from "./index.js";

export function firstWord(text) {
  return stringSubstring(stringSplit(text, " ", false)[0], 0, 3);
}
