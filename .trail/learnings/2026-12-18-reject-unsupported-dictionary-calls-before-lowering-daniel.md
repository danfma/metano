---
title: Reject unsupported dictionary calls before lowering their arguments
author: Daniel
date: 2026-12-18
branch: danfma/issue-416-ds
id: l-5a65747e
scope: repo
status: active
src: agent
touches:
  - src/Metano.Compiler/Extraction/IrExpressionExtractor.RuntimeDictionaryMembers.cs
  - src/Metano.Compiler/Extraction/IrExpressionExtractor.OutArguments.cs
  - tests/Metano.Tests/ReadOnlyAndFrozenDictionaryTests.cs
---

## Decided
- Reject unmapped read-only and frozen runtime dictionary calls before extracting arguments: argument-only span and out-default warnings otherwise inflate four unsupported members into seven diagnostics.
## In the code
- src/Metano.Compiler/Extraction/IrExpressionExtractor.RuntimeDictionaryMembers.cs runs before out-argument lowering; tests/Metano.Tests/ReadOnlyAndFrozenDictionaryTests.cs pins exactly four MS0001 diagnostics.
