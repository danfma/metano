// Pulled in so the `<see cref="ISourceFrontend"/>` and
// `<see cref="SymbolHelper.GetStableFullName"/>` references below resolve
// from this nested namespace without needing fully-qualified names.
using Metano.Compiler;
using Metano.Compiler.Diagnostics;
using Metano.Compiler.Frontend.Roslyn;
using Metano.Compiler.Mappings;

namespace Metano.Compiler.IR;

/// <summary>
/// Target-agnostic result of a source frontend's extraction pass. Carries
/// every piece of data a backend needs to emit its target without going
/// back to the source language: the <see cref="Modules"/> it should emit
/// (one per output file group), the referenced modules it can import from,
/// and the registry tables that drive cross-package resolution and BCL
/// mapping.
/// <para>
/// A frontend implementing <see cref="ISourceFrontend"/> builds an
/// <see cref="IrCompilation"/> once per transpile run. All backend-specific
/// state (naming policy, package managers, emit flags) stays inside the
/// backend; the compilation record is source-language-agnostic and
/// target-language-agnostic.
/// </para>
/// </summary>
/// <param name="AssemblyName">Logical name of the source unit being
/// transpiled (e.g., the C# assembly name).</param>
/// <param name="PackageName">Declared <c>[assembly: EmitPackage]</c> value
/// for the target, if any. Backends that publish to a package registry
/// (npm, pub) use this as the package identity.</param>
/// <param name="AssemblyWideTranspile">When <c>true</c>, the source unit
/// declared <c>[TranspileAssembly]</c> — public types without
/// <c>[Transpile]</c> should be treated as transpilable by default.</param>
/// <param name="Modules">Every module the backend should emit. Grouping
/// (e.g., <c>[EmitInFile]</c>) is already resolved by the frontend.</param>
/// <param name="ReferencedModules">Modules discovered in referenced
/// assemblies that declared <c>[TranspileAssembly]</c> + <c>[EmitPackage]</c>.
/// The backend reads these to populate cross-package imports without
/// emitting their content.</param>
/// <param name="CrossAssemblyOrigins">Dictionary keyed by the
/// assembly-qualified stable full name produced during extraction (see
/// <see cref="SymbolHelper.GetCrossAssemblyOriginKey"/>) giving the
/// <see cref="IrTypeOrigin"/> for every referenced type that belongs to a
/// transpilable assembly. Qualifying the key by assembly prevents two
/// referenced assemblies that expose types with identical stable full
/// names from silently clobbering each other's origin. Consumers should
/// use this registry only when they already have that stable key
/// available from frontend-produced metadata;
/// <see cref="IrNamedTypeRef"/> alone is not a direct lookup key — the
/// origin travels via <see cref="IrNamedTypeRef.Origin"/> when available.</param>
/// <param name="ExternalImports">Dictionary keyed by type name (both source
/// and emitted) giving the <see cref="IrExternalImport"/> to emit for
/// <c>[Import]</c>-annotated types.</param>
/// <param name="BclExports">Dictionary keyed by BCL identifier (e.g.,
/// <c>"decimal"</c>) giving the <see cref="IrBclExport"/> the target should
/// substitute.</param>
/// <param name="AssembliesNeedingEmitPackage">Set of names of referenced assemblies
/// whose types are transpiled but cannot be imported: <c>[TranspileAssembly]</c> without
/// <c>[EmitPackage]</c> for the active target, or types marked <c>[Transpile]</c> without
/// <c>[TranspileAssembly]</c>. The TypeScript target reports <c>MS0007</c> for a
/// reference to one of these that is left in a module it emits.</param>
/// <param name="Diagnostics">Diagnostics raised during extraction (e.g.,
/// conflicts in <c>[EmitInFile]</c> groupings, malformed
/// <c>[Import]</c> attributes).</param>
/// <param name="LocalRootNamespace">Root namespace stripped from per-type
/// namespaces when laying generated files out on disk. An empty string means
/// "no stripping" — the full namespace becomes the output path. Under the
/// full-namespace layout policy (D1, spec 005 / ADR-0025) the TypeScript
/// target leaves this empty so a type's path is a pure function of its own
/// namespace and never shifts when sibling types are added or removed. A
/// target that wants stripped, shorter paths may populate this with a stable
/// per-assembly root instead.</param>
/// <param name="DeclarativeMethodMappings">Index of
/// <c>[MapMethod]</c> entries keyed by
/// (<see cref="SymbolHelper.GetStableFullName"/> of the declaring type,
/// method name). Multiple entries per key are allowed when
/// <see cref="DeclarativeMappingEntry.WhenArg0StringEquals"/> discriminates
/// between literal-argument shapes.</param>
/// <param name="DeclarativePropertyMappings">Index of
/// <c>[MapProperty]</c> entries keyed the same way as
/// <paramref name="DeclarativeMethodMappings"/>. Property mappings don't
/// use literal-argument filters so storage is single-entry-per-key.</param>
/// <param name="ChainMethodsByWrapper">Per-wrapper set of JS method names
/// used to recognize "already wrapped" receivers when a mapping with a
/// <see cref="DeclarativeMappingEntry.WrapReceiver"/> spec is about to be
/// expanded — if the receiver is a call whose callee property matches one
/// of the names, no re-wrapping is needed. Appended at the end with
/// nullable defaults so adding new IR state cannot shift downstream
/// positional arguments.</param>
/// <param name="TypeNamesBySymbol">Dictionary keyed by the
/// assembly-qualified stable full name
/// (<see cref="SymbolHelper.GetCrossAssemblyOriginKey"/>) giving the
/// target-facing emitted name for every transpilable type, every nested
/// transpilable type, and every <c>[Import]</c>-annotated type the
/// frontend surfaced — resolved once via the active
/// <see cref="Annotations.TargetLanguage"/>. Backends consult this
/// dictionary instead of re-reading <c>[Name(target, …)]</c> themselves,
/// so per-target naming policy stays co-located with the rest of the
/// extraction pass. Qualifying by assembly prevents two referenced
/// assemblies that expose types with identical stable full names from
/// silently overwriting each other's override.</param>
/// <param name="GuardableTypeKeys">Set of assembly-qualified stable full
/// names (same shape as <paramref name="TypeNamesBySymbol"/> keys) for
/// every transpilable type carrying <c>[GenerateGuard]</c>. Backends pair
/// this with their own guard-naming convention (TypeScript: <c>is{Name}</c>)
/// so each target owns the prefix but the set of guardable types stays
/// source-truth. Current-assembly, top-level only — matches the scope
/// <c>TypeTransformer</c> used inline.</param>
/// <param name="TranspilableTypes">Dictionary of
/// <see cref="IrTranspilableTypeRef"/> entries keyed by bare identifier —
/// both the C# source name and, when it differs, the per-target
/// <c>[Name(target, …)]</c> alias. Lets the backend resolve an identifier
/// walked out of the generated target AST (import collector, guard
/// builder) into emit metadata without going back to the Roslyn symbol
/// table. Current-assembly top-level transpilable types only, with the
/// synthetic C# 9+ top-level <c>Program</c> type included under
/// <c>[assembly: TranspileAssembly]</c>. Appended with a nullable default
/// so adding the projection cannot shift downstream positional
/// arguments.</param>
/// <param name="TranspilableTypeEntries">Ordered list of every
/// current-assembly top-level transpilable type the backend should
/// emit. Replaces the target-side syntax-tree walk
/// (<c>TypeTransformer.DiscoverTranspilableTypes</c>) so discovery and
/// order stay frontend-owned. Each entry carries the Roslyn
/// <see cref="IrTranspilableTypeEntry.Symbol"/> (needed by per-type
/// bridges and nested-type walking) plus the synthetic-Program flag so
/// the target can route top-level-statement emission without a separate
/// symbol comparison.</param>
/// <param name="EntryPoint">Top-level-statement entry-point metadata
/// when the current assembly declares <c>[assembly: TranspileAssembly]</c>
/// and contains C# 9+ global statements; <c>null</c> otherwise.
/// Backends pair this with the <c>IsSyntheticProgram</c> flag on
/// <see cref="TranspilableTypeEntries"/> to route the containing type's
/// emission through top-level-statement rendering instead of the
/// regular class path.</param>
/// <param name="PackageSubpathRoot">Validated <c>[EmitPackage(SubpathRoot = …)]</c>
/// for the target; <see cref="Compiler.PackageSubpathRoot.None"/> (the default) when omitted or invalid. Backends that publish
/// package subpaths strip this namespace prefix from them (spec 008).</param>
/// <param name="UnemittedTypes">Map of bare TypeScript names of unemitted
/// types (file-local or non-public friend-package types that never emit or
/// export in output, excluding any colliding transpilable/imported/JS-global
/// names) for backend MS0002 backstop checks.</param>
public sealed record IrCompilation(
    string AssemblyName,
    string? PackageName,
    bool AssemblyWideTranspile,
    IReadOnlyList<IrModule> Modules,
    IReadOnlyList<IrModule> ReferencedModules,
    IReadOnlyDictionary<string, IrTypeOrigin> CrossAssemblyOrigins,
    IReadOnlyDictionary<string, IrExternalImport> ExternalImports,
    IReadOnlyDictionary<string, IrBclExport> BclExports,
    IReadOnlySet<string> AssembliesNeedingEmitPackage,
    IReadOnlyList<MetanoDiagnostic> Diagnostics,
    string LocalRootNamespace = "",
    IReadOnlyDictionary<
        (string DeclaringTypeFullName, string MemberName),
        IReadOnlyList<DeclarativeMappingEntry>
    >? DeclarativeMethodMappings = null,
    IReadOnlyDictionary<
        (string DeclaringTypeFullName, string MemberName),
        DeclarativeMappingEntry
    >? DeclarativePropertyMappings = null,
    IReadOnlyDictionary<string, IReadOnlySet<string>>? ChainMethodsByWrapper = null,
    IReadOnlyDictionary<string, string>? TypeNamesBySymbol = null,
    IReadOnlySet<string>? GuardableTypeKeys = null,
    IReadOnlyDictionary<string, IrTranspilableTypeRef>? TranspilableTypes = null,
    IReadOnlyList<IrTranspilableTypeEntry>? TranspilableTypeEntries = null,
    IrEntryPointInfo? EntryPoint = null,
    PackageSubpathRoot PackageSubpathRoot = default,
    IReadOnlyDictionary<string, IrUnemittedType>? UnemittedTypes = null
)
{
    /// <summary>
    /// Every runtime question the transpilable types' code asks (spec 011
    /// FR-027): type tests, <c>as</c>, explicit casts, <c>GetType()</c>,
    /// <c>typeof</c> and the parameter types of overload groups, in source
    /// order. A target computes from them which runtime type descriptors its
    /// output needs.
    /// </summary>
    public IReadOnlyList<IrRuntimeQuestion> RuntimeQuestions { get; init; } = [];

    /// <summary>
    /// Post-extraction fixpoint analysis of reified type parameters (spec 011
    /// FR-024, stage 011d). Disabled when the target does not support reified
    /// type parameters.
    /// </summary>
    public Analysis.ReifiedTypeAnalysisResult ReifiedTypeAnalysis { get; init; } =
        Analysis.ReifiedTypeParameterAnalysis.Disabled;

    /// <summary>
    /// The collection types a test, <c>as</c>, <c>GetType()</c> or <c>typeof</c> names
    /// (a dispatcher parameter, a cast and a construction do not read type arguments), by CLR definition name
    /// (<c>System.Collections.Generic.List`1</c>), so a target can decide which
    /// collection kinds carry their type arguments at runtime (spec 011
    /// FR-008).
    /// </summary>
    public IReadOnlySet<string> QuestionedCollectionTypes =>
        RuntimeQuestions
            .Where(question =>
                question.Kind
                    is IrRuntimeQuestionKind.Test
                        or IrRuntimeQuestionKind.As
                        or IrRuntimeQuestionKind.GetType
                        or IrRuntimeQuestionKind.TypeOf
            )
            .Select(question => question.Type.CollectionDefinitionName)
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
}

/// <summary>
/// Metadata for an unemitted user type (file-local or unexported friend-package
/// type) used by the TypeScript backend's emitted-AST <c>MS0002</c> backstop.
/// </summary>
public sealed record IrUnemittedType(string TsName, string CSharpName, string Message);
