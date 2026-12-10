# Quickstart: BCL collections as runtime types, runtime type descriptors

## Set up a worktree (one per stage)

Each stage of plan.md gets its own worktree and branch from the current 3.0 wave integration branch (or `origin/main`); 3.0.0 is cut from `main`, there is no `release/3.0` branch. Example for 011a:

```bash
git fetch origin
```

```bash
git worktree add ../Metano-issue-335-a -b feat/335-tree-shaking-and-exceptions origin/main
```

```bash
cd ../Metano-issue-335-a && bun install && dotnet tool restore && dotnet husky install
```

```bash
dotnet build Metano.slnx -maxcpucount:1
```

## Reproduce the gaps on `main`

Transpile a scratch project (outside the repo) with:

```csharp
var xs = new List<int> { 1, 2 };
var x = xs[5];                                  // TS: undefined (C#: ArgumentOutOfRangeException)
var s = new Stack<int>(); var top = s.Pop();    // TS: undefined (C#: InvalidOperationException)
try { Run(); } catch (InvalidOperationException e) { }   // TS: catch (e) — catches everything
bool IsList(object o) => o is List<int>;        // MS0001
bool IsA<T>(object o) => o is T;                // MS0001
var n = typeof(int);                            // MS0001
var t = xs.GetType();                           // emitted as an ordinary call; no runtime answer
```

```bash
dotnet run --project src/Metano.Compiler.TypeScript/ --framework net11.0 -- -p ../scratch/Scratch.csproj -o ../scratch/out --clean
```

Inspect `../scratch/out` and the MS0001 lines in the console.

## Reproduce the tree-shaking facts (research R13)

In a scratch folder outside the repo, with `bun add -d esbuild rollup @rollup/plugin-node-resolve @rollup/plugin-terser`:

```bash
printf 'import "metano-runtime";\n' > root-only.js && bun build root-only.js --minify --format=esm --outfile out.js && wc -c out.js
```

```bash
printf 'export namespace X { export function f() { return 1; } }\n' > ns.ts && bun build ns.ts --minify --format=esm --outfile ns.js && cat ns.js
```

The first prints a few bytes (today's runtime is shakable at the root); the second shows the namespace IIFE that survives even though nothing imports `X`. To see why the side-effect check must not trust `sideEffects`, put `register();` in a module of a package with `"sideEffects": false`, import it for side effects only, and bundle with Rollup + node-resolve under `treeshake.moduleSideEffects: true`: the output is 1 B. Copy the module next to the entry (no `package.json`) and bundle again: the call is kept.

## Run the suites that this feature touches

```bash
dotnet run --project tests/Metano.Tests/
```

```bash
cd targets/js/metano-runtime && bun run build && bun test
```

```bash
cd targets/js/metano-runtime && bun test test/tree-shaking
```

```bash
for s in sample-todo sample-issue-tracker sample-todo-service sample-runtime-types; do (cd targets/js/$s && bun run build && bun test) || exit 1; done
```

## Benchmark (stage 011c, review artifact)

```bash
cd targets/js/metano-runtime && bun run bench && bun run bench:node
```

The harness runs every case in a fresh process in the hot-helper shape (research R17) and prints the absolute overhead per operation in nanoseconds. Record both tables, with the Node.js and Bun versions and the machine, in `docs/runtime-types.md`; every NFR-001 budget must hold on both engines, with the checks of FR-058 on, before 011c (and, for its classes, 011h) merges. The long-loop diagnostic is printed for reference only: on Node it runs as on-stack-replacement code and overstates the cost.

## Verify the zero-cost invariant (stages 011b / 011d)

```bash
dotnet run --project src/Metano.Compiler.TypeScript/ --framework net11.0 -- -p samples/SampleTodo/SampleTodo.csproj -o /tmp/before --clean
```

```bash
git checkout <011d-commit> && dotnet run --project src/Metano.Compiler.TypeScript/ --framework net11.0 -- -p samples/SampleTodo/SampleTodo.csproj -o /tmp/after --clean && diff -r /tmp/before /tmp/after
```

For the pinned fixture `tests/Metano.Tests/Fixtures/NoRuntimeQuestions/` the diff must be empty; for `SampleTodo` every hunk must be one of the NFR-010 allowed shapes (collection members, exception modules, enum shape, `sideEffects`). Then bundle each `/tmp/after` entry with `bun build --minify` and `grep -c reflection` the output: 0 is the NFR-010 gate.

## Before pushing

```bash
find targets/js -name ".metano-stamp" -delete; find targets/js -name ".metano-cache*.json" -delete
```

The pre-push hook runs `scripts/verify-targets-clean.sh`.
