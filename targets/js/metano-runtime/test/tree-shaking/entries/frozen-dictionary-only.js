// `FrozenDictionary` alone with its key view, as generated code imports it (spec 001 FR-124).
import { FrozenDictionary } from "./system/collections/frozen-dictionary.js";

export const keys = (items) => FrozenDictionary.from(items).keys;
