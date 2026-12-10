# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project Overview

Metano is a C# → TypeScript transpiler powered by Roslyn. It reads C# projects, transforms annotated types into a TypeScript AST, and prints formatted .ts files. It includes a lazy LINQ runtime, specialized type checks for overload dispatch, and cross-project import resolution via `[EmitPackage]`.

## Commands

### .NET

```sh
dotnet build                                          # build entire solution
dotnet run --project tests/Metano.Tests/            # run tests (TUnit — use dotnet run, not dotnet test)
dotnet run --project tests/Metano.Tests/ -- \
  --coverage --coverage-output-format cobertura \
  --coverage-output coverage.cobertura.xml \
  --results-directory TestResults                     # run tests with code coverage
dotnet run --project src/Metano.Compiler.TypeScript/ --framework net11.0 -- \
  -p samples/SampleTodo/SampleTodo.csproj \
  -o targets/js/sample-todo/src --clean               # transpile SampleTodo to TypeScript
dotnet run --project src/Metano.Compiler.Dart/ -- \
  -p samples/SampleCounterV1/SampleCounterV1.csproj \
  -o targets/flutter/sample_counter/lib/sample_counter --clean  # transpile SampleCounterV1 to Dart
dotnet csharpier .                                    # format C# code
```

TUnit on .NET 10 requires `dotnet run` instead of `dotnet test`.

### JavaScript/TypeScript (Bun)

```sh
cd targets/js/metano-runtime && bun run build             # TypeScript build (tsgo)
cd targets/js/metano-runtime && bun test                  # run runtime tests
cd targets/js/sample-todo && bun run build                # TS build of generated code
cd targets/js/sample-todo && bun test                     # end-to-end tests (18 tests)
cd targets/js/sample-issue-tracker && bun run build && bun test  # 65 tests
cd targets/js/sample-todo-service && bun run build && bun test   # 19 tests (cross-package + Hono CRUD + JSON serialization)
cd targets/js/sample-counter-v1 && bun run dev            # Vite + SolidJS counter MVP sample
```

Always use **Bun** — never npm, yarn, or pnpm.

## Architecture

```
Metano.slnx
├── src/
│   ├── Metano/                       # Attributes (Metano.Annotations) + BCL mappings (Metano.Runtime)
│   │   ├── Annotations/                 # 21 attribute classes for transpilation control
│   │   └── Runtime/                     # Declarative BCL → JS mappings (Lists, Dictionaries, Math, Temporal, Decimal, etc.)
│   ├── Metano.Compiler/              # Target-agnostic core library
│   │   ├── ITranspilerTarget.cs         # Interface every language target implements
│   │   ├── TranspilerHost.cs            # Orchestrates load → compile → target.Transform → write
│   │   ├── SymbolHelper.cs              # Target-agnostic Roslyn helpers (attribute readers, type checks)
│   │   └── Diagnostics/                 # MetanoDiagnostic + DiagnosticCodes (MS0001–MS0008)
│   ├── Metano.Compiler.TypeScript/   # TypeScript target (depends on the core)
│   │   ├── TypeScriptTarget.cs          # ITranspilerTarget adapter
│   │   ├── Commands.cs                  # CLI (ConsoleAppFramework) — `metano-typescript`
│   │   ├── Bridge/                      # IR → TS AST bridges (enums, interfaces, plain objects)
│   │   ├── PackageJsonWriter.cs         # Auto-generates package.json (imports/exports/dependencies)
│   │   ├── Transformation/              # 39 focused handlers (TypeTransformer, ExpressionTransformer, etc.)
│   │   └── TypeScript/AST + Printer.cs  # ~65 TS AST record types and the printer
│   └── Metano.Compiler.Dart/         # Dart/Flutter target (prototype — shape-only, no bodies yet)
│       ├── DartTarget.cs                # ITranspilerTarget adapter
│       ├── Commands.cs                  # CLI — `metano-dart`
│       ├── Bridge/                      # IR → Dart AST (enum, interface, class)
│       ├── Transformation/              # Dart transformer orchestrator
│       └── Dart/AST + Printer.cs        # Minimal Dart AST + printer
├── tests/
│   └── Metano.Tests/                 # 337 TUnit tests with inline C# compilation
│       └── Expected/                    # Expected .ts output files for golden tests
├── samples/
│   ├── HelloWorld/                      # Minimal `[ModuleEntryPoint]` sample
│   ├── SampleTodo/                      # Sample C# project for end-to-end validation
│   ├── SampleTodo.Service/              # Hono-based service sample (cross-package + [PlainObject] CRUD)
│   ├── SampleIssueTracker/              # Larger sample exercising LINQ, records, modules, overloads
│   ├── SampleCounterV1/                 # Counter MVP — MVP/MVU baseline (Vite + SolidJS consumer)
│   ├── SampleCounterV2/                 # Counter — MVU pattern with state holder + view fn
│   ├── SampleCounterV3/                 # Counter — Flutter-style widget DSL via [ObjectArgs]
│   └── SampleCounterV4/                 # Counter — Inferno virtual-DOM consumer
└── targets/                             # One subfolder per language target + its samples
    ├── js/                              # Bun workspace (TypeScript target)
    │   ├── metano-runtime/              # metano-runtime (HashCode, HashSet, LINQ, type checks)
    │   ├── hello-world/                 # Generated TS from HelloWorld
    │   ├── sample-todo/                 # Generated TS from SampleTodo + bun tests
    │   ├── sample-todo-service/         # Generated TS from SampleTodo.Service + bun tests
    │   ├── sample-issue-tracker/        # Generated TS from SampleIssueTracker + bun tests
    │   ├── sample-counter-v1/           # Vite + SolidJS consumer of SampleCounterV1
    │   ├── sample-counter-v2/           # Vite + SolidJS consumer of SampleCounterV2
    │   ├── sample-counter-v3/           # Vite consumer of SampleCounterV3 (widget DSL)
    │   └── sample-counter-v4/           # Vite + Inferno consumer of SampleCounterV4
    └── flutter/                         # Dart/Flutter target consumers
        └── sample_counter/              # Flutter app consuming generated Dart from SampleCounterV1
```

### Pipeline

C# source + Metano attributes → Roslyn SemanticModel → TypeScript AST → Printer → .ts files

The core (`Metano.Compiler`) is target-agnostic. Each language target (TypeScript today,
Dart/Kotlin in the future) is its own project that implements `ITranspilerTarget` and ships
its own AST, printer, and CLI tool.

### Cross-Project Type Discovery

When a C# project references another that declares `[assembly: TranspileAssembly]` +
`[assembly: EmitPackage("name")]`, the compiler automatically:
1. Discovers transpilable types from the referenced assembly
2. Resolves cross-package imports (`import { Foo } from "name/subpath"`)
3. Merges multiple names from the same file into a single import line
4. Adds the package to the consumer's `package.json#dependencies` with the correct version
5. Uses per-name `type` qualifier when mixing value and type-only imports

### Metano Annotations

All attributes live in the `Metano.Annotations` namespace inside the `src/Metano` project.

| Attribute | Target | Purpose |
|-----------|--------|---------|
| `[Transpile]` | Type | Marks type for transpilation |
| `[assembly: TranspileAssembly]` | Assembly | Transpiles all public types (opt-out with `[Ignore]`) |
| `[StringEnum]` | Enum | Generates TS string union instead of numeric enum |
| `[Name("x")]` | Any | Overrides name in TS output |
| `[Ignore]` | Type/Member | .NET-only: never transpiled (all targets, or one via `[Ignore(TargetLanguage.X)]`); a reference from transpilable code reports MS0013 (ADR-0015) |
| `[ExportedAsModule]` | Static class | Emits top-level functions instead of class |
| `[GenerateGuard]` | Type | Generates `isTypeName()` type guard function. Pair with TS-only `[StrictUnionGuard]` on the abstract base to dispatch per-variant shape validation via the runtime `UnionGuardRegistry` (avoids the ESM cycle that would arise from value-importing variants on the base). |
| `[ClosedFamily("name")]` | Closed class (family root) | TS-only. Sets the discriminant property name (default `kind`) of a closed family without STJ tags. A root tagged with STJ (`[JsonPolymorphic]` or `[JsonDerivedType]`) uses `TypeDiscriminatorPropertyName` and the `[JsonDerivedType]` tags instead. |
| `[ExportFromBcl]` | Assembly | Maps BCL type to JS package (with optional `Version`) |
| `[Import]` | Type/Method | Declares external JS module dependency (with optional `Version`, `AsDefault`) |
| `[Emit("$0.foo($1)")]` | Method | Inlines JS at call site with argument placeholders |
| `[InlineWrapper]` | Struct | Value wrapper that lowers to a branded primitive |
| `[JsonFactory]` | Method | On a `[Branded]` type's static method: the generated `JsonSerializerContext` descriptor calls it (`create: Type.from`) instead of the non-validating `create`, so C# validation also runs on JSON input (TS-only; invalid shapes → MS0034) |
| `[External]` | Static class | Ambient, runtime-provided shape: no file emitted (TS-only, `Metano.Annotations.TypeScript`; → MS0012) |
| `[ModuleEntryPoint]` | Method | Method body becomes top-level executable code in the module |
| `[ExportVarFromBody]` | Method | Promotes a local var from the entry point to a module export |
| `[PlainObject]` | Record/Class | Emits as TS interface (no class wrapper); `new T(args)` → object literal |
| `[EmitPackage]` | Assembly | Declares the npm package identity for cross-project imports (with optional `Version`) |
| `[EmitInFile("name")]` | Type | Co-locates multiple types in a single .ts file |
| `[MapMethod]` | Assembly | Declarative BCL method → JS method/template mapping |
| `[MapProperty]` | Assembly | Declarative BCL property → JS property/template mapping |
| `[Queryable]` | Method/Parameter | Captures lambda body as expression tree alongside the closure (IQueryable provider input) — runtime descriptor's `queryable?` field (`QueryableMeta`). Provider authors translate the tree via `ExprTreeVisitor` / `evaluateExprTree` / `compileLambdaBody` from `metano-runtime/system/linq`. |

### Tests

Tests use `TranspileHelper.Transpile(csharpSource)` which compiles C# inline, runs the transformer, and returns `filename → TS content`. For cross-package tests, use `TranspileHelper.TranspileWithLibrary(libSource, consumerSource)`. Expected output files live in `tests/Metano.Tests/Expected/`.

Golden tests compare through `TranspileHelper.AssertGolden(name, actual)` — the only code that reads `Expected/` (`GoldenAccessTests` fails on any other access). The tests read the copy under `bin/`, not the source tree, so editing or regenerating a golden needs the update mode, which writes back to `tests/Metano.Tests/Expected/`: `METANO_UPDATE_GOLDENS=1 dotnet run --project tests/Metano.Tests/ --no-build` (build the tests first, so they run against the current sources). Rebuild afterwards so the output copy catches up, then review the `git diff` of `Expected/`; CI never sets the variable.

## Tech Stack

| Layer | Technology |
|-------|-----------|
| .NET SDK | 10.0 (C# 14, preview features) |
| Transpiler | Roslyn 5.9.0 (Microsoft.CodeAnalysis) |
| CLI | ConsoleAppFramework |
| Testing (.NET) | TUnit |
| Testing (TS) | bun:test |
| Formatting | CSharpier (.NET) |
| Runtime | metano-runtime (Bun/TypeScript) |
| Package management | Central Package Management (Directory.Packages.props) |

## Build Configuration

- `global.json` — SDK 10.0.0, rollForward latestMinor
- `Directory.Build.props` — TreatWarningsAsErrors, ImplicitUsings, Nullable, LangVersion preview
- `Directory.Packages.props` — Central Package Management
- [GitHub issues](https://github.com/danfma/metano/issues) — feature backlog and in-flight work
- [`docs/adr/`](docs/adr/) — Architecture Decision Records (MADR-style, short format)

## Conventions

### Spec as source of truth

The product specification in **speckit format** under `specs/001-project-baseline-evolution/`
is the **single source of truth** for what Metano should do. Every functional requirement
(FR-NNN) and non-functional requirement (NFR-NNN) remains normative and resolvable there.
The legacy `spec/` has been migrated and renamed `old-spec/` — a comparison reference only,
pending retirement once the migration parity gate passes. The relationship between artifacts:

- `specs/001-project-baseline-evolution/baseline/` defines **what** the product does today
  (capability matrix with code+test traceability, attribute catalog, diagnostic catalog).
- `specs/001-project-baseline-evolution/roadmap/` defines **what's next** (evolution thrusts).
- `docs/adr/` explains **why** specific architectural choices were made.
- GitHub issues track **concrete work** — each issue must reference a spec requirement or be a request to change the spec.

Rules:

- **New features** must have a corresponding FR in the spec before implementation begins. If the FR doesn't exist, create a spec PR first.
- **Bug fixes** reference the FR they correct (e.g., "Fix FR-007 static getter emission").
- **Exploratory work** (features not yet in the spec) is tracked as a spec change request — the issue proposes the new FR, and the spec is updated when the design is agreed.
- **The spec doesn't change without an issue/PR** — all spec edits are traceable.
- **Implemented features not in the spec** are documentation debt — the spec must be updated retroactively.

### Workflow

- **Review before commit (dual agents).** Always pair `compiler-man` and `bob` on every code review BEFORE committing or declaring a feature complete. `compiler-man` owns semantic correctness, AST/IR shape, lowering, and pipeline coverage. `bob` owns Clean Code and design quality — naming, method size, condition complexity, blank-line discipline, and pattern application. Run them in parallel (single message, two `Agent` tool calls), then fix findings before committing.
- **Rule reviewers.** Alongside `compiler-man` and `bob`, run `backend-reviewer` when `.cs`/`.csproj` files changed and `frontend-reviewer` when hand-written `.ts`/`.tsx` files changed (runtime, sample apps, tests). They check the coding rules in `.claude/rules/backend.md` and `.claude/rules/frontend.md`; a `REJECTED` verdict blocks completion. To avoid overlap, give each reviewer its focus: `compiler-man` semantics, `bob` design, the rule reviewers rulebook compliance.
- **Worktree per issue.** Use `git worktree add ../Metano-issue-{N} -b <branch> main` for branch work. Never switch branches in the main working directory — other agents may be working there concurrently.
- **Commit references.** When working on a GitHub issue, add `(#N)` at the end of the commit title and `Closes #N` (or `Part of #N` for partial work) in the commit body.
- **AI co-authorship is allowed.** This project is developed with AI assistance: commits may carry a `Co-Authored-By:` trailer for the AI agent and PR descriptions may mention the tool. Keep the human maintainer as the commit author.
- **Issue titles are prose.** `Introduce a metano.json config file`, not `feat: introduce metano.json config file`. PR titles follow conventional-commit style (`feat:`, `fix:`, `chore:`, etc.) because GitHub reuses them as squash-merge commit messages.
- **Conventional commits.** `feat:`, `fix:`, `refactor:`, `test:`, `docs:`, `chore:`, with optional scopes and `!` for breaking changes. The description after the prefix must start with a verb in the **infinitive** form: `feat: add ...`, `fix: correct ...`, `chore: move ...` — never `feat: added ...` or `fix: fixes ...`.

### Code

- **Language.** All repository artifacts (code, comments, docs, commits, PR descriptions) in English. Conversations with the user can be in Portuguese.
- **Nullable types.** Keep `T | null = null` as the default representation for nullable C# types in generated TS. Don't auto-convert to `T?` (optional/undefined). The C# `null` maps to TS `null`, not `undefined`. Exception: `[PlainObject]` DTO fields use `field?: T` (optional) for the wire-shape use case.
- **JS tooling.** Always use **Bun** — never npm, yarn, npx, or pnpm.
- **JS test conventions.** Tests live in `test/` (sibling to `src/`), mirroring the source directory structure. Imports use `#/*` subpath aliases (e.g., `import { Foo } from "#/system/json"`). Test files use `.test.ts` suffix.
- **Diagrams.** Always use Mermaid for any diagram in markdown (README, docs/, ADRs, specs). Never ASCII art — it breaks in proportional fonts and can't be zoomed. Prefer GitHub-native syntax: `flowchart`, `sequenceDiagram`, `classDiagram`, `stateDiagram-v2`, `erDiagram`.

<!-- SPECKIT START -->
Active feature plan: `specs/007-node-esm-runtime-imports/plan.md`
(bug fix #249 — `metano-runtime` dist kept three extensionless barrel specifiers
[`./system`, `./type-checking`, `./primitive-type-checks`], so Node ESM rejected the root
import as a directory import. Fix: explicit `.ts` specifiers, a packed-tarball smoke test
[`scripts/smoke-test-runtime-package.sh`] gating CI and release *before* semantic-release,
a tightened `exports` map, and consumer docs).
Previous feature plan: `specs/006-fix-nested-variant-imports/plan.md`
(bug fix — generated TypeScript for the companion-namespace lowering of an abstract
record with nested record variants [the `[StrictUnionGuard]` pattern] dropped imports
for any symbol referenced only inside the nested `namespace` block. Two independent
defects: the TS import walker `ImportCollector` walked only `ns.Functions`, never
`ns.Members` [missing intra-project/cross-package type refs like `UserProfile`]; and
the core `IrClassExtractor` hard-coded `NestedTypes: null`, leaving the
`IrRuntimeRequirementScanner` recursion dead [missing runtime helpers like
`valueEquals`]. Fix: walk `ns.Members` in the collector + populate `NestedTypes` in
the core IR, plus the first golden test for the namespace pattern).
For technologies, project structure, and other context, read that plan and its sibling
`spec.md`, `research.md`, `data-model.md`, `quickstart.md`, and `contracts/`.
Prior shipped features: deterministic, self-cleaning full-namespace TypeScript output
layout at `specs/005-deterministic-output-layout/plan.md`; configurable isolated
subpath-import alias at `specs/004-configurable-import-alias/plan.md`; JSX/TSX code
generation at `specs/002-jsx-codegen-from-csharp/plan.md`; foundational JS-interop
primitives (`[JsTuple]`, `[JsCallable]`, tuple deconstruction) at
`specs/003-js-interop-primitives/plan.md`.
The project baseline + multi-target evolution roadmap remains at
`specs/001-project-baseline-evolution/plan.md`.
<!-- SPECKIT END -->
