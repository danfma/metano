# Architecture Overview

This document explains how Metano is organized internally — the compilation
pipeline, the core projects, the extension points, and where to find things
when you want to contribute.

## High-level pipeline

```mermaid
flowchart LR
    A[C# source files<br/>+ Transpile attributes] --> B[Roslyn compilation<br/>MSBuildWorkspace]
    B --> C[IR extractors<br/>target-agnostic]
    C --> D[Shared IR<br/>types + bodies + requirements]
    D --> E[Target bridges<br/>TypeScript / Dart]
    E --> F[Target AST]
    F --> G[Target printer]
    G --> H[.ts / .dart files<br/>+ package manifests]
```

**Each step:**

1. **Load** — `MSBuildWorkspace` opens the `.csproj`, runs source generators,
   produces a Roslyn `Compilation`.
2. **Discover** — The active `ITranspilerTarget` walks the compilation for
   types marked with `[Transpile]` (or all public types if
   `[assembly: TranspileAssembly]` is set) and groups them by output file.
3. **Extract to IR** — Extractors in `Metano.Compiler/Extraction/` convert
   Roslyn symbols and syntax into the **shared intermediate representation**
   (`Metano.Compiler/IR/`). This layer owns every semantic decision — record
   detection, nullable handling, overload folding, BCL mapping origins,
   runtime helper requirements — and never mentions a specific target.
4. **Bridge to target AST** — Each target project (`Metano.Compiler.TypeScript`,
   `Metano.Compiler.Dart`) consumes the IR through its `Bridge/` namespace,
   producing the target-specific AST: TS records (`TsClass`, `TsFunction`, …)
   or Dart records (`DartClass`, `DartFunction`, …).
5. **Print** — The target printer turns its AST into formatted source text.
6. **Emit manifests + imports** — The TypeScript target updates
   `package.json`, runtime-helper imports derived from `IrRuntimeRequirement`s,
   and cross-package import resolution via `IrTypeOrigin`. The Dart target
   emits Dart source today; package manifest integration is still evolving.

## Solution layout

```
src/
├── Metano/                            ← Attributes + BCL runtime mappings
│   ├── Annotations/                   ← [Transpile], [Name], [StringEnum], etc.
│   └── Runtime/                       ← Declarative [MapMethod]/[MapProperty]
├── Metano.Compiler/                   ← Target-agnostic core
│   ├── IR/                            ← Shared IR records: types, members,
│   │                                    expressions, statements, type refs
│   ├── Extraction/                    ← Roslyn → IR (class, method, expression,
│   │                                    statement, attribute extractors)
│   ├── Analysis/                      ← Walks over already-extracted IR /
│   │                                    Roslyn symbols (runtime requirements,
│   │                                    equality classifier, type dependency
│   │                                    graph — the last still reads Roslyn
│   │                                    today; see ADR-0018 follow-up)
│   ├── Mappings/                      ← Declarative BCL mappings (registry +
│   │                                    per-entry record consumed by every
│   │                                    target's BCL mapper)
│   ├── Frontend/Roslyn/               ← IR records that still carry Roslyn
│   │                                    symbols — kept under a dedicated
│   │                                    folder so the migration debt is
│   │                                    visible at the path level
│   ├── ITranspilerTarget.cs
│   ├── TranspilerHost.cs
│   ├── SymbolHelper.cs
│   ├── RoslynTypeQueries.cs           ← Shared `IsDictionaryLike()` etc. helpers
│   └── Diagnostics/                   ← MS0001–MS0024
├── Metano.Compiler.TypeScript/        ← TypeScript target
│   ├── Bridge/                        ← IR → TS AST (class emitter, enum,
│   │                                    interface, module, record synthesis,
│   │                                    overload / ctor dispatcher, BCL mapper)
│   ├── Transformation/                ← Discovery + per-file grouping + CLI glue
│   ├── TypeScript/                    ← TS AST (~65 records) + Printer
│   ├── TypeScriptTarget.cs            ← Implements ITranspilerTarget
│   ├── Commands.cs                    ← `metano-typescript` CLI
│   └── PackageJsonWriter.cs
├── Metano.Compiler.Dart/              ← Dart/Flutter target
│   ├── Bridge/                        ← IR → Dart AST (class, enum, interface,
│   │                                    module, type mapper, naming policy)
│   ├── Transformation/                ← Discovery + file grouping
│   ├── Dart/                          ← Dart AST + Printer + IrBodyPrinter
│   ├── DartTarget.cs                  ← Implements ITranspilerTarget
│   └── Commands.cs                    ← `metano-dart` CLI
├── Metano.Build.Targets/              ← MSBuild .targets sources (shared + per target)
└── Metano.Build.TypeScript/           ← packs the TypeScript MSBuild package
```

## The five-project split

Metano is split into five `.NET` assemblies with strict dependencies:

### `Metano` (assembly / NuGet: `Metano`)

The **attributes** (`[Transpile]`, `[Name]`, `[StringEnum]`, `[EmitPackage]`,
`[PlainObject]`, `[Branded]`, `[InlineWrapper]`, `[ObjectArgs]`, `[Ignore]`,
`[NoContainer]`, `[Inline]`, `[This]`, `[ModuleEntryPoint]`,
`[ExportVarFromBody]`, `[GenerateGuard]`, …), TypeScript-specific annotations
under `Metano.Annotations.TypeScript`, and the **declarative BCL runtime
mappings** (`[MapMethod]`, `[MapProperty]` assembly-level attributes that
define how `List<T>.Add` → `push`, etc.).

This is the **only** assembly your user code depends on — everything else is
build-time tooling.

- Targets: `net10.0` and `net11.0` (.NET 8 and 9 are out of support)
- No dependencies beyond the .NET BCL
- Shipped as NuGet package `Metano`

### `Metano.Compiler` (assembly / NuGet: `Metano.Compiler`)

**Target-agnostic** transpiler core. Contains the shared IR, the Roslyn →
IR extractors, the transpiler host, and the diagnostic system. Every target
depends on this project and nothing else for the semantic lowering layer.

Key contents:

- `IR/` — module, type declarations, members, expressions, statements, type
  references, runtime requirements (pure data records, no behavior, no
  Roslyn symbols)
- `Extraction/` — `IrClassExtractor`, `IrMethodExtractor`, `IrConstructorExtractor`,
  `IrPropertyExtractor`, `IrExpressionExtractor`, `IrStatementExtractor`,
  `IrTypeRefMapper`, `IrAttributeExtractor` (Roslyn → IR)
- `Analysis/` — `IrRuntimeRequirementScanner` (pure IR walker),
  `IrEqualityClassifier` (pure IR walker), `IrTypeDependencyGraph`
  (still walks Roslyn symbols via `IrCompilation.TranspilableTypeEntries`;
  switches to pure IR once body-level extraction populates
  `IrCompilation.Modules` per ADR-0018's follow-up). All three feed the
  cache and the per-target bridges.
- `Mappings/` — `DeclarativeMappingRegistry` + `DeclarativeMappingEntry`
  (target-agnostic schema for `[MapMethod]` / `[MapProperty]`; carries
  `JsName`/`JsTemplate`/`DartName`/`DartTemplate` slots so a future Kotlin
  target adds `KotlinName` to the same record)
- `Frontend/Roslyn/` — `IrTranspilableTypeEntry`, `IrEntryPointInfo` (IR
  records that still carry `INamedTypeSymbol` / `IMethodSymbol`; the folder
  name marks the migration debt explicitly so contributors stop reaching
  for them once per-type IR is fully extracted)
- `ITranspilerTarget` — the interface every language target implements
- `TranspilerHost` — orchestrates load → compile → target.Transform → write
- `SymbolHelper`, `RoslynTypeQueries` — Roslyn helpers shared across targets
- `CSharpSourceFrontend` — owns Roslyn workspace load + the populated
  `IrCompilation.TranspilableTypeEntries` list of types each target should
  emit (target's own `Discover*` step now consumes that list)
- `MetanoDiagnostic` — diagnostic system with codes `MS0001`–`MS0024`

Adding a Kotlin or Swift target means a new project that implements
`ITranspilerTarget` and depends on `Metano.Compiler` — no changes to the core.

- Targets: `net10.0` and `net11.0`
- Depends on: `Metano`, `Microsoft.CodeAnalysis.CSharp.Workspaces`,
  `Microsoft.CodeAnalysis.Workspaces.MSBuild`
- Shipped as NuGet package `Metano.Compiler`

### `Metano.Compiler.TypeScript` (assembly / NuGet: `Metano.Compiler.TypeScript`)

The **TypeScript target**. Implements `ITranspilerTarget`, holds the TS AST
(~65 record types), the Printer, the IR → TS bridges, and the CLI
(`metano-typescript`, built with ConsoleAppFramework).

- Targets: `net10.0` and `net11.0`, `OutputType=Exe`, `PackAsTool=true`, `RollForward=Major`
- Depends on: `Metano.Compiler`
- Shipped as NuGet package `Metano.Compiler.TypeScript` (installable as a
  dotnet tool: `dotnet tool install -g Metano.Compiler.TypeScript`)

### `Metano.Compiler.Dart` (assembly / NuGet: `Metano.Compiler.Dart`)

The **Dart / Flutter target**. Same shape as the TypeScript target: its own
Dart AST, printer, IR → Dart bridges, and `metano-dart` CLI. Shares zero
semantic lowering with the TypeScript target — both consume the IR and map
it to idiomatic code for their language.

- Target: `net10.0`, `OutputType=Exe`, `PackAsTool=true`
- Depends on: `Metano.Compiler`
- Not published yet: it is not in `Metano-packages.slnx` (#28)

### `Metano.Build.TypeScript` (NuGet: `Metano.Build.TypeScript`)

A tiny MSBuild integration package, one per language target (ADR-0029; it
replaces the 2.x `Metano.Build`). Contains no code — just
`Metano.Build.TypeScript.targets` (setting resolution, CLI flags, tool command)
and the shared `Metano.Build.Common.targets` (incremental check helpers,
toolchain key, assets, worker, post-build), both from `src/Metano.Build.Targets/`. It
hooks into the consumer's `dotnet build` and invokes `metano-typescript`.

- Target: `netstandard2.0` (for maximum NuGet compatibility)
- No dependencies; the `metano-typescript` tool is installed separately
- Shipped as NuGet package `Metano.Build.TypeScript`
- No Dart build package yet (#28)

## The shared IR

`src/Metano.Compiler/IR/` is the heart of the architecture. It captures
C# semantics in target-agnostic records — **no naming policy, no emit flags,
no target-specific paths** — so every backend can consume the same lowering.

Highlights:

- **Modules and types.** `IrModule`, `IrClassDeclaration`, `IrInterfaceDeclaration`,
  `IrEnumDeclaration` with semantic annotations (`IrTypeSemantics`,
  `IrNamedTypeSemantics`, `IrMethodSemantics`, `IrPropertySemantics`).
- **Members.** `IrFieldDeclaration`, `IrPropertyDeclaration`, `IrMethodDeclaration`
  (overloads folded onto a primary via the `Overloads` slot),
  `IrEventDeclaration`, `IrConstructorDeclaration` (with
  `IrConstructorParameter.Promotion` for record-style promotion and the
  declared `Visibility` each backend maps to its constructor access).
- **Type references.** `IrPrimitiveTypeRef` (semantic names like `Guid` —
  never `UUID`), `IrNamedTypeRef` (with optional `IrTypeOrigin` for
  cross-package resolution and `IrNamedTypeSemantics` with the type's kind,
  string-enum values, inline-wrapper primitive, transpilable flag),
  `IrNullableTypeRef`, `IrArrayTypeRef`, `IrMapTypeRef`, `IrSetTypeRef`,
  `IrTupleTypeRef`, `IrFunctionTypeRef`, `IrPromiseTypeRef`,
  `IrGeneratorTypeRef`, `IrIterableTypeRef`, `IrKeyValuePairTypeRef`,
  `IrGroupingTypeRef`, `IrTypeParameterRef`, `IrUnknownTypeRef`.
- **Bodies.** `IrExpression` (literals, identifiers, member / element access,
  invocation, new, binary / unary, conditional, lambda, string
  interpolation, await / throw / cast, is-pattern, switch-expression, list /
  positional / relational / logical / property patterns) + `IrStatement`
  (block, return, local decl, if, switch, throw, foreach, while, do-while,
  try / catch / finally, break, continue, yield-break).
- **Cross-cutting facts.** `IrRuntimeRequirement` (`{helper → category}` —
  e.g., `("HashCode", Hashing)`, `("Temporal", Temporal)`) scanned from any
  declaration. Each backend maps these to concrete imports.
- **Diagnostics.** `IrUnsupportedExpression` / `IrUnsupportedStatement`
  surface shapes the extractor hasn't modeled yet; backends report them as
  `MS0001` warnings instead of silently dropping output.

The **anti-target-shaped checklist** is applied at every IR addition:
semantic names (not target names), no import paths, no naming policy, no
emit flags, semantic annotations (not syntax). Phase 7 (the Dart target)
has been the primary forcing function — every time the IR had a TS bias,
the Dart bridge surfaced it.

## TypeScript target internals

`src/Metano.Compiler.TypeScript/` is split between:

- **`Bridge/`** — IR → TS AST helpers. No Roslyn symbols reach this layer
  (other than a handful of orchestration-only discovery paths).
- **`Transformation/`** — `TypeTransformer` (top-level orchestrator),
  `JsonSerializerContextTransformer` (scoped target-specific), per-file
  grouping, external-import registration, cross-package type discovery.
- **`TypeScript/`** — the TS AST records and the Printer.

### Bridges

Each shape has a dedicated IR → TS lowering, named consistently:

- **`IrToTsClassEmitter`** — the class / record / struct orchestrator. Walks
  `IrClassDeclaration.Members`, defers operators and methods so layout
  matches the canonical "operators before methods" ordering, and forwards
  each shape to the appropriate bridge helper.
- **`IrToTsClassBridge`** — member / constructor / operator / overload
  dispatcher helpers: `BuildField`, `BuildProperty`, `BuildMethod`,
  `BuildEvent`, `BuildOperator`, `BuildOperatorDispatcher`,
  `BuildSimpleConstructor`, `BuildPromotedCtorParams`, `BuildCapturedCtorParams`.
- **`IrToTsEnumBridge`** — numeric + `[StringEnum]` enums.
- **`IrToTsInterfaceBridge`** — C# `interface` → TS `interface`.
- **`IrToTsPlainObjectBridge`** — `[PlainObject]` records → TS interface
  without a class wrapper.
- **`IrToTsBrandedBridge`** — `[Branded]` structs → branded primitive types.
- **`BclExceptionClasses`** — the one answer to "which JavaScript class does
  this BCL exception lower to" (spec 011 FR-014, #651), fed by the
  `[ExportFromBcl]` entries in scope (`Metano/Runtime/Exceptions.cs` maps the
  `metano-runtime` exception hierarchy, one module per class) and keyed by
  `BclExportReader.ExportKey`, which `IrNamedTypeSemantics.ClrTypeName` and
  `IrExceptionConstruction.ExceptionTypeName` carry. The type mapper (type
  position), `extends`, construction, the `is` / `as` / pattern / `catch`
  tests and the overload-dispatcher checks read it (`TestedClassOf` gives
  `Error` for `System.Exception` itself outside a catch chain); so does the
  core, through the `IrExtractionContext.HasExceptionRuntimeClass` port, to
  report an exception without a class (`MS0001` at a construction, `MS0045`
  at an `is` / `as` / pattern / `catch` clause, `ExceptionRuntimeClassReporter`).
  It also holds the constructor roles of the runtime classes, checked against
  the runtime sources by `RuntimeExceptionConstructorTests`. Lowering an
  exception outside a transform is an internal error.
- **`IrToTsExceptionConstructionBridge`** — lowers a BCL exception
  construction (`new ArgumentException(...)`, or a user exception's base /
  `: this(...)`-chained call) to its runtime class, passing the arguments by
  the constructor-parameter roles of `IrExceptionConstruction` in the runtime
  constructor's order; the runtime class composes the message as .NET does.
  One `MessagePlan` per construction decides when the bridge composes it
  instead: a user exception's base call into `System.Exception` (whose default
  message names the user class), an unmapped exception (whose `new` emits
  `namedException(namespace, name, message, inner)`), and a role the mapped
  class does not take, folded in as .NET's text. Side-effecting arguments are
  evaluated once in source order: the extractor let-binds them for `new` (the
  shared evaluate-once machinery), a base call declares `const` temporaries
  before `super`. It emits no declaration: user exceptions go through
  `IrToTsClassEmitter`, extend the runtime class and declare their .NET
  identity (`IrToTsExceptionIdentityBridge`: `name` and the runtime's `$typeName` /
  `$typeNamespace` hooks).
  Known limitations: the `System.Exception` default message names the class
  that makes the call (formatted like .NET's `Type.ToString()`), not the
  runtime most-derived class; `AggregateException` inner-exception lists are
  not mapped.
- **`IrToTsCatchChainBridge`** — the catch clauses of a `try` (spec 011
  FR-015, partial; #628). JS has one untyped `catch`, so the clauses lower to
  a single `catch (e$)` holding an `if` / `else if` chain in source order:
  each arm joins the clause's type test (the `is` test of its type:
  `instanceof` the class of a transpiled exception or the runtime class of a
  BCL one; none for a general `catch` or `catch (Exception)`) with its `when`
  filter, and declares the clause's variable (`const e = e$;`) when its body
  reads it. The first clause that takes every value ends the chain; otherwise
  it ends in `else { throw e$; }`. `throw;` rethrows `e$`. A lone clause that
  takes every exception keeps the plain `catch (e) { … }` (unless it names `Exception` and reads its
  variable). A chain whose arms observe the caught value starts with
  `const e0 = toException(e$);` and the arms test, filter (`tryFilter`) and bind `e0`. Extraction reports
  (`UnsupportedCatchClauseReporter`) `MS0045` for a clause on an exception
  without a runtime class, and `MS0001` for a clause on a type parameter, for
  a filter that declares a variable or passes an `out` argument, and on Dart,
  which keeps its native `on T catch` clauses, for every filter. Known
  deviation: a filter runs after the `finally` blocks between the throw and
  the clause (.NET runs it before them).
- **`IrToTsModuleBridge`** — `[NoContainer]` / legacy
  `[ExportedAsModule]` static classes + top-level statements → flat top-level
  functions.
- **`IrToTsRecordSynthesisBridge`** — synthesizes `equals` / `hashCode` /
  `with` for records that aren't `[PlainObject]`.
- **`IrToTsConstructorDispatcherBridge`** / **`IrToTsOverloadDispatcherBridge`** —
  multi-arity dispatchers with runtime type guards via `IrTypeCheckBuilder`.
  Method fast paths are addressable members named on their root declaration
  (spec 013 FR-025): the core's `MethodOverloadGroups` anchors an override or an
  interface implementation on its root, and the TypeScript claim pass
  (`TsOverloadClaimPass`, `TsInterfaceFastPaths`) resolves the root's emitted
  name; an override emits `override` fast paths and inherits the dispatcher, a
  type adding overloads overrides it and forwards the rest to `super`
  (`IrMethodGroup`). A root name of an interface the class implements more than
  once is a runtime dispatcher (`IrToTsConstructedRootDispatcherBridge`, `MS0069`).
- **`ConstructorAccessPolicy`** — the constructor's `private` / `protected`
  modifier (FR-049): the most permissive one when overloads mix accessibility
  (`MS0060`), public when code outside the class body constructs the type — a
  JSON `TypeSpec` or a `new` in a nested type (`MS0061`) — and `protected`
  instead of `private` when an emitted class extends it. The factory of a
  non-public constructor overload that code outside the class body calls is
  emitted public as well (`MS0061`, spec 013 FR-011). It reads the type's IR;
  the cross-file facts (declared constructors, outside constructions, outside
  factory calls, extended classes) come from `ConstructorAccessFacts`, which also
  feeds the per-group cache key. `TsConstructorModifier` holds the IR visibility → modifier mapping
  both share.
- **`IrToTsBclMapper`** — consumes the `DeclarativeMappingRegistry` (built
  from `[MapMethod]` / `[MapProperty]` assembly attributes) and renders
  lowered call / member-access expressions.
- **`IrToTsTypeMapper`** — IR type ref → TS type, with an optional
  `IrToTsTypeOverrides` hook for `[ExportFromBcl]` mappings (decimal →
  Decimal from `metano-runtime/system/decimal`, etc.).
- **`IrRuntimeRequirementToTsImport`** — `{helper → category}` facts → one
  `TsImport` per module (metano-runtime, @js-temporal/polyfill, …).
- **`IrToTsNamingPolicy`** — TS-specific naming: camelCase, reserved-word
  escaping, `[Name(TypeScript, …)]` resolution.
- **`IrToTsDelegateBridge`** / **`IrToTsObjectArgsBridge`** — delegate
  signatures, JS-style `this` receivers, and object-argument lowering for
  UI-style APIs.

### `TypeScriptTransformContext`

`Transformation/TypeScriptTransformContext.cs` carries the per-compilation
mutable state every bridge and builder consumes — the cross-assembly type
map, the external import map, the BCL export map, the declarative mapping
registry, and lazily-initialized `BclOverrides` / `OriginResolver`
properties so a single `BclExportTypeOverrides` and a single
`IrTypeOriginResolver` instance serve the whole compilation.

## Dart target internals

`src/Metano.Compiler.Dart/` mirrors the TypeScript target's shape:

- **`Bridge/`** — `IrToDartClassBridge`, `IrToDartEnumBridge`,
  `IrToDartInterfaceBridge`, `IrToDartModuleBridge`, `IrToDartDelegateBridge`,
  `IrToDartBclMapper`, `IrRuntimeRequirementToDartImport`,
  `IrToDartTypeMapper`, `IrToDartNamingPolicy`. Overloads (spec 013 FR-022):
  `DartOverloadClaimsRegistry` caches one claim result per type — a class's
  from `DartClassClaimPass` (one table per class: user members, named
  constructors, fast paths, inherited members; `MS0067` / `MS0068`), an
  interface's or a containerless module's from `DartFlatClaimPass` — and
  `DartIrRewriter` resolves every bound call site (`IrNewExpression.Overload`,
  `IrCallExpression.Overload`, `IrMemberAccess.Overload`) through it.
  `DartTypeShapes` answers the core's `EmitsConstructorSelectors` port with the
  types that get named constructors and leaves the opt-in
  `EmitsOperatorFastPaths` unset, so an overloaded operator keeps its source
  operator. A construction through a named constructor is the Dart-only
  expression `DartNamedConstruction` (`Box<Object>.fromValue(5)`). Bound
  arguments are passed in parameter order; Dart leaves the opt-in
  `KeepsArgumentEvaluationOrder` unset, so the core reports `MS0001` at a
  reordered call with two or more order-sensitive evaluations (#591).
- **`Transformation/`** — `DartTransformer` orchestrates discovery and
  file grouping; skips types flagged with `[Ignore(TargetLanguage.Dart)]`.
- **`Dart/`** — Dart AST records and `IrBodyPrinter`, which renders IR
  expression / statement trees directly as Dart source (native switch-
  pattern arms, object patterns, `==` / `hashCode` / `copyWith` record
  synthesis via `Object.hash`).

The covered IR subset matches the TypeScript side for many types, members,
constructors, and core expression / statement shapes. Gaps, especially around
package manifest integration and some TypeScript-specific attribute families,
are tracked as follow-ups.

## The TS AST

`src/Metano.Compiler.TypeScript/TypeScript/AST/` contains ~65 record types
that model the TypeScript output:

- **Top level**: `TsSourceFile`, `TsClass`, `TsInterface`, `TsEnum`,
  `TsConstObject`, `TsFunction`, `TsTypeAlias`, `TsImport`, `TsReExport`,
  `TsNamespaceDeclaration`, `TsTopLevelStatement`, `TsModuleExport`,
  `TsExportImportAlias`.
- **Class members**: `TsFieldMember`, `TsGetterMember`, `TsSetterMember`,
  `TsMethodMember`, `TsConstructor`.
- **Expressions**: `TsIdentifier`, `TsCallExpression`, `TsNewExpression`,
  `TsPropertyAccess`, `TsElementAccess`, `TsBinaryExpression`,
  `TsUnaryExpression`, `TsConditionalExpression`, `TsArrowFunction`,
  `TsObjectLiteral`, `TsArrayLiteral`, `TsStringLiteral`, `TsLiteral`,
  `TsTemplateLiteral`, `TsCastExpression`, `TsTypeReference`,
  `TsTemplate` (for `[Emit]` expansion).
- **Statements**: `TsReturnStatement`, `TsIfStatement`, `TsSwitchStatement`,
  `TsExpressionStatement`, `TsVariableDeclaration`, `TsThrowStatement`,
  `TsYieldStatement`, `TsRawStatement` (escape hatch for loop / try
  lowerings printed verbatim with preserved indentation).
- **Types**: `TsNamedType`, `TsStringType`, `TsNumberType`,
  `TsBooleanType`, `TsArrayType`, `TsUnionType`, `TsTupleType`,
  `TsPromiseType`, `TsVoidType`, `TsAnyType`, `TsBigIntType`,
  `TsStringLiteralType`.

### `TsTypeOrigin` — cross-package imports

`TsNamedType` carries an optional `TsTypeOrigin(PackageName, SubPath, IsDefault)`.
`IrTypeOriginResolver` stamps the origin on every `IrNamedTypeRef` that
resolves to a referenced assembly with `[EmitPackage]`; the TS bridge
propagates it onto `TsNamedType` and `ImportCollector` emits the
cross-package import directly without string-based name resolution.

## The Printer

`src/Metano.Compiler.TypeScript/TypeScript/Printer.cs` — takes a
`TsSourceFile` and produces formatted TypeScript source. Uses an
`IndentedStringBuilder` internally, groups class members in idiomatic order
(fields → constructor → getters/setters → methods), and handles every AST
node type via a switch. Multi-line `TsRawStatement`s are re-indented line
by line so loop / try / catch lowerings keep the active indentation.

## Cyclic reference detection

`CyclicReferenceDetector` runs after all source files are produced. It
builds a directed graph of `importer → imported` edges using the generated
`TsImport` statements, then runs an iterative DFS with a
`currentlyVisiting` stack to detect back-edges. Each distinct cycle is
reported once as an `MS0005` warning.

Edges come from the structured `TsLocalModule` file keys on each import
(`demo/node`, `demo/shared/index`), not from the rendered specifier text, so
the detector is independent of how `ModuleSpecifierRenderer` spells the path
(relative `.js` since spec 004 Amendment A1). The `MS0005` chain shows those
package-relative file keys.

External imports (`metano-runtime`, `@js-temporal/polyfill`, etc.) are skipped.

## `PackageJsonWriter`

`src/Metano.Compiler.TypeScript/PackageJsonWriter.cs` — generates (or
merges) the `package.json` for the output directory. Reads cross-package
dependencies from `TypeMappingContext.UsedCrossPackages` (populated as
`BclExportTypeOverrides` + `IrTypeOriginResolver` resolve BCL and
cross-package references), preserves user-written fields (name, scripts,
dev deps) on re-runs, and emits `exports` entries aligned with the
generated file layout (plus `imports` entries only with `--import-alias`;
generated code imports its own files by relative `.js` specifiers).

The writer is TypeScript-specific. The `metano-dart` CLI currently writes
source files only.

## Testing

The `Metano.Tests` project uses **TUnit** on Microsoft.Testing.Platform
and runs in ~1.5 s thanks to a process-wide metadata-reference cache
(`TranspileHelper.BaseReferences`). Tests are layered:

1. **Roslyn → IR** — `tests/Metano.Tests/IR/Ir*ExtractionTests.cs` compile
   a C# snippet, run the extractor, and assert on the IR shape. No backend
   dependency.
2. **IR → target AST** — `IrToTsBridgeGoldenTests`, `IrToTsBodyBridgeTests`,
   `IrToTsOverloadDispatcherBridgeTests`, analogous Dart golden tests. Print
   the target output from a hand-built IR (or IR produced by the Roslyn
   path) and compare against expected strings.
3. **End-to-end** — `TranspileHelper.Transpile(csharpSource)` compiles C#
   inline, runs the transformer, and returns `filename → TS content`.
   Cross-package flows use
   `TranspileHelper.TranspileWithLibrary(libSource, consumerSource)`.
4. **Bun suites** — each generated sample under `targets/js/*` has its own
   `bun test` suite (18 + 19 + 51 + …) that validates runtime behavior.

The `Expected/` directory holds golden files for TS output comparison.

## Where to add new features

| Feature type | Where |
|---|---|
| New attribute | `src/Metano/Annotations/` or `src/Metano/Annotations/TypeScript/` + handle it in the relevant extractor or bridge |
| New BCL type mapping (declarative) | `src/Metano/Runtime/` with `[MapMethod]`/`[MapProperty]` |
| New BCL type mapping (extractor rewrite) | `IrExpressionExtractor` (numeric normalization, etc.) |
| New C# construct semantics | Extend the IR (`Metano.Compiler/IR/`) + the matching extractor |
| New TS lowering shape | New bridge in `Metano.Compiler.TypeScript/Bridge/` |
| New TS AST node | New record in `TypeScript/AST/` + handle in `Printer.cs` |
| New Dart lowering shape | New bridge in `Metano.Compiler.Dart/Bridge/` |
| New language target (Kotlin, Swift, …) | New project implementing `ITranspilerTarget` under `src/` |

## See also

- [CLAUDE.md](../CLAUDE.md) — day-to-day contributor guidance
- [spec/](../spec/) — normative product specification (requirements, attributes, diagnostics, feature matrix)
- [Architecture Decision Records](adr/) — the "why" behind major design choices, including the core/target split, handler decomposition, namespace-first imports, and more
- [GitHub issues](https://github.com/danfma/metano/issues) — feature backlog and in-flight work
- [Attribute Reference](attributes.md) — user-facing view of every attribute
