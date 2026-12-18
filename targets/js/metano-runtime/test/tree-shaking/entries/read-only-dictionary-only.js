// `ReadOnlyDictionary` alone, as generated code imports it (spec 001 FR-125).
import { ReadOnlyDictionary } from "./system/collections/read-only-dictionary.js";

export const view = (source) => new ReadOnlyDictionary(source).keys;
