# Contract: TypeScript emission for 64-bit integers

**Normative for**: FR-002, FR-004, FR-007–FR-044, FR-058–FR-060. Every row below is a golden (FR-063) and a
row of the reference conformance matrix (FR-064). `l`, `m` are `long`; `u`, `v` are `ulong`; `i` is `int`;
`ui` is `uint`; `d` is `double`; `f` is `float`; `dm` is `decimal`; `b` is `BigInteger`; `c` is `char`;
`n` is an `int` shift count. "unchecked" is the default context; "checked" is a `checked(...)` /
`checked { }` site or a project with `CheckForOverflowUnderflow` (FR-023).

Helpers come from `metano-runtime` (contracts/runtime-int64.md) and are imported by name only when used.

## Types

| C# | TypeScript |
|---|---|
| `long`, `ulong`, `nint`, `nuint` | `bigint` |
| `long?` | `bigint \| null` |
| `long[]`, `List<long>` (2.x mapping), `IEnumerable<ulong>` | `bigint[]`, `bigint[]`, `Iterable<bigint>` (the collection mapping itself is 011's) |
| `Dictionary<long, string>` | `Map<bigint, string>` (2.x) / `Dictionary<bigint, string>` (011) |
| `[PlainObject] record Dto(long Id, long? Ref)` | `interface Dto { id?: bigint; ref?: bigint \| null }` |
| `[Branded] struct UserId(long Value)` | `type UserId = bigint & { readonly __brand: "UserId" }` |
| `System.Numerics.BigInteger` | `bigint` (unchanged) |
| `enum Big : long { A = 1 }` | `export const Big = { A: 1n } as const;` + alias (spec 011 FR-044 as amended by #701; DECIDED-15 superseded) |

## Literals, constants and zero values

| C# | TypeScript |
|---|---|
| `5L`, `5UL`, `long x = 5;` | `5n`, `5n`, `let x: bigint = 5n;` |
| `0xFFFF_FFFF_FFFF_FFFFUL` | `18446744073709551615n` |
| `const long Big = 9007199254740993L;` | `static readonly big: bigint = 9007199254740993n;` |
| `long.MaxValue`, `long.MinValue`, `ulong.MaxValue` | `9223372036854775807n`, `-9223372036854775808n`, `18446744073709551615n` |
| `nint.MaxValue`, `IntPtr.Size` (member mappings; not C# constants) | `9223372036854775807n`, `8` |
| `1L << 40` | `1099511627776n` |
| `unchecked((long)ulong.MaxValue)` | `-1n` |
| `l + 1` | `BigInt.asIntN(64, l + 1n)` |
| `default(long)`, field without initializer | `0n` |
| `void M(long x = 5)` | `m(x: bigint = 5n)` |
| `new long[3]` | `new Array<bigint>(3).fill(0n)` |

## Conversions (FR-010–FR-019)

| C# | unchecked | checked |
|---|---|---|
| `long x = i;` / `M(i)` / `return i;` / `c ? i : l` / `new List<long> { i }` / `() => i` | `BigInt(i)` | same |
| `long x = ui;` | `BigInt(ui)` | same |
| `long x = c;` | `BigInt(c.charCodeAt(0))` | same |
| `(int)l` | `Number(BigInt.asIntN(32, l))` | `Number(checkedNarrow(l, 32, true))` |
| `(uint)l` | `Number(BigInt.asUintN(32, l))` | `Number(checkedNarrow(l, 32, false))` |
| `(short)l`, `(ushort)l`, `(sbyte)l`, `(byte)l` | `Number(BigInt.asIntN(16, l))`, `Number(BigInt.asUintN(16, l))`, `Number(BigInt.asIntN(8, l))`, `Number(BigInt.asUintN(8, l))` | `Number(checkedNarrow(l, 16, true))`, … |
| `(char)l` | `String.fromCharCode(Number(BigInt.asUintN(16, l)))` | `String.fromCharCode(Number(checkedNarrow(l, 16, false)))` |
| `(ulong)l` | `BigInt.asUintN(64, l)` | `checkedUInt64(l)` |
| `(long)u` | `BigInt.asIntN(64, u)` | `checkedInt64(u)` |
| `double x = l;` / `(double)l` | `Number(l)` | same |
| `float x = l;` / `(float)l` | `int64ToSingle(l)` | same |
| `(long)d`, `(long)f` | `int64FromDouble(d)` | `int64FromDoubleChecked(d)` |
| `(int)d`, `(uint)d` (any source, FR-070) | `int32FromDouble(d)`, `uint32FromDouble(d)` | `int32FromDoubleChecked(d)`, `uint32FromDoubleChecked(d)` |
| `(byte)d`, `(short)d`, … (FR-070) | saturate to `int`, keep the low bits (`int32FromDouble(d) & 0xFF`, `(int32FromDouble(d) << 16) >> 16`, …) | the `…Checked` helper, then the target range check |
| `long x = (int)d;` | `BigInt(int32FromDouble(d))` | `BigInt(int32FromDoubleChecked(d))` |
| `(ulong)d` | `uint64FromDouble(d)` | `uint64FromDoubleChecked(d)` |
| `decimal x = l;` / `(decimal)l` | `new Decimal(l.toString())` | same |
| `(long)dm` | `int64FromDecimal(dm)` | same (always checked, DECIDED-11) |
| `(ulong)dm` | `uint64FromDecimal(dm)` | same |
| `BigInteger x = l;` | `l` | same |
| `(long)b` | `int64FromBigInteger(b)` | same (always checked) |
| `(ulong)b` | `uint64FromBigInteger(b)` (`… for a UInt64.` outside the range, but `Arithmetic operation resulted in an overflow.` for a value in (int.MinValue, −1], as .NET 10 throws) | same (always checked) |
| `(int)b`, `(uint)b`, `(short)b`, `(char)b` | `int32FromBigInteger(b)`, `uint32FromBigInteger(b)`, `narrowFromBigInteger(b, 16, true)`, `String.fromCharCode(narrowFromBigInteger(b, 16, false))` | same (always checked, slice 012g) |
| `(double)b`, `(float)b`, `(decimal)b` | `doubleFromBigInteger(b)`, `Math.fround(doubleFromBigInteger(b))`, `new Decimal(decimalTextFromBigInteger(b))` | same |
| `(BigInteger)d`, `(BigInteger)dm` | `bigIntegerFromDouble(d)`, `bigIntegerFromDecimal(dm)` | same |
| `(long)e` (enum of 32 bits or fewer) | `BigInt(e)` | same |
| `(long)e`, `(ulong)e` (`long` enum) | `e`, `BigInt.asUintN(64, e)` | `e`, `checkedUInt64(e)` |
| `(IntEnum)l` | `Number(BigInt.asIntN(32, l))` | `Number(checkedNarrow(l, 32, true))` |
| `(LongEnum)l`, `(LongEnum)i` | `l` (`l as E` for a closed-union alias), `BigInt(i)` | same (#701) |
| `(long)ue`, `(ulong)ue` (`ulong` enum) | `BigInt.asIntN(64, ue)`, `ue` | `checkedInt64(ue)`, `ue` (#701) |
| `(ULongEnum)i`, `(ULongEnum)l` | `BigInt.asUintN(64, BigInt(i))`, `BigInt.asUintN(64, l)` | `checkedUInt64(BigInt(i))`, `checkedUInt64(l)` (#701) |
| `Convert.ToInt64(e)` / `Convert.ToUInt64(e)` (binds the `object` overload) | `convertObjectToInt64(v)` / `convertObjectToUInt64(v)`, which unbox a 64-bit enum box (its raw `bigint`) as they unbox any box | same (#701) |
| `long? x = ni;` (`int? ni`, identifier) | `ni == null ? null : BigInt(ni)` (also catches `undefined`) | same |
| `long? x = F();` (`int? F()`) | `mapNullable(f(), BigInt)` | same |

## Overflow (FR-021–FR-026)

| C# | unchecked | checked |
|---|---|---|
| `l + m`, `l - m`, `l * m` | `BigInt.asIntN(64, l + m)` | `checkedInt64(l + m)` |
| `u + v`, `u - v`, `u * v` | `BigInt.asUintN(64, u + v)` | `checkedUInt64(u + v)` |
| `l + i` | `BigInt.asIntN(64, l + BigInt(i))` | `checkedInt64(l + BigInt(i))` |
| `-l` | `BigInt.asIntN(64, -l)` | `checkedInt64(-l)` |
| `~l`, `~u` | `~l`, `BigInt.asUintN(64, ~u)` | same |
| `l++;` (statement) | `l = BigInt.asIntN(64, l + 1n);` | `l = checkedInt64(l + 1n);` |
| `x = l++;` | `x = BigInt.asIntN(64, (l = BigInt.asIntN(64, l + 1n)) - 1n);` (the stored value stepped back, exact modulo 2^64, so no temporary and no IIFE) | `x = (l = checkedInt64(l + 1n)) - 1n;` (a step that did not throw was exact) |
| `this.Total += i;` | `this.total = BigInt.asIntN(64, this.total + BigInt(i));` | `this.total = checkedInt64(this.total + BigInt(i));` |
| `arr[k] *= 2;` (`long[] arr`, `k` with side effects) | the existing indexer read-modify-write lowering (`k` evaluated once) with `BigInt.asIntN(64, … * 2n)` | with `checkedInt64` |
| `nl + 1` (`long? nl`) | the lifted lowering with `BigInt.asIntN(64, nl + 1n)` in its non-null branch | with `checkedInt64` |
| `checked(e)`, `unchecked(e)` | the lowering of `e` | — |
| `checked { s; }` | `{ s; }` with `s` lowered in a checked context | — |
| `checked { Func<long> f = () => l + 1; }` | — | `const f = () => checkedInt64(l + 1n);` (the lambda inherits the context) |
| `checked { long G() => l * 2; }` (local function) | — | `const g = (): bigint => checkedInt64(l * 2n);` once local functions are supported; today the statement reports `MS0001` in every mode (slice 012c, deferred) |
| `checked { l <<= 1; }` | — | `l = BigInt.asIntN(64, l << 1n);` (shifts never check; no throw at `long.MaxValue`) |
| `l /= m;`, `l %= m;`, `l &= m;`, `l >>= n;`, `l >>>= 2;` | `l = divInt64(l, m);`, `l = remInt64(l, m);`, `l &= m;` (the native compound operator, which stores the same unwrapped value), `l = l >> BigInt(n & 63);`, `l = BigInt.asIntN(64, BigInt.asUintN(64, l) >> 2n);` | same (the division helpers check their own cases) |

## Integers of 32 bits or fewer (FR-074–FR-077, #639)

`i` is an `int`, `u` a `uint`, `b` a `byte`, `sb` an `sbyte`, `s` a `short`, `us` a `ushort`; all are
`number`s. Unchecked rows import nothing.

| C# | unchecked | checked |
|---|---|---|
| `(int)u` | `u \| 0` | `checkedInt32(u)` |
| `(uint)i` | `i >>> 0` | `checkedUInt32(i)` |
| `(short)i` | `(i << 16) >> 16` | `checkedNarrowNumber(i, 16, true)` |
| `(ushort)i` | `i & 0xFFFF` | `checkedNarrowNumber(i, 16, false)` |
| `(sbyte)i` | `(i << 24) >> 24` | `checkedNarrowNumber(i, 8, true)` |
| `(byte)i` | `i & 0xFF` | `checkedNarrowNumber(i, 8, false)` |
| `(byte)sb`, `(sbyte)b`, `(ushort)s`, `(uint)sb` | `sb & 0xFF`, `(b << 24) >> 24`, `s & 0xFFFF`, `sb >>> 0` | the helper of the target |
| `(int)b`, `(uint)us`, `(short)b`, `(int)i` | `b`, `us`, `b`, `i` (the value cannot change) | same |
| `(byte)(i & 0xFF)` | `i & 255` (the operand fits the target) | same |
| `(byte)(b1 + b2)` | `(b1 + b2) & 0xFF` | `checkedNarrowNumber(b1 + b2, 8, false)` |
| `unchecked((uint)-1)`, `unchecked((byte)300)` | `4294967295`, `44` (folded) | — |
| `(byte?)ni` (`int? ni`) | `ni == null ? null : ni & 0xFF` | `ni == null ? null : checkedNarrowNumber(ni, 8, false)` |
| `(byte)d` (`double d`) | `int32FromDouble(d) & 0xFF` (FR-070) | `Number(checkedNarrow(BigInt(int32FromDoubleChecked(d)), 8, false))` (FR-070, unchanged) |
| `(byte)l` (`long l`) | `Number(BigInt.asUintN(8, l))` (FR-012) | `Number(checkedNarrow(l, 8, false))` |
| `b += 1;`, `b++;` | `b = (b + 1) & 0xFF;` | `b = checkedNarrowNumber(b + 1, 8, false);` |
| `x = b++;` | `x = ((b = (b + 1) & 0xFF) - 1) & 0xFF;` | `x = (b = checkedNarrowNumber(b + 1, 8, false)) - 1;` |
| `s *= 3;`, `--sb;` | `s = ((s * 3) << 16) >> 16;`, `sb = ((sb - 1) << 24) >> 24;` | `checkedNarrowNumber(s * 3, 16, true)`, … |
| `us <<= 4;` | `us = (us << 4) & 0xFFFF;` | `us = checkedNarrowNumber(us << 4, 16, false);` (the store checks, the shift does not) |
| `s >>>= n;` | `s = ((s >>> n) << 16) >> 16;` | `s = checkedNarrowNumber((s >>> n) \| 0, 16, true);` |
| `b \|= m;`, `b &= m;`, `b ^= m;`, `us >>= 4;`, `b %= m;` | the native compound operator (the value stays in range) | same |
| `sb /= d;` / `b /= d;` | `sb = (intDiv(sb, d) << 24) >> 24;` / `b = intDiv(b, d);` | `checkedNarrowNumber(intDiv(sb, d), 8, true)` / same |
| `this.Field += 200;`, `cells[i]++;` | `this.field = (this.field + 200) & 0xFF;`, `cells[i] = (cells[i] + 1) & 0xFF;` (receiver and index once, FR-024) | with the helper |
| `u & v`, `u \| v`, `u ^ v` | `(u & v) >>> 0`, … | same (never checks) |
| `u & 0xFF`, `u & b` | `u & 255`, `u & b` (bit 31 stays clear) | same |
| `~u` | `~u >>> 0` | same |
| `u << n` | `(u << n) >>> 0` | same |
| `u >> n`, `u >>> n` | `u >>> n` | same |
| `u \|= v;`, `u <<= 1;`, `u >>= 1;` | `u = (u \| v) >>> 0;`, `u = (u << 1) >>> 0;`, `u >>>= 1;` | same |
| `1u << 31`, `~0u` | `2147483648`, `4294967295` (folded) | same |
| `i >> n`, `i & j`, `~i` | `i >> n`, `i & j`, `~i` | same |
| `i << n`, `i <<= n;` | `i << n`, `i <<= n;` (the core wraps the shift; JavaScript's `<<` computes in 32 signed bits, which is that wrap) | same |
| `(int)(i + j)`, `(uint)(u - v)` (the operand's own type) | `i + j`, `u - v` (no conversion, **not wrapped**) | `checkedInt32(i + j)`, `checkedUInt32(u - v)` (the arithmetic is checked) |
| `counts[key]++;` (`Dictionary<string, int>`) | not lowered by this section (no reduction is needed; the pre-existing emission of a dictionary-entry store is not valid JavaScript) | `MS0001` (`'counts[key]++' on a dictionary entry is not supported.`) |
| `d[k] <<= 1;`, `d[k] >>>= 1;` (`int` value), `d[k] >>= 1;` (`uint` value) | `MS0001` (`'d[k] <<= 1' on a dictionary entry is not supported.`) | same |
| `h.Next().I <<= n;`, `h.Ints[k++] <<= n;` | `h.next().i <<= n;`, `h.ints[k++] <<= n;` (the native operator evaluates its target once; no receiver is bound) | same |
| `1 << 31`, `v + (1 << 32)`, `1 << 4` (`int`) | `-2147483648`, `v + 1` (folded: the result leaves `int`, or C# masks the count), `1 << 4` | same |
| `i >>> n` | `(i >>> n) \| 0` | same |
| `i + j`, `i - j`, `i * j` | `i + j`, … (**not wrapped: the known gap**) | `checkedInt32(i + j)`, … |
| `u + v`, `u - v`, `u * v` | `u + v`, … (not wrapped) | `checkedUInt32(u + v)`, … |
| `-i` | `-i` (not wrapped) | `checkedInt32(-i)` |
| `i++;`, `i += j;` | `i++;`, `i += j;` | `i = checkedInt32(i + 1);`, `i = checkedInt32(i + j);` |
| `x = i++;` | `x = i++;` | `x = (i = checkedInt32(i + 1)) - 1;` |
| `b1 + b2`, `s1 * s2` (promoted to `int`) | `b1 + b2`, `s1 * s2` | same (cannot overflow `int`); `us1 * us2` → `checkedInt32(us1 * us2)` |
| `i << n` | `i << n` | same (shifts never check) |

Dart (a 64-bit `int`): `(byte)i` → `i.toUnsigned(8)`, `(int)u` → `u.toSigned(32)`, `b += 1` →
`b = (b + 1).toUnsigned(8)`, `u | v` → `(u | v).toUnsigned(32)`, `i << n` → `(i << n).toSigned(32)`,
`i >>> n` → `(i.toUnsigned(32) >>> n).toSigned(32)`, `u >> n` → `u >> n`, `i <<= n` →
`i = (i << n).toSigned(32)`, `u >>= n` → `u = u >> n`. A 32-bit shift count is not masked, so
any count outside 0..31, constant or not, differs from C# unless the whole shift is a constant
expression (`a << 32` is `0`, C# gives `a`); a negative count throws `ArgumentError`. Dart never throws in a
checked context (DECIDED-19): checked `int` / `uint` arithmetic prints as its unchecked form
(`checked(i + j)` → `i + j`), and a checked conversion or narrow store prints the narrowing of its
unchecked form (`checked((byte)i)` → `i.toUnsigned(8)`).

## Operators (FR-027–FR-034)

| C# | TypeScript |
|---|---|
| `l / m`, `l % m` | `divInt64(l, m)`, `remInt64(l, m)` |
| `u / v`, `u % v` | `divUInt64(u, v)`, `remUInt64(u, v)` |
| `l / 7`, `l % 7` | `l / 7n`, `l % 7n` |
| `l / -1`, `l % -1` (constant) | `divInt64(l, -1n)`, `remInt64(l, -1n)` (a constant `0` divisor is C#'s CS0020, so it never reaches the output) |
| `l /= m;` | `l = divInt64(l, m);` |
| `nl / nm` (`long?`) | `nl == null \|\| nm == null ? null : divInt64(nl, nm)` (the lifted lowering every operator shares, as for `intDiv`; the helper also returns `null` for a `null` operand, for hand-written callers) |
| `l << 3`, `l << 70` | `BigInt.asIntN(64, l << 3n)`, `BigInt.asIntN(64, l << 6n)` |
| `l << n` | `BigInt.asIntN(64, l << BigInt(n & 63))` |
| `u << n` | `BigInt.asUintN(64, u << BigInt(n & 63))` |
| `l >> n`, `u >> n` | `l >> BigInt(n & 63)`, `u >> BigInt(n & 63)` |
| `l << c` (`char c`) | `l << BigInt(c.charCodeAt(0) & 63)`: the implicit `char` → `int` conversion is a core `IrNumericConversion` (spec 001 FR-071, #501) |
| `l >>> 2` | `BigInt.asIntN(64, BigInt.asUintN(64, l) >> 2n)` |
| `u >>> 2` | `u >> 2n` |
| `l & m`, `l \| m`, `l ^ m` | `l & m`, `l \| m`, `l ^ m` |
| `l == m`, `l != 5`, `l == i` | `l === m`, `l !== 5n`, `l === BigInt(i)` |
| `l < i`, `l >= ui` | `l < i`, `l >= ui` (exact mixed comparison, FR-069) |
| `ui < i` (C# compares in `long`) | `ui < i` (both 32-bit or narrower, FR-069) |
| `ui + i`, `ui * i`, `-ui` (C# evaluates in `long`) | `BigInt.asIntN(64, BigInt(ui) + BigInt(i))`, `BigInt.asIntN(64, BigInt(ui) * BigInt(i))`, `BigInt.asIntN(64, -BigInt(ui))` |
| `int r = (int)(ui + i);` | `Number(BigInt.asIntN(32, BigInt.asIntN(64, BigInt(ui) + BigInt(i))))` |
| `l is 0 or > 10` | `l === 0n \|\| l > 10n` |
| `switch (l) { case 1L << 40: … }` | `switch (l) { case 1099511627776n: … }` |
| `l switch { 5 => "five", _ => "other" }` | the existing switch-expression lowering with `5n` |
| `"id=" + l`, `$"{l}"`, `l.ToString()` | `"id=" + l`, `` `${l}` ``, `l.toString()` |
| `+l` | `l` |

## BCL (FR-035–FR-044)

| C# | TypeScript |
|---|---|
| `Math.Abs(l)`, `long.Abs(l)` | `absInt64(l)` |
| `Math.Max(l, m)`, `Math.Min(u, v)` | `maxInt64(l, m)`, `minUInt64(u, v)` |
| `Math.Max(i, l)` | `maxInt64(BigInt(i), l)` |
| `Math.Sign(l)` | `signInt64(l)` |
| `Math.Clamp(l, lo, hi)` / `long.Clamp` / `nint.Clamp` | `clampInt64(l, lo, hi)` |
| `Math.DivRem(l, m)` | `divRemInt64(l, m)` (a `[quotient, remainder]` tuple) |
| `Math.BigMul(l, m, out var low)` | `const [high, low] = bigMulInt64(l, m)` (out-parameter lowering) |
| `Math.Pow(l, 2)` | `Math.pow(Number(l), 2)` |
| `arr[l]`, `arr.LongLength`, `new int[l]` | `arr[Number(l)]`, `BigInt(arr.length)`, `new Array<number>(Number(l)).fill(0)` |
| `Convert.ToDecimal(l)` | `new Decimal(l.toString())` |
| `Console.WriteLine(l)` | `console.log(String(l))` (`Console.Write` is unmapped: `MS0001`, FR-072) |
| `xs.LongCount()` | `BigInt(<count terminal>)` |
| `l.ToString("N0")`, `$"{l:X}"`, `$"{l,8}"` | `formatInt64(l, "N0")`, `formatInt64(l, "X")`, `formatInt64(l, null, 8)` |
| `long.Parse(s)`, `ulong.Parse(s, NumberStyles.HexNumber)` | `parseInt64(s)`, `parseUInt64(s, 515)` (the folded `NumberStyles` flags) |
| `long.TryParse(s, out var x)` | `const [ok, x] = tryParseInt64(s)` |
| `Convert.ToInt64(d)`, `Convert.ToInt64(s)`, `Convert.ToInt64(s, 16)` | `convertDoubleToInt64(d)`, `convertStringToInt64(s)`, `convertStringToInt64(s, 16)` |
| `Convert.ToInt32(l)` | `Number(convertNarrow(l, "Int32"))` |
| `l.CompareTo(m)`, `l.Equals(m)`, `l.GetHashCode()` | `compareInt64(l, m)`, `l === m`, `valueHashCode(l)` |
| `n.CompareTo(m)`, `n.Equals(m)`, `nint.Parse(s)`, `nint.TryParse(s, out var x)`, `nint.Abs(n)`, `nuint.Max(u, v)` (`nint` / `nuint`, FR-005, #560) | `compareInt64(n, m)`, `(n === m)`, `parseInt64(s)`, `const [ok, x] = tryParseInt64(s)`, `absInt64(n)`, `maxUInt64(u, v)`: the `long` / `ulong` templates |
| `ids.Sum()`, `ids.Average()`, `ids.Max()` | `linq(ids, sumInt64())`, `linq(ids, averageInt64())`, `linq(ids, maxInt64Of())` |
| `items.Sum(x => x.Size)` (`long Size`) | `linq(items, sumInt64((x) => x.size))` |
| `ts.Ticks`, `TimeSpan.FromTicks(l)` | `durationTicks(ts)`, `durationFromTicks(l)` |
| `dt.Ticks`, `new DateTime(l)` | `plainDateTimeTicks(dt)`, `plainDateTimeFromTicks(l)` |

The LINQ terminals keep LINQ's own names in the `system/linq` module; the `…Of` suffix in `maxInt64Of` /
`minInt64Of` keeps them distinct from the scalar `maxInt64` / `minInt64` of `system/int64` (the exact names
are fixed in contracts/runtime-int64.md).

## Interop (FR-058–FR-060)

| C# | TypeScript | Diagnostic |
|---|---|---|
| `enum Big : long { A = (1L << 53) + 1 }` | `A: 9007199254740993n` | — (`MS0064` withdrawn, #701) |
| `[Import("lib")] static extern long Count();` | `count(): bigint` declared by import | `MS0065` |
| `[PlainObject] record Dto(long Id); new Dto(i)` | `{ id: BigInt(i) }` | — |
