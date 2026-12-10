# Contract: CLI flag & MSBuild property

The configuration surface for the import alias. Mirrors the existing
`--dist` / `--src-root` / `--package-root` pattern.

## CLI: `--import-alias`

Command: `metano-typescript` (`src/Metano.Compiler.TypeScript/Commands.cs`).

| Property | Value |
|----------|-------|
| Flag | `--import-alias <name>` |
| Parameter | `string? importAlias = null` |
| Default | `null` (alias unset → legacy `#` behavior) |
| Normalization | Trim; strip one leading `#`; blank → unset |

**Behavior**:
- Unset → generated internal imports and `package.json` use `#` / `#/*` (unchanged).
- Set (e.g. `--import-alias contracts`) → internal imports use `#contracts/...`,
  `package.json` gets `#contracts` / `#contracts/*` only; host `#` untouched.

**Example**:

```sh
dotnet run --project src/Metano.Compiler.TypeScript/ --framework net11.0 -- \
  -p samples/Abc.Contracts/Abc.Contracts.csproj \
  -o ../frontend/src/abc/contracts \
  --import-alias contracts --clean
```

## MSBuild: `MetanoImportAlias`

File: `src/Metano.Build.Targets/Metano.Build.TypeScript.targets` (package `Metano.Build.TypeScript`; `src/Metano.Build/build/Metano.Build.targets` before 3.0.0).

| Property | Value |
|----------|-------|
| Property name | `MetanoImportAlias` |
| Maps to | `--import-alias "$(MetanoImportAlias)"` |
| Condition | Emitted only when `'$(MetanoImportAlias)' != ''` |

**Example (`.csproj`)**:

```xml
<PropertyGroup>
  <MetanoOutputDir>../frontend/src/abc/contracts</MetanoOutputDir>
  <MetanoImportAlias>contracts</MetanoImportAlias>
</PropertyGroup>
```

### 3.0.0 amendment (#328, baseline FR-085 / FR-086, ADR-0029)

From 3.0.0 the property is read by `Metano.Build.TypeScript.targets` (package
`Metano.Build.TypeScript`, which replaces `Metano.Build`). The name and its flag mapping are
unchanged. It resolves as `$(MetanoTsImportAlias) ?? $(MetanoImportAlias)`: the prefixed name
overrides the global one for the TypeScript target only, and an empty value counts as unset.

## Contract guarantees

- Providing the value with or without a leading `#` yields the same alias key.
- A blank/whitespace value is equivalent to not setting it.
- Changing the value forces regeneration (the alias participates in the incremental
  cache fingerprint).
