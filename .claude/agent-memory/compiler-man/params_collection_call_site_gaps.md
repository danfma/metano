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

Second round (commit 8fc9597a) found new gaps: `ParamsElementPositionsOf` matches `IOperation.Syntax` to the written `ArgumentSyntax.Expression` by equality, but operation syntax skips parentheses/`checked(...)`, so `S((a), b)` emits `s(a, [b])` (unmatched elements silently stay positional — any syntax-to-operation match must use span containment and fail loudly); `: this(1, 2)` chains (`ExtractChainArguments`, callee: null; `ChainParams` handles only ParamArray) never build the span; `WithOmittedParamsCollection` takes only `InvocationExpressionSyntax`, so `new C(tag: "x")` / `: base(tag: "x")` drop the omitted span; positional `Opt(1)` with an omitted optional before the params slot appends the span into the optional's slot. Also: the commit failed to build after rebasing onto main — always build first.

**Why:** params lowering is keyed on separate syntax paths; each new "call site builds the value" kind must be wired into every one.

**How to apply:** when reviewing params / argument-rewrite changes, probe: named expanded single element (non-overloaded), named out-of-order args, collection-initializer Add, omitted params with named args on Dart, object creation + base/this initializers, parenthesized/checked elements, positional call omitting an optional before params. See [[synthesized-calls-bypass-rewriters]], [[target-specific-lowering-placement]].
