---
name: params-collection-call-site-gaps
description: Call-site-built params (C# 13 collections, spans since #730) miss the collection-initializer Add path and the named expanded form of a non-overloaded call; syntax-built member redirects drop named-arg order
metadata:
  type: project
---

Verified by CLI probe on 2026-12-18 (#730 review, commit a4cc7017):
- `ConstructParamsCollection` (positional path) bails on any named argument, trusting `BoundArgumentsOf` — but the bound path only runs for overloaded targets (`ExtractBoundCall`). So `Sum2(first: 1, rest: 5)` on a non-overloaded `params Span<int>`/`params List<int>` emits `sum2(1, 5)` (bare element).
- Collection-initializer `Add` (`ObjectInitializers.AddArgumentsOf`) never calls `BuildsParamsAtCallSite`: `new Bag { 1, {2,3}, arr }` emits `add(1)`, `add(2, 3)`, `add(...arr)` against `add(xs: readonly number[])`.
- `WithOmittedParamsCollection` is gated on `!KeepsNativeCollections`, not `BuildsParamsAtCallSite`, so Dart drops the omitted span (`sum2(1)`).
- Extractor redirects that rebuild a call from `ArgumentList` syntax (`StringMemberCall` in SpanMembers.cs) pass named args in written order: `s.AsSpan(length: 1, start: 2)` → `stringSubstring(s, 1, 2)` (silent).

Fixed in the same PR (#730): `BuildParamsValue` takes the elements from the bound `ParamCollection` argument (named included), `AddArgumentsOf` builds the value, `WithOmittedParamsCollection` is gated on `BuildsParamsAtCallSite`, and `StringMemberCall` (now in CharSpanAsString.cs) orders arguments by the source parameter ordinal. The probes below remain the checklist for any new call-site-built kind.

**Why:** params lowering is keyed on separate syntax paths; each new "call site builds the value" kind must be wired into every one.

**How to apply:** when reviewing params / argument-rewrite changes, probe: named expanded single element (non-overloaded), named out-of-order args, collection-initializer Add, omitted params with named args on Dart. See [[synthesized-calls-bypass-rewriters]], [[target-specific-lowering-placement]].
