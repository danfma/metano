using Metano.Compiler.IR;
using Metano.Compiler.TypeScript.Caching;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.TypeScript.Analysis;

/// <summary>
/// Which runtime type descriptors the TypeScript output declares (spec 011
/// FR-027, D29), computed once per transform by
/// <see cref="RuntimeTypeReachability"/> before any file group is lowered.
/// </summary>
internal sealed record RuntimeTypeReachabilityResult
{
    /// <summary>The types of this compilation whose descriptor is emitted.</summary>
    public required IReadOnlySet<SupertypeKey> Reached { get; init; }

    /// <summary>
    /// The <c>[PlainObject]</c> implementers of each reached interface, in
    /// declaration order (OD-8).
    /// </summary>
    public required IReadOnlyDictionary<
        SupertypeKey,
        IReadOnlyList<SupertypeKey>
    > PlainImplementers { get; init; }

    /// <summary>The collection definitions a runtime question names (FR-008, stage 011c).</summary>
    public required IReadOnlySet<string> QuestionedCollectionTypes { get; init; }

    /// <summary>
    /// The runtime collection classes whose constructions pass their type
    /// arguments (spec 011 FR-008, D31): the classes a test, <c>as</c>,
    /// <c>GetType()</c> or <c>typeof</c> names, and those implementing a
    /// questioned interface.
    /// </summary>
    public IReadOnlySet<IrCollectionKind> QuestionedCollectionClasses { get; init; } =
        new HashSet<IrCollectionKind>();

    /// <summary>
    /// The collection-interface tests that report <c>MS0001</c> because a type that
    /// is not a runtime collection (or a runtime class with another shape) can be
    /// the operand (W4-17, D31).
    /// </summary>
    public IReadOnlySet<CollectionTestKey> UnanswerableCollectionTests { get; init; } =
        new HashSet<CollectionTestKey>();

    /// <summary>
    /// The types whose synthesized structural guard the compilation emits: the
    /// <c>[PlainObject]</c> types a runtime test recognizes by it (FR-020) and,
    /// once the transform merges them, the structural JSON variants (spec 009
    /// FR-019). The bridge renders no other synthesized guard.
    /// </summary>
    public required IReadOnlySet<SupertypeKey> GuardedPlainObjects { get; init; }

    /// <summary>
    /// The <c>[PlainObject]</c> types whose <c>GetType()</c> folds to their
    /// descriptor: no other plain object derives from them (FR-020).
    /// </summary>
    public required IReadOnlySet<SupertypeKey> FoldedPlainObjects { get; init; }

    /// <summary>
    /// The <c>[PlainObject]</c> implementers this compilation declares for a
    /// tested interface of a referenced library, which the test site augments
    /// the library descriptor with (<c>withImplementers</c>, FR-019).
    /// </summary>
    public required IReadOnlyDictionary<
        SupertypeKey,
        IReadOnlyList<SupertypeKey>
    > LibraryPlainImplementers { get; init; }

    /// <summary>
    /// Whether every class lists every describable interface it implements, not only the
    /// reached ones: a library's classes (its consumers test them against interfaces this
    /// compilation never reaches) and an assembly that forces every descriptor.
    /// </summary>
    public bool ListsAllInterfaces { get; init; }

    /// <summary>
    /// Whether the compilation may read a class descriptor (<c>typeof</c>, <c>GetType()</c>,
    /// <c>default(T)</c> on a value type, reified type/base arguments, or collection type
    /// descriptors): when false, no code in the compilation reads <c>Class$runtimeType.ctor</c>,
    /// so static-initializer TDZ <c>$class</c> guards can be skipped unless the class exposes its
    /// own descriptor through a link or constructor self-registration.
    /// </summary>
    public bool ReadsClassDescriptors { get; init; }

    /// <summary>
    /// Whether every class whose CLR full name differs from its TypeScript name states it
    /// (<c>static readonly $typeName</c>), not only the reached ones: a compilation that
    /// casts (a failed cast names the class of the value, which no question names) and a
    /// library (its consumers cast to its classes). A program that casts nothing pays nothing
    /// (NFR-002).
    /// </summary>
    public bool ListsTypeNames { get; init; }

    /// <summary>
    /// Whether the compilation is an <c>[EmitPackage]</c> library: its unquestioned classes stay
    /// unlinked and unregistered unless it asks <c>GetType()</c> itself, while classes reached
    /// explicitly by a runtime question or <c>[EmitRuntimeType]</c> still link or self-register
    /// so downstream libraries can inspect them.
    /// </summary>
    public bool IsLibrary { get; init; }

    /// <summary>
    /// Whether the compilation asks <c>GetType()</c> of a value whose type it cannot fold. When
    /// true, every reached class links to its descriptor (<c>static get $runtimeType()</c>) or,
    /// when concrete and derived from a library class, self-registers in its constructor, and
    /// referenced library classes register via <c>$registerRuntimeTypes</c>; when false, a
    /// compilation keeps only program non-exceptions and explicitly questioned or
    /// <c>[EmitRuntimeType]</c> classes active.
    /// </summary>
    public bool AsksRuntimeTypeOfValues { get; init; }

    /// <summary>
    /// The types reached by a runtime question or <c>[EmitRuntimeType]</c> before closure:
    /// used to link or self-register explicitly asked exceptions and library classes even when
    /// the declaring compilation does not call <c>GetType()</c> itself.
    /// </summary>
    public IReadOnlySet<SupertypeKey> Questioned { get; init; } = new HashSet<SupertypeKey>();

    /// <summary>
    /// The reached classes of this compilation, in reached order: the ones a compilation that
    /// asks <c>GetType()</c> links to their descriptors (or, when concrete and derived from a
    /// library class, self-registers in their constructors).
    /// </summary>
    public IReadOnlyList<INamedTypeSymbol> ReachedClasses { get; init; } = [];

    /// <summary>
    /// The public classes of the referenced <c>[TranspileAssembly]</c> libraries that have a
    /// descriptor, when the compilation asks <c>GetType()</c> of a value: it registers them
    /// in <c>$registerRuntimeTypes</c> where it asks, as library classes carry no link of their own.
    /// </summary>
    public IReadOnlyList<INamedTypeSymbol> LibraryClasses { get; init; } = [];

    /// <summary>
    /// The named types a <c>typeof</c> names that have no descriptor in
    /// TypeScript (reported as <c>MS0001</c> by the analysis).
    /// </summary>
    public required IReadOnlySet<SupertypeKey> Undescribable { get; init; }

    /// <summary>
    /// Whether enum boxing conversions box (spec 011 FR-050): the assembly does
    /// not carry <c>[assembly: DisableBoxing]</c>. Type questions on a value that
    /// can hold a box then test for one.
    /// </summary>
    public bool BoxingEnabled { get; init; }

    /// <summary>
    /// Whether the compilation boxes at least one value (a boxing conversion of
    /// an enum with a descriptor, boxing on): the gate of the interop
    /// <c>unbox</c> (FR-051).
    /// </summary>
    public bool HasBoxingConversion { get; init; }

    /// <summary>Whether interop boundaries unbox (FR-051).</summary>
    public bool UnboxesAtInterop => BoxingEnabled && HasBoxingConversion;

    /// <summary>A result that reaches nothing.</summary>
    public static RuntimeTypeReachabilityResult Empty { get; } =
        new()
        {
            Reached = new HashSet<SupertypeKey>(),
            GuardedPlainObjects = new HashSet<SupertypeKey>(),
            FoldedPlainObjects = new HashSet<SupertypeKey>(),
            LibraryPlainImplementers = new Dictionary<SupertypeKey, IReadOnlyList<SupertypeKey>>(),
            PlainImplementers = new Dictionary<SupertypeKey, IReadOnlyList<SupertypeKey>>(),
            QuestionedCollectionTypes = new HashSet<string>(StringComparer.Ordinal),
            Undescribable = new HashSet<SupertypeKey>(),
        };

    /// <summary>
    /// A result for code that renders no output (an ambiguity analysis asking
    /// whether a type has a check at all): it reaches every type, so it never
    /// fails the drift assertion. Never a group's result.
    /// </summary>
    public static RuntimeTypeReachabilityResult Unchecked { get; } =
        Empty with
        {
            ReachesEverything = true,
        };

    /// <summary>Whether every type counts as reached (<see cref="Unchecked"/>).</summary>
    private bool ReachesEverything { get; init; }

    /// <summary>Whether this is <see cref="Unchecked"/>.</summary>
    public bool IsUnchecked => ReachesEverything;

    /// <summary>Whether a construction of <paramref name="kind"/> carries its type arguments.</summary>
    public bool AsksAbout(IrCollectionKind kind) =>
        ReachesEverything || QuestionedCollectionClasses.Contains(kind);

    /// <summary>Whether the test of <paramref name="tested"/> reports MS0001.</summary>
    public bool IsUnanswerable(IrCollectionKind tested, IrTypeRef? operand) =>
        UnanswerableCollectionTests.Contains(CollectionTestKey.From(tested, OperandKey(operand)));

    private static string OperandKey(IrTypeRef? operand) =>
        operand switch
        {
            IrNullableTypeRef nullable => OperandKey(nullable.Inner),
            IrArrayTypeRef => CollectionTestKey.ArrayOperand,
            IrCollectionTypeRef collection => CollectionTestKey.OperandOfCollection(
                collection.Kind
            ),
            _ => CollectionTestKey.OpenOperand,
        };

    /// <summary>Whether the descriptor of <paramref name="key"/> is emitted.</summary>
    public bool Reaches(SupertypeKey key) => ReachesEverything || Reached.Contains(key);

    /// <summary>
    /// The hash of the whole result, which every group-cache key folds in: a
    /// change anywhere (a type newly reached, an implementer order, an interface a
    /// test names) re-transforms every group.
    /// </summary>
    public string Fingerprint() =>
        FileMetadataExtractor.Sha256(
            string.Join(
                "\n",
                [
                    .. Reached
                        .Select(key => $"reached:{Display(key)}")
                        .Order(StringComparer.Ordinal),
                    .. Questioned
                        .Select(key => $"questioned-type:{Display(key)}")
                        .Order(StringComparer.Ordinal),
                    .. PlainImplementers
                        .Select(entry =>
                            $"plain:{Display(entry.Key)}={string.Join(",", entry.Value.Select(Display))}"
                        )
                        .Order(StringComparer.Ordinal),
                    .. GuardedPlainObjects
                        .Select(key => $"guarded:{Display(key)}")
                        .Order(StringComparer.Ordinal),
                    .. FoldedPlainObjects
                        .Select(key => $"folded:{Display(key)}")
                        .Order(StringComparer.Ordinal),
                    .. LibraryPlainImplementers
                        .Select(entry =>
                            $"library:{Display(entry.Key)}={string.Join(",", entry.Value.Select(Display))}"
                        )
                        .Order(StringComparer.Ordinal),
                    .. QuestionedCollectionTypes
                        .Select(name => $"collection:{name}")
                        .Order(StringComparer.Ordinal),
                    .. QuestionedCollectionClasses
                        .Select(kind => $"questioned:{kind}")
                        .Order(StringComparer.Ordinal),
                    .. UnanswerableCollectionTests
                        .Select(key => $"unanswerable:{key}")
                        .Order(StringComparer.Ordinal),
                    .. LibraryClasses
                        .Select(type =>
                            $"library-class:{Display(RuntimeTypeReachability.KeyOf(type))}"
                        )
                        .Order(StringComparer.Ordinal),
                    .. ReachedClasses
                        .Select(type =>
                            $"reached-class:{Display(RuntimeTypeReachability.KeyOf(type))}"
                        )
                        .Order(StringComparer.Ordinal),
                    $"library:{IsLibrary}",
                    $"reads-class-descriptors:{ReadsClassDescriptors}",
                    $"type-names:{ListsTypeNames}",
                    .. Undescribable
                        .Select(key => $"undescribable:{Display(key)}")
                        .Order(StringComparer.Ordinal),
                    $"lists-all:{ListsAllInterfaces}",
                    $"asks-values:{AsksRuntimeTypeOfValues}",
                    $"boxing:{BoxingEnabled}",
                    $"boxes:{HasBoxingConversion}",
                ]
            )
        );

    private static string Display(SupertypeKey key) => $"{key.Namespace}.{key.Name}";
}
