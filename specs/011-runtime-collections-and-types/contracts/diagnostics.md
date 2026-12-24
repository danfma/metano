# Contract: Diagnostics `MS0045`–`MS0058`

**Normative for**: FR-004, FR-014, FR-020, FR-021, FR-024–FR-026, FR-030, FR-031, FR-033, FR-035, FR-036, FR-050. This spec PR reserves the codes in [diagnostic-catalog.md](../../001-project-baseline-evolution/baseline/diagnostic-catalog.md); `MS0032`–`MS0037` belong to spec 009, `MS0038`–`MS0043` to spec 010 and `MS0044` to #334 / PR #355; the next free code after this block is `MS0059`. `MS0057` and `MS0058` were added after the maintainer decisions of 2026-11-02 (OD-22 accepted; OD-23). Symbolic names become constants in `src/Metano.Compiler/Diagnostics/MetaSharpDiagnostic.cs` when implemented. Each reason needs one test asserting code, severity and location; a warning test also asserts that the output is emitted.

| Code | Name | Severity | Location |
|---|---|---|---|
| `MS0045` | `UnanswerableRuntimeTypeTest` | Error (OD-20) | the `is` / `as` / pattern / case label / dispatch parameter / `catch` clause |
| `MS0046` | `ErasedTypeArgumentTest` | Warning | the test |
| `MS0047` | `PlainObjectShapeOverlap` | Warning | the test (once per tested / overlapping pair) |
| `MS0048` | `RuntimeTypeOfPlainObject` | Warning | the `GetType()` call |
| `MS0049` | `UnsupportedReflection` | Error | the member access or `typeof` |
| `MS0050` | `ReifiedParameterOnInteropSurface` | Warning | the member declaration (once) |
| `MS0051` | `TargetSpecificInterop` | Error | the reference |
| `MS0052` | `InvalidInlineCode` | Error | the argument or the hole |
| `MS0053` | `UnsupportedDynamicOperation` | Error | the operation |
| `MS0054` | `UnreifiableTypeParameter` | Error | the runtime question (`is T`, `typeof(T)`, …) |
| `MS0055` | `UncheckedCast` | Warning (OD-21 below) | the cast |
| `MS0056` | `InlineCodeHoleInStringLiteral` | Warning | the hole |
| `MS0057` | `DynamicAccessToRenamedMember` | Warning (OD-22) | the member access on an `AsDynamic()` result |
| `MS0058` | `TypeQuestionOnUnboxedValue` | Warning (OD-23) | the `GetType()` / `is` / `as` / cast / pattern |

## Reasons

**MS0045 — UnanswerableRuntimeTypeTest** (Error). Replaces today's MS0001 warning + placeholder for runtime tests.

1. The tested type is a delegate, a pointer or `void`.
2. The tested type is a non-transpilable class with no runtime class (`[External]` without a constructor, a BCL type outside FR-013 / FR-001 / the temporal set), including a BCL exception outside FR-013's list at a `catch` / `is` / `as` site (FR-014: no widening to `Exception`). *Implemented for the BCL exceptions by #651* (`Extraction/ExceptionRuntimeClassReporter.cs`, through the `IrExtractionContext.HasExceptionRuntimeClass` port; also at a type pattern and a switch arm); the other cases still report MS0001.
3. A `[PlainObject]` for which `TypeGuardBuilder` produces no guard.
4. An interface from a referenced package whose descriptor the package did not emit (OD-6 (b) only).
5. *(Folded from spec 010 `MS0040` by decision W7-2.)* An untestable C# 15 union case: a delegate, an `Iterable<T>` sequence, a non-transpilable class, a structural case with no possible guard, or a type parameter still open at the test site (spec 010 FR-014). Not implemented until the spec 010 union slices land.

Example: `'o is Action<int>' cannot be lowered: delegates have no runtime type test in TypeScript (spec 011 FR-021).`

**MS0046 — ErasedTypeArgumentTest** (Warning). The output is `asArray(v) !== null` (arrays) or the descriptor test with a wildcard for the argument that has none (collections).

1. `is` / `as` / pattern / cast against `T[]` or `JsArray<T>` where `T` is not `object`.
2. `is List<X>` (or another runtime collection, as `as` or a pattern) where `X` is not `object` and has no descriptor (a type parameter that is not reified, a type without a descriptor): that argument is `UnknownType`, so the check degrades to the wildcard for it (D31).

**MS0047 — PlainObjectShapeOverlap** (Warning).

1. Another `[PlainObject]` type assignable to the tested expression's static type covers the tested type (009 FR-019 rule 3 relation). The message names both types, the shared members and that the guard answers structurally.
2. *(Folded from spec 010 `MS0039` by decision W7-2.)* Two cases of a C# 15 union have overlapping erased JS value domains (spec 010 FR-013); the output is emitted and the first matching arm or case wins (FR-040). Reported at the union declaration, or at the first reference of a constructed generic instance. Not implemented until the spec 010 union slices land.

Example: `'o is UserDto' is structural: 'NamedDto' { Name, Age } also satisfies the shape { Name }, so a NamedDto value tests as UserDto.`

**MS0048 — RuntimeTypeOfPlainObject** (Warning).

1. `GetType()` on a receiver whose static type is `object`, `dynamic`, an interface implemented by a `[PlainObject]` type, or an unconstrained type parameter, when at least one `[PlainObject]` type is reachable. The runtime answer for a plain object is `ObjectType`.
2. `GetType()` on a receiver whose static type is a `[PlainObject]` that has derived `[PlainObject]` types (the constant fold of FR-020 does not apply; the runtime answers `ObjectType`).

**MS0049 — UnsupportedReflection** (Error).

1. A `System.Type` member outside the supported surface (Edge Cases): `GetMethod`, `GetProperties`, `GetConstructor`, `MakeGenericType`, `Assembly`, `GUID`, …
2. `Activator.CreateInstance`, `Type.GetType(string)`, `typeof(void)`, an open generic definition (`typeof(List<>)`), a pointer type. (`typeof(dynamic)` is CS1962 in C# and never reaches Metano.)
3. `GetType()` on a `null` literal.

**MS0050 — ReifiedParameterOnInteropSurface** (Warning).

1. A hidden descriptor parameter (or `$typeArgs` on a public generic class constructor) is added to a member reachable by JS callers: a public member of an `[EmitPackage]` library, an `[ExportedAsModule]` function, a `[JsxComponentBuilder]` interface member, or a method converted to a `[JsCallable]` delegate. The message lists the parameter and `UnknownType` as the wildcard argument.

**MS0051 — TargetSpecificInterop** (Error).

1. `Js.Code` (any `Metano.Interop.Js` member) reached by a non-TypeScript emission.
2. `JsArray<T>` referenced (signature or body) by a non-TypeScript emission, including a call to `InteropExtensions.AsJsArray()`, which returns one (FR-056).
3. A `Metano.Interop.Dart` member (reserved) reached by a non-Dart emission.

The containing member or type carrying `[Ignore(<that target>)]` suppresses the reason (the member is not emitted there).

**MS0052 — InvalidInlineCode** (Error).

1. The `code` argument is not a constant string expression or an interpolated string with constant literal parts (an interpolated string nested in a concatenation included), or `Js.Code` is used as a method group instead of being invoked.
2. A hole contains a `ref` / `out` argument, a `dynamic`-bound operation that MS0053 rejects, or an `await`.
3. A hole has an alignment or format clause (`{x,8}`, `{x:F2}`): a hole is code, not formatted text (added by stage 011f).

**MS0053 — UnsupportedDynamicOperation** (Error).

1. A collection initializer or object initializer on a dynamically bound `new` (`new C(d) { P = 1 }`), or a collection initializer element whose `dynamic` value leaves several `Add` candidates. (An element with one `Add` candidate, `new List<int> { d }`, binds to it.)
2. A `ref` / `out` / `in` argument or a named argument on a call (or indexer) whose receiver is `dynamic`, or on a call that reason 5 rejects. (A call with one candidate binds to it, named and `ref` arguments included.)
3. ~~A dynamically bound `await`, `foreach` over a `dynamic` that is not statically known to be iterable, `using` on `dynamic`, or a `dynamic` event accessor.~~ Withdrawn by the 011e spec step (maintainer decision of 2026-11-18): `await d` and `foreach (… in d)` pass through (US6-2), a `dynamic` event accessor is indistinguishable from `d.E += x`, and `using` keeps the statement-level `MS0001` until the `using` statement is lowered.
4. A user-defined operator declared by the statically typed operand of an operator whose other operand is `dynamic` (`money + d`), or an explicit cast `(T)d` or implicit conversion (`T t = d;`) where `T` declares a user-defined conversion (the DLR would bind it at runtime; TS cannot).
5. A call or `new` on a statically typed receiver whose `dynamic` argument leaves several candidates that are not one overload group: exactly the group's overloads for the call's argument count, in a group the target emits with a runtime dispatcher (`Console.WriteLine(d)`, `s.Contains(d)`); the message names the argument cast that binds the call statically (`Console.WriteLine((object)d)`).

**MS0054 — UnreifiableTypeParameter** (Error).

1. A runtime question about `T` (`is T`, `as T`, a `T` pattern, `typeof(T)`, `(T)x`, `new T()`) in a body that cannot carry a hidden parameter: an `[Emit]` / `[Import]` extern, an `[External]` interface member, a `[JsCallable]` delegate body, a `[ModuleEntryPoint]`, an operator, an explicit interface implementation of an `[External]` interface, a `[Queryable]` lambda, or (for 3.0 without a package manifest) a public exported member of an `[EmitPackage]` library whose own body would need a hidden `T$type`.
2. The same question in a member of an override / implementation group where another member of the group is one of the above, or where the group's interface or base member comes from a **referenced package** whose emitted signature has no hidden parameter, or takes hidden parameters but none for the type parameter asked about (the group declares exactly the referenced list).
3. Code that would have to read the descriptor of a class's type parameter while holding none: an instance member of a nested type reading one of a containing type (`typeof(T)`, `o is T`, `(T)x`, `new T()`, `new T[n]`, `o is List<T>`, or passing `T` to a reified method or constructor, in `Outer<T>.Inner`), a member of an `extension<T>(...)` block reading the block's `T`, and a member of a generic `[PlainObject]` reading its `T`. `default(T)` is reported for the same readers where the declaring type carries its type arguments (C# answers the argument's zero value, not `null`), and it is the only one of these reported in a static member of a nested type. The other questions there are not lowered to a descriptor, as before: `typeof(T)`, `o is T`, `new T()` and `new T[n]` emit a throwing expression (MS0001 for `is` and the array), `(T)x` is emitted unchecked (MS0055), `o is List<T>` leaves the argument unchecked (MS0046), and `T` passed to a reified method or constructor is an unsupported descriptor. The error is reported where the target would write the read, at its C# location, one per location: a question that writes no read of `T` is left as it was (`o is Box<T>`, `o is Plain<T>`, `o is IMark<T>`, `(Box<T>)o`, `typeof(Inner)`, `new Cell<IMark<T>>()`), and so is a runtime collection's type argument slot, which takes `UnknownType` (#724).

4. (Warning, once per method) Calls to a non-public generic method (or a non-public static of a generic static class) of another `[EmitPackage]` library that is referenced without its sources: whether its build declared hidden parameters cannot be told, so they pass none. A project reference is read from source and passes them instead.

**MS0055 — UncheckedCast** (Warning; see OD-21).

1. An explicit cast `(T)x` whose target has an erased element (`T[]` / `JsArray<T>` with a non-`object` element) or a runtime collection whose argument cannot be verified; the cast is emitted as `x as unknown as T`.
2. An explicit cast whose target has no descriptor and is not an MS0045 error because the cast does not need a test to compile: a delegate type.
3. `(T)x` where `T` is an open, non-reified type parameter at a site that MS0054 does not reject (an unconstrained `T` in a non-reified body: the cast is a no-op).

Implicit conversions from `dynamic` are **not** a reason (FR-030: they emit nothing and are not diagnosed). The message ends with: `Use x.UnsafeCast<T>() to state that the cast is intentionally unchecked.`

**MS0056 — InlineCodeHoleInStringLiteral** (Warning).

Reported by the TypeScript target, which owns the JS lexical rules (stage 011f).

1. A `Js.Code` hole falls inside a JS string literal of the text (`'…{x}…'`, `"…{x}…"`, `` `…{x}…` `` with no `${`): the hole is spliced as code, not as a quoted value. Tested with a single-quoted, a double-quoted and a template-literal case. The output is emitted.

**MS0057 — DynamicAccessToRenamedMember** (Warning; OD-22, decided).

1. A member access on the result of `x.AsDynamic()` (or on a `dynamic` local initialised from it) names a member that the static type of `x` declares and that is emitted under a different name (`Total` → `total`, or a `[Name]` rename). The verbatim access would read `undefined` at runtime. Suppressed when the C# and emitted names coincide. The message gives the emitted name and suggests the typed access.

**MS0058 — TypeQuestionOnUnboxedValue** (Warning; OD-23).

1. With boxing **disabled** (`[assembly: DisableBoxing]`): `GetType()`, `is`, `as`, a cast, a type pattern or a `switch` on the type whose receiver has the static type `object`, `ValueType`, `Enum` or an interface implemented by an enum or `[InlineWrapper]` type of the compilation, so the value may be a raw enum / wrapper value that carries no type. The runtime answers as for the raw value (`getNumberType` for a numeric enum).
2. With boxing **on**: the same kind of type question whose receiver may hold an enum **without a descriptor** (a BCL enum such as `DayOfWeek`, an `[Import]` / `[NoEmit]` enum, an enum of a non-Metano assembly), which stays raw at its boxing conversion (FR-050); or a `((IComparable)e).GetType()`-style question on a conversion to an interface, which also stays raw. **Detection is local, never data-flow based:** reason 2 fires at the conversion site itself, on each boxing conversion of a descriptor-less enum and each conversion of an enum or `[InlineWrapper]` value to an interface whose result is the direct operand of a type question (or is assigned to a local whose only uses are type questions in the same body). Values that reach `object` through other paths are not tracked. With boxing on and a described enum reached through `object` nothing fires.

**OD-21 — `MS0055` severity** (recorded here because it belongs with the code). (a) Warning; (b) Info; (c) Warning only outside `[EmitPackage]` libraries. **Recommend (a)**: an unchecked cast is a semantic gap the author should acknowledge once by writing `UnsafeCast`, and `TreatWarningsAsErrors` consumers get the strictness they asked for.
