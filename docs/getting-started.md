# Getting Started

This guide walks you through creating your first Metano project from scratch —
annotating a C# class, running the transpiler, and consuming the generated
TypeScript from a Bun project.

This is the TypeScript getting-started path. Metano also has an experimental
Dart/Flutter backend; see [Better Flutter Support Plan](roadmap/better-flutter-support.md)
and the [Flutter sample target](../targets/flutter/sample_counter/) for that
side of the project.

## Prerequisites

- **.NET SDK 10.0 or later** — [download](https://dotnet.microsoft.com/download/dotnet/10.0)
- **Bun 1.3+** — [install](https://bun.sh)
- **Git**

## The mental model

Before we touch any code, it helps to understand how Metano thinks about your
project layout:

- **C# project** (your `.csproj`) — the **source** of types and logic.
- **TypeScript package** (a directory with its own `package.json`) — the
  **target** where generated `.ts` files land.

When you run `dotnet build`, Metano takes every type marked for transpilation
in the C# project and writes the resulting TypeScript files into the target
package's `src/` directory. The target is a **real npm package** that lives on
its own — it has its own `package.json`, its own `tsconfig.json`, its own
bundler config (Vite, Bun, esbuild, whatever you prefer), and its own tests.

The target package can live wherever makes sense for your workflow:

- **Alongside the C# project** in the same repository (e.g., `MyDomain/` next
  to `MyDomain-ts/`)
- **In a different folder** entirely (monorepo sibling, or a separate repo
  used as a workspace dependency)
- **Even outside the repository** if you want to ship it as an npm package
  that other projects install

**Why this split?** Because it keeps you in both ecosystems without
compromises. On the C# side, you use your normal IDE, nuget packages, tests,
and debugging. On the TypeScript side, you keep **everything you love about
modern JS tooling** — Vite dev server with hot module replacement, Bun test
watch mode, source maps, bundler tree-shaking, your preferred linter and
formatter. The generated `.ts` files look and behave like files you would
have written by hand, so all your JS tools work on them without any special
integration. You get the *best of both worlds*: your domain logic stays in
C# (one source of truth), and your frontend stays buttery-smooth with its
native dev loop.

The rest of this guide creates both sides step by step so you can see how it
fits together.

## Step 1: Create the C# source project

Pick a folder where both the C# side and the TS side will live. For this
guide we'll use a single parent directory with two siblings:

```
my-app/
├── my-domain/        ← C# project (source)
└── my-domain-ts/     ← TypeScript package (target)
```

Create the C# side first:

```bash
mkdir -p my-app && cd my-app
mkdir my-domain && cd my-domain
dotnet new classlib
```

Edit the generated `.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <LangVersion>preview</LangVersion>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Metano" Version="5.*" />
    <PackageReference Include="Metano.Build.TypeScript" Version="5.*" />
  </ItemGroup>

  <PropertyGroup>
    <!-- Where the generated .ts files land. This path is relative to the
         .csproj and should point at the `src/` directory of your target
         TypeScript package. -->
    <MetanoOutputDir>../my-domain-ts/src</MetanoOutputDir>
    <!-- Wipe the output directory before each build so stale files from
         renamed/deleted C# types don't linger. Safe because the folder is
         entirely generator-owned. -->
    <MetanoClean>true</MetanoClean>
  </PropertyGroup>
</Project>
```

The packages ship assets for `net10.0` and `net11.0`, so the domain project can target
either. On `net11.0`, C# 15 is the default language version, so `LangVersion` can be
dropped.

**Two NuGet packages:**

- **`Metano`** — the attributes (`[Transpile]`, `[StringEnum]`, etc.) and BCL
  runtime mappings. This is the package your C# code actually references.
- **`Metano.Build.TypeScript`** — a tiny MSBuild integration that hooks into
  `dotnet build` and runs the transpiler as a post-build step. No code of
  its own — just `.targets` files that invoke the `metano-typescript` CLI
  automatically. (It replaces the 2.x `Metano.Build` package; see
  [Migrating to 3.0](../README.md#migrating-to-30-build-package).)

**One .NET tool: `Metano.Compiler.TypeScript`**

`Metano.Build.TypeScript` does not bundle the compiler (a .NET tool cannot be
a NuGet dependency), so install the TypeScript compiler as a .NET tool. A local tool
manifest at the root of your repository pins the version for everyone who
clones it:

```bash
cd ..                    # back to my-app/ (the repository root)
dotnet new tool-manifest # once per repository; creates .config/dotnet-tools.json
dotnet tool install Metano.Compiler.TypeScript
cd my-domain
```

Prefer a machine-wide install? Use
`dotnet tool install --global Metano.Compiler.TypeScript` instead. After
cloning a repository that already has the manifest, run `dotnet tool restore`.

If the tool is missing, `dotnet build` fails with `METANOBUILD001` and these
same instructions instead of a generic "command not found" message. Set
`<MetanoSkipToolCheck>true</MetanoSkipToolCheck>` to bypass the check (for
example, when a wrapper script provides the tool another way).

**Upgrading Metano.** Bump the `Metano` and `Metano.Build.TypeScript` packages and the
tool (`dotnet tool update Metano.Compiler.TypeScript`) to the same version.
The next `dotnet build` regenerates the output and the `metano-runtime` range
in `package.json` even when no C# source changed: the build target tracks the
package versions, the tool manifest and the global tool, and the compiler's
incremental cache is keyed on the compiler release. A tool installed with
`--tool-path` is not tracked; after updating one, delete
`<MetanoOutputDir>/.metano-stamp` (`dotnet build --no-incremental` does not
remove it).

**Warnings and the build.** Metano warnings (`MS0001`, ...) follow the project's own warning
settings: `TreatWarningsAsErrors`, `WarningsAsErrors`, `WarningsNotAsErrors` and `NoWarn`
(and MSBuild's `MSBuild*` spellings) are passed to the compiler, so a project that treats
warnings as errors fails on a Metano warning, and `NoWarn` silences one. A run that fails
leaves no up-to-date stamp, so the next build fails again, and a build that skips the
transpile as up to date prints the warnings of the run that produced the output again.
Projects with `TreatWarningsAsErrors` that already report Metano warnings start failing when
they upgrade: fix the warning, or list its code in `WarningsNotAsErrors` or `NoWarn`.

Codes in `MSBuildWarningsAsMessages` are treated like `NoWarn`: suppressed, not turned
into messages.

**Build state stays out of the package.** The output directory also holds the `.metano-*`
files (`.metano-stamp`, `.metano-cache*.json`, `.metano-diagnostics`), which contain absolute
paths of your machine. The TypeScript compiler keeps them out of git and of the npm package:

- it adds `.metano-*` to the output directory's `.gitignore`, creating that file if needed
  (commit it with the generated sources), and to its `.npmignore` when there is one;
- when your `package.json` has a `files` list, it appends `!**/.metano-*` to it. It never
  creates the list.

With `--skip-package-json` the `files` list is yours: add `"!**/.metano-*"` as its last entry.
Bun (observed in 1.4.5) skips ignore files when a `files` glob directly matches the output
directory's entries (`src/domain/**`, or `*` at the root), not for every list with globs; it
then also publishes the output directory's `.gitignore`, which holds no path of yours.

Every `Metano*` property can be overridden for the TypeScript target alone
with its `MetanoTs*` form (`MetanoTsOutputDir`, `MetanoTsImportAlias`, ...);
the unprefixed name is the global value every enabled Metano target reads.

**Key property: `MetanoOutputDir`**

This tells Metano where to write the generated TypeScript. It's a path
**relative to the `.csproj` file** and should point at the `src/` folder of
whatever TypeScript package will consume the output. In this guide we're
using `../my-domain-ts/src` — a sibling directory we'll create next.

## Step 2: Create the target TypeScript package

The target is a normal npm package. You can use Bun, npm, pnpm, or yarn —
whatever fits your workflow. For this guide we'll use Bun:

```bash
cd ..                           # back to my-app/
mkdir my-domain-ts && cd my-domain-ts
bun init -y
mkdir src
```

You now have a `my-domain-ts/package.json` and an empty `my-domain-ts/src/`
folder where Metano will write the generated files. Depending on your Bun
version/template, you may also get a starter `tsconfig.json`; if not, add the
TypeScript config that matches your frontend stack.

Whatever the stack, its `lib` must include `"ESNext.Disposable"` (or `"ESNext"`): the
`IDisposable` that `metano-runtime` exports names `Symbol.dispose`, and generated code emits
C# `using` as a TypeScript `using` declaration. Below target `ESNext`, also set
`"importHelpers": true` and install `tslib` (see
[BCL mappings](bcl-mappings.md#native-using-and-symboldispose-spec-001-fr-111-amendment-a1-817)).

Add `metano-runtime` as a dependency (most generated code imports from it):

```bash
bun add metano-runtime
```

### How generated code resolves `metano-runtime`

Generated files import the runtime by its bare package name
(`import { HashCode } from "metano-runtime"`, plus the `metano-runtime/system/json`
and `metano-runtime/system/linq` subpaths), and Metano adds `metano-runtime` to the
generated `package.json#dependencies`. The import only resolves if the package is
actually installed where your tooling looks for it:

- **Standalone package** — `bun add metano-runtime` (above) is enough.
- **Bun workspace** — make the generated package a workspace member and run
  `bun install` at the workspace root, so its declared dependency is linked into
  `node_modules`. A folder of generated files that is *not* a workspace member has
  no `node_modules` of its own and cannot resolve the runtime.
- **Generated files consumed from outside a package** (e.g. copied into an app's
  source tree) — install `metano-runtime` in the consuming app, or point the
  specifier at an installed copy with a Vite `resolve.alias` or a tsconfig
  `compilerOptions.paths` entry.

The runtime is an ESM-only package. From the first release after `2.6.1` (expected
`2.6.2`) it loads directly in plain Node ESM, Vitest and TypeScript projects using
`nodenext`, `node16` or `bundler` module resolution (the legacy `node10` resolution
cannot see the `system/json` and `system/linq` subpaths). Versions up to `2.6.1`
fail in Node with `ERR_UNSUPPORTED_DIR_IMPORT` and need Vitest's
`server.deps.inline: ["metano-runtime"]`; drop that workaround after upgrading.

That's it — this package is **your normal TypeScript project**. You can add
Vite, Next.js, Remix, React, Svelte, Playwright, Jest, Biome, ESLint,
Prettier, whatever you want. None of it has to know that `src/` is
generated — to your JS tooling it's just a regular TypeScript project.

### Why this structure

The key insight is that the target package is a **plain TypeScript project**
that happens to have its `src/` populated by a code generator. This matters
because it means:

- **Your frontend dev loop is unchanged.** If you're using Vite, run
  `vite dev` in `my-domain-ts/` and you get HMR just like you would with any
  other project. Metano regenerates `.ts` files on `dotnet build`, and Vite
  picks up the changes via its normal file watcher.
- **Your bundler doesn't need a plugin.** Tree-shaking, code splitting,
  source maps — all of it works because the generated code is idiomatic
  TypeScript.
- **Your tests stay in JS.** Use `bun test`, Jest, Vitest — whatever you
  like. Tests can import from `./src` like any other module.
- **Your linter/formatter works.** Biome, ESLint, Prettier — point them at
  `src/` and they'll happily format the generated code (Metano's output is
  already close to idiomatic, so this is usually a no-op).

In short: **C# gives you one source of truth for domain logic; TypeScript
tooling stays in charge of everything else.**

## Step 3: Write some C#

Delete the default `Class1.cs` and create `Product.cs`:

```csharp
using Metano.Annotations;

[assembly: TranspileAssembly]
[assembly: EmitPackage("my-domain")]

namespace MyDomain;

[StringEnum]
public enum Category
{
    Books,
    Electronics,
    Clothing,
}

public record Product(string Name, decimal Price, Category Category)
{
    public Product ApplyDiscount(decimal percent) =>
        this with { Price = Price * (1 - percent / 100) };

    public bool IsExpensive => Price > 100;
}
```

What these attributes do:

- **`[assembly: TranspileAssembly]`** — transpile every public type in this
  assembly. Without it, you'd have to mark each type with `[Transpile]` individually.
- **`[assembly: EmitPackage("my-domain")]`** — sets the npm package name for the
  generated TypeScript output. If another C# project references this one, its
  imports will resolve to `import { Product } from "my-domain"`.
- **`[StringEnum]`** — emits `Category` as a string union (`"Books" | "Electronics" | "Clothing"`)
  instead of a numeric enum.

## Step 4: Build

From the C# project directory:

```bash
cd ../my-domain     # back to the csproj side if you're in my-domain-ts
dotnet build
```

You should see output like:

```
Metano: transpiling MyDomain...
  Generated: category.ts
  Generated: product.ts
  Generated: index.ts
  Updated: ../my-domain-ts/package.json
Metano: 3 file(s) generated in ../my-domain-ts/src
```

Metano wrote the files into `my-domain-ts/src/` (the `MetanoOutputDir` you
configured). `decimal` imports its class from `metano-runtime` (decimal.js, configured for
`System.Decimal`; decimal.js is a dependency of `metano-runtime`), next to the
`metano-runtime` dependency you added in Step 2. Every subsequent `dotnet build` regenerates the
files; the `MetanoClean` flag wipes the output directory first so renamed or
deleted C# types don't leave stale `.ts` files behind.

## Step 5: Inspect the output

`../my-domain-ts/src/category.ts`:

```typescript
export const Category = {
  Books: "Books",
  Electronics: "Electronics",
  Clothing: "Clothing",
} as const;

export type Category = (typeof Category)[keyof typeof Category];
```

`../my-domain-ts/src/product.ts`:

```typescript
import { HashCode } from "metano-runtime";
import { Decimal } from "metano-runtime/system/decimal";
import type { Category } from "./category.js";

export class Product {
  constructor(
    readonly name: string,
    readonly price: Decimal,
    readonly category: Category,
  ) {}

  applyDiscount(percent: Decimal): Product {
    return this.with({
      price: this.price.times(new Decimal(1).minus(percent.dividedBy(100))),
    });
  }

  get isExpensive(): boolean {
    return this.price.greaterThan(100);
  }

  equals(other: any): boolean {
    return (
      other instanceof Product &&
      this.name === other.name &&
      this.price.equals(other.price) &&
      this.category === other.category
    );
  }

  hashCode(): number {
    const hc = new HashCode();
    hc.add(this.name);
    hc.add(this.price);
    hc.add(this.category);
    return hc.toHashCode();
  }

  with(overrides?: Partial<Product>): Product {
    return new Product(
      overrides?.name ?? this.name,
      overrides?.price ?? this.price,
      overrides?.category ?? this.category,
    );
  }
}
```

The transpiler also updated `package.json` (abridged; `metano-runtime` is the
dependency from Step 2):

```json
{
  "name": "my-domain",
  "type": "module",
  "exports": {
    ".": {
      "source": "./src/index.ts",
      "types": "./dist/index.d.ts",
      "import": "./dist/index.js"
    }
  },
  "dependencies": {
    "metano-runtime": "^2.6.1"
  }
}
```

Imports between generated files are relative and name the built file
(`./category.js`, `../shared/money.js`), so the output runs under plain Node
ESM, Bun, TypeScript `nodenext` / `bundler` and Vite with no `paths`, no
resolve hook and no `package.json#imports`. TypeScript and Bun map the `.js`
specifier to the `.ts` source. Webpack needs `resolve.extensionAlias`
(`".js": [".ts", ".js"]`) and Jest a `moduleNameMapper` for the same mapping.
An `imports` map is written only with `--import-alias <name>`
(`MetanoImportAlias`), for hand-written code that wants a `#<name>/…` shortcut
into the generated files.

Every `exports` entry (and `imports` entry, when an alias is set) lists a
`source` condition **first**, pointing at the generated `.ts` file. It is opt-in: default resolution
(Node, Bun, bundlers without extra config) skips the unknown condition and
keeps using `dist`. See [Reading the sources directly](#reading-the-sources-directly-the-source-condition)
below.

## Step 6: Consume from your TypeScript package

The `my-domain-ts` package you created in Step 2 now has generated files in
`src/`. Make sure the dependencies are installed (decimal.js arrives with `metano-runtime`):

```bash
cd ../my-domain-ts
bun install
```

Create a quick smoke-test script at `my-domain-ts/test.ts`:

```typescript
import { Product, Category } from "./src";
import { Decimal } from "metano-runtime/system/decimal";

const book = new Product("Clean Code", new Decimal(45), "Books");
console.log(book.isExpensive);       // false
console.log(book.applyDiscount(new Decimal(10)).price.toString()); // "40.5"
```

Run it:

```bash
bun run test.ts
```

From here on, this is **just a TypeScript package**. Add your frontend
framework of choice, point Vite at it, write tests, import it from other
packages — the generated code has no Metano-specific requirements beyond
`metano-runtime`.

### The edit / run loop

During development the flow is:

1. Edit C# in `my-domain/`
2. `dotnet build` (or let your IDE do it on save) — regenerates
   `my-domain-ts/src/`
3. Your JS dev tooling picks up the file changes automatically

If you're running `vite dev` or `bun --watch` in `my-domain-ts/`, you'll see
the browser reload / test runner re-run as soon as the generator finishes.
No extra plugin, no custom integration — the generated `.ts` files look like
any other files on disk as far as the bundler and test runner are concerned.

### Reading the sources directly (the `source` condition)

Another package that depends on `my-domain` normally resolves it through
`dist/`, so `my-domain-ts` must be built first. Tools that can read
TypeScript directly can opt into the `source` condition instead and skip that
step — no path aliases needed:

```typescript
// vite.config.ts of the consuming app
import { defaultClientConditions, defineConfig } from "vite";

export default defineConfig({
  // Since Vite 6 a custom list replaces the defaults, so keep them.
  resolve: { conditions: ["source", ...defaultClientConditions] },
});
```

```jsonc
// tsconfig.json of the consuming project
{
  "compilerOptions": {
    "moduleResolution": "bundler",
    "customConditions": ["source"]
  }
}
```

Because `source` is listed first, it wins whenever it is enabled; everything
else keeps the `types` / `import` (dist) resolution. Regenerating an existing
`package.json` adds the condition to the entries Metano manages and leaves
conditions you added by hand where they are.

## MSBuild properties and source generators

The standalone TypeScript and Dart CLIs evaluate project defaults unless you pass
repeatable global properties, for example `--property Configuration=Release
--property Style=B`. Each flag is `Name=Value` (split at the first `=`); empty values
are supported and a repeated name uses its last value, case-insensitively. These
properties reach `MSBuildWorkspace` and its source-generator execution.

The build integration automatically forwards only non-empty `Configuration`,
matching `dotnet build -c`. `Platform`, `TargetFramework` and
`CompilerVisibleProperty` values are not automatically forwarded.
Add `<MetanoForwardedProperties>Style;AnotherProperty</MetanoForwardedProperties>`
to explicitly forward additional names, including empty values. Reserved
`MSBuild*` names are never forwarded. Every explicit property is an MSBuild global
and applies to ProjectReferences, exactly like `dotnet build -p:Name=Value`;
opt in only when that override is intended for all referenced projects.
Property changes invalidate the transpilation cache.
Values are shell-quoted; Windows Exec rejects multiline values rather than silently
changing them. This corrects baseline FR-035/FR-036 (#857).

## Where to go next

- **[Attribute Reference](attributes.md)** — Learn every attribute Metano supports
- **[BCL Type Mappings](bcl-mappings.md)** — See what C# types become in TypeScript
- **[Cross-Project References](cross-package.md)** — Share types between multiple C# projects
- **[JSON Serialization](serialization.md)** — Transpile `JsonSerializerContext` for JSON round-trips
- **[Sample projects](../samples/)** — See realistic examples:
  - [SampleTodo](../samples/SampleTodo/README.md) — basic records + enums
  - [SampleTodo.Service](../samples/SampleTodo.Service/README.md) — Hono CRUD
  - [SampleIssueTracker](../samples/SampleIssueTracker/README.md) — complex domain
