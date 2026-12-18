# ADR-0030 — `lock` statements erase in the shared core

**Status:** Accepted — implemented by #783 (baseline FR-122)
**Date:** 2026-12-17

## Context

A C# `lock` used to drop its body; it now has to lower for both targets. Code generated for
TypeScript and Dart runs on a single thread (a JavaScript realm, a Dart isolate), and C# rejects
`await` inside a `lock` body, so no other code can interleave with it. What remains observable is
the gate expression being evaluated and a `null` gate throwing before the body runs.

The shared IR (ADR-0013) is meant to carry what the C# source means, leaving lowering to each
target. A `lock` could therefore reach the targets as a node holding gate and body, or be reduced
by the extractor to what is left of it on a single thread.

A gate may also be declared as `System.Threading.Lock` (.NET 9), which neither JavaScript nor
Dart has.

## Decision

The core extractor reduces a `lock` to an `IrLockGateCheckStatement` (the gate and the CLR type name
of the exception a `null` gate throws, constructed without arguments because .NET names no
parameter) followed by the body as a block, and reports the `MS0077`
note once. It reports the members of `System.Threading.Lock` (`Enter`, `TryEnter`, `Exit`,
`EnterScope`, `IsHeldByCurrentThread`) as unsupported.

The type itself keeps its identity on TypeScript: it maps to an empty `Lock` class of
`metano-runtime` (`[ExportFromBcl]`), because C# code can observe it through type tests, overload
resolution and `GetType()`. The Dart target has no runtime library, so the core maps it to
`object` there.

A target only renders the gate check: TypeScript throws the named exception, Dart calls
`ArgumentError.checkNotNull`.

## Consequences

- (+) Both targets get the same semantics, diagnostic and unsupported members from one place; the
  body is an ordinary block for every IR walker.
- (+) Adding a target costs one statement case.
- (−) On Dart a type test against `System.Threading.Lock` matches any object, until the target
  has a runtime library.
- (−) A future target with shared-memory threads cannot recover the `lock` from the IR. It would
  need an IR node that holds gate and body, and this decision superseded.

## Alternatives considered

- **`IrLockStatement(Gate, Body)` lowered by each target**: keeps the source shape, but every
  target and IR walker would repeat the same erasure, and no current or planned target takes a
  lock.
- **Lowering `System.Threading.Lock` to `object` on every target**: `value is Lock` would then
  match any object, and two overloads differing by it would share one runtime test.
- **Keeping `lock` unsupported**: forces users to remove locks from code that is shared with a
  multi-threaded .NET host.

## References

- `src/Metano.Compiler/Extraction/IrStatementExtractor.Locks.cs`
- `src/Metano.Compiler/Extraction/ThreadingLockType.cs`
- `src/Metano/Runtime/Locks.cs`, `targets/js/metano-runtime/src/system/threading-lock.ts`
- `src/Metano.Compiler/IR/IrStatement.cs` (`IrLockGateCheckStatement`)
- ADR-0013 (shared IR)
- Issue #783
