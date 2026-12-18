import { absInt64, compareInt64, divRemInt64, divRemUInt64, formatInt64, maxInt64, maxUInt64, minInt64, minUInt64, objectEquals, parseInt64, parseUInt64, signInt64, tryParseInt64, tryParseUInt64 } from "metano-runtime";

export class NativeMembers {
  private constructor() { }

  static equal(a: bigint, b: bigint, u: bigint, v: bigint, o: Object): boolean {
    return (a === b) && (u === v) && objectEquals(a, o) && objectEquals(u, o);
  }

  static compare(a: bigint, b: bigint, u: bigint, v: bigint): number {
    return (compareInt64(a, b) + compareInt64(u, v)) | 0;
  }

  static text(a: bigint, u: bigint): string {
    return formatInt64(a, "N0") + formatInt64(u, "X") + a.toString() + u.toString();
  }

  static parse(s: string): bigint {
    return BigInt.asIntN(64, BigInt.asIntN(64, BigInt.asIntN(64, parseInt64(s) + parseInt64(s, 515)) + parseInt64(s)) + parseInt64(s, 71));
  }

  static uParse(s: string): bigint {
    return BigInt.asUintN(64, BigInt.asUintN(64, BigInt.asUintN(64, parseUInt64(s) + parseUInt64(s, 111)) + parseUInt64(s)) + parseUInt64(s, 515));
  }

  static tryParse(s: string): bigint {
    let b: bigint;
    let c: bigint;
    const [$found0, a] = tryParseInt64(s);

    return BigInt.asIntN(64, BigInt.asIntN(64, ($found0 ? a : -1n) + (([, b] = tryParseInt64(s))[0] ? b : -1n)) + (([, c] = tryParseInt64(s, 515))[0] ? c : -1n));
  }

  static uTryParse(s: string): bigint {
    let b: bigint;
    let c: bigint;
    const [$found0, a] = tryParseUInt64(s);

    return BigInt.asUintN(64, BigInt.asUintN(64, ($found0 ? a : 0n) + (([, b] = tryParseUInt64(s))[0] ? b : 0n)) + (([, c] = tryParseUInt64(s, 515))[0] ? c : 0n));
  }

  static statics(a: bigint, b: bigint): bigint {
    return BigInt.asIntN(64, BigInt.asIntN(64, BigInt.asIntN(64, BigInt.asIntN(64, absInt64(a) + maxInt64(a, b)) + minInt64(a, b)) + BigInt(signInt64(a))) + divRemInt64(a, b)[0]);
  }

  static uStatics(u: bigint, v: bigint): bigint {
    return BigInt.asUintN(64, BigInt.asUintN(64, BigInt.asUintN(64, maxUInt64(u, v) + minUInt64(u, v)) + BigInt.asUintN(64, BigInt(signInt64(u)))) + divRemUInt64(u, v)[1]);
  }
}
