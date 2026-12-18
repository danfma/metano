---
name: implicit-conversion-blind-spots
description: Conversions hooked on SemanticModel.GetConversion(expr) miss `??` and foreach element conversions; tuple literals can double-apply them
metadata:
  type: project
---

Any extractor lowering that hooks implicit user-defined conversions through `_semantic.GetConversion(expression)` (e.g. `WithImplicitUserConversion`, `WithTemporalConversion`) misses conversions Roslyn attaches to the parent operation instead of the operand:
- `a ?? b` with `a: DateTime?`, `b: DateTimeOffset` -> conversion lives on `ICoalesceOperation.ValueConversion`.
- `foreach (DateTimeOffset o in List<DateTime>)` -> `ForEachStatementInfo.ElementConversion`.

Also: tuple-literal `==` operands go through `ExtractWithoutTupleConversion`, which still applies the operand's own conversion, so an element-level conversion must use the converted type or it applies twice. And `IrExpressionTreeExtractor` keeps operators as raw tokens that `evaluateExprTree` applies as JavaScript's.

Opposite failure: `GetConversion` reports the same conversion on a parenthesized / `checked` / `!` expression AND on its operand, so a hook without the `ParenthesizedExpressionSyntax or CheckedExpressionSyntax or SuppressNullableWarning` guard (which `WithImplicitUserConversion` has) applies it twice: `(a) == dto` -> `op_Implicit(op_Implicit(a))` plus two diagnostics (#867 v2 probe, 2026-12-18).

**Why:** these positions are not the converted expression's own conversion in Roslyn's model; all of them were silent in the first version of #867 and were fixed there.

**How to apply:** when reviewing a conversion or operator lowering, probe parenthesized operands, `??`, `??=`, foreach with explicit iteration type, deconstruction, tuple literals vs tuple variables, and `[Queryable]` trees. See [[synthesized-calls-bypass-rewriters]].
