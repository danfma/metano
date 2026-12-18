/**
 * `System.Convert` from a `string` into the types C# holds in a `number` or a `boolean`
 * (#686). Each parses as the target type's `Parse` does, with its exceptions, except that
 * `null` converts to the type's default. The 64-bit targets are in `int64-convert.ts`.
 */
import {
  parseBoolean,
  parseByte,
  parseFloat32,
  parseFloat64,
  parseInt16,
  parseInt32,
  parseSByte,
  parseUInt16,
  parseUInt32,
} from "./number-parsing.ts";

/** `Convert.ToSByte(string)`. */
export function convertStringToSByte(text: string | null | undefined): number {
  return text == null ? 0 : parseSByte(text);
}

/** `Convert.ToByte(string)`. */
export function convertStringToByte(text: string | null | undefined): number {
  return text == null ? 0 : parseByte(text);
}

/** `Convert.ToInt16(string)`. */
export function convertStringToInt16(text: string | null | undefined): number {
  return text == null ? 0 : parseInt16(text);
}

/** `Convert.ToUInt16(string)`. */
export function convertStringToUInt16(text: string | null | undefined): number {
  return text == null ? 0 : parseUInt16(text);
}

/** `Convert.ToInt32(string)`. */
export function convertStringToInt32(text: string | null | undefined): number {
  return text == null ? 0 : parseInt32(text);
}

/** `Convert.ToUInt32(string)`. */
export function convertStringToUInt32(text: string | null | undefined): number {
  return text == null ? 0 : parseUInt32(text);
}

/** `Convert.ToSingle(string)`. */
export function convertStringToSingle(text: string | null | undefined): number {
  return text == null ? 0 : parseFloat32(text);
}

/** `Convert.ToDouble(string)`. */
export function convertStringToDouble(text: string | null | undefined): number {
  return text == null ? 0 : parseFloat64(text);
}

/** `Convert.ToBoolean(string)`. */
export function convertStringToBoolean(text: string | null | undefined): boolean {
  return text == null ? false : parseBoolean(text);
}
