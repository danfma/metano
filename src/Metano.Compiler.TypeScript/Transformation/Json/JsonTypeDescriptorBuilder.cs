using Metano.Annotations;
using Metano.Compiler.Analysis;
using Metano.Compiler.Extraction;
using Metano.Compiler.IR;
using Metano.Compiler.TypeScript.AST;
using Metano.Compiler.TypeScript.Bridge;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.TypeScript.Transformation.Json;

/// <summary>
/// Builds the runtime <c>TypeDescriptor</c> object literal of a C# type, the
/// same for a property and for a value root (FR-030). Nested descriptors
/// (nullable inner, element, key, value) recurse through
/// <see cref="JsonTypeClassifier"/>, and every <c>ref</c> names its target
/// getter through <see cref="JsonTypeInfoNames"/>. When the context reads
/// numbers from strings, a numeric <c>primitive</c> also names its CLR type
/// (<c>numberType</c>, FR-048 item 4).
/// </summary>
internal sealed class JsonTypeDescriptorBuilder(
    TypeScriptTransformContext context,
    JsonTypeInfoNames names,
    JsonContextReadOptions readOptions
)
{
    /// <summary>The underlying type of an enum that declares none, which the runtime assumes.</summary>
    private const string DefaultEnumNumberType = "System.Int32";

    private readonly TypeScriptTransformContext _context = context;
    private readonly JsonTypeInfoNames _names = names;
    private readonly JsonContextReadOptions _readOptions = readOptions;

    /// <summary>The descriptor of <paramref name="type"/>, classified first.</summary>
    public TsObjectLiteral Build(ITypeSymbol type) =>
        Build(type, JsonTypeClassifier.Classify(type));

    /// <summary>
    /// Dispatches to the per-kind descriptor builder. Compiler-enforced
    /// exhaustiveness: a new <see cref="JsonPropertyKind"/> value will
    /// fail to build if no arm is added here.
    /// </summary>
    public TsObjectLiteral Build(ITypeSymbol type, JsonPropertyKind kind) =>
        kind switch
        {
            JsonPropertyKind.Nullable => BuildNullableDescriptor(type),
            JsonPropertyKind.Array => BuildElementDescriptor(
                kind,
                JsonTypeClassifier.ElementTypeOf(type)
            ),
            JsonPropertyKind.HashSet => BuildCollectionDescriptor(
                type,
                kind,
                JsonTypeClassifier.SetElementTypeOf(type)
            ),
            JsonPropertyKind.List or JsonPropertyKind.Queue or JsonPropertyKind.Stack =>
                BuildCollectionDescriptor(type, kind, JsonTypeClassifier.ElementTypeOf(type)),
            JsonPropertyKind.Dictionary => BuildDictionaryDescriptor(type),
            JsonPropertyKind.Temporal => BuildTemporalDescriptor(type),
            JsonPropertyKind.Branded => BuildBrandedDescriptor(type),
            JsonPropertyKind.Enum or JsonPropertyKind.NumericEnum => BuildEnumValuesDescriptor(
                type,
                kind
            ),
            JsonPropertyKind.Ref => BuildRefDescriptor(type),
            JsonPropertyKind.Primitive => BuildPrimitiveDescriptor(type),
            JsonPropertyKind.Int64 => BuildInt64Descriptor(type),
            JsonPropertyKind.Decimal => BuildDecimalDescriptor((INamedTypeSymbol)type),
            JsonPropertyKind.Bytes => BuildBareKindDescriptor(JsonPropertyKind.Bytes),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown kind."),
        };

    /// <summary>
    /// The lazy link to the spec of <paramref name="type"/>,
    /// <c>() =&gt; this.&lt;getter&gt;</c>: getters reference each other, so
    /// every link to another spec is a thunk.
    /// </summary>
    public TsArrowFunction BuildSpecLink(ITypeSymbol type) =>
        new(
            [],
            [
                new TsReturnStatement(
                    new TsPropertyAccess(new TsIdentifier("this"), _names.GetterOf(type))
                ),
            ]
        );

    /// <summary>
    /// Wire-format string for the runtime <c>TypeDescriptor.kind</c>
    /// field. Kept as a single-source-of-truth mapping so the on-disk
    /// shape can never drift from the enum.
    /// </summary>
    private static string GetWireKind(JsonPropertyKind kind) =>
        kind switch
        {
            JsonPropertyKind.Primitive => "primitive",
            JsonPropertyKind.Int64 => "int64",
            JsonPropertyKind.Nullable => "nullable",
            JsonPropertyKind.Branded => "branded",
            JsonPropertyKind.Decimal => "decimal",
            JsonPropertyKind.Bytes => "bytes",
            JsonPropertyKind.Temporal => "temporal",
            JsonPropertyKind.Dictionary => "dictionary",
            JsonPropertyKind.HashSet => "hashSet",
            JsonPropertyKind.List => "list",
            JsonPropertyKind.Queue => "queue",
            JsonPropertyKind.Stack => "stack",
            JsonPropertyKind.Array => "array",
            JsonPropertyKind.Enum => "enum",
            JsonPropertyKind.NumericEnum => "numericEnum",
            JsonPropertyKind.Ref => "ref",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown kind."),
        };

    private static TsObjectProperty KindProperty(JsonPropertyKind kind) =>
        new("kind", new TsStringLiteral(GetWireKind(kind)));

    private TsObjectLiteral BuildNullableDescriptor(ITypeSymbol type) =>
        new([
            KindProperty(JsonPropertyKind.Nullable),
            new TsObjectProperty("inner", Build(JsonTypeClassifier.UnwrapNullable(type))),
        ]);

    /// <summary>An <c>array</c> or <c>hashSet</c> descriptor over its element.</summary>
    private TsObjectLiteral BuildElementDescriptor(
        JsonPropertyKind kind,
        ITypeSymbol elementType
    ) => new([KindProperty(kind), new TsObjectProperty("element", Build(elementType))]);

    /// <summary>
    /// A <c>list</c> / <c>hashSet</c> / <c>queue</c> / <c>stack</c> descriptor
    /// over its element, with the <c>create</c> closure that builds the
    /// runtime class from the read elements (spec 011 contracts/runtime-
    /// collections.md § JSON collection kinds), so <c>system/json</c> imports
    /// no collection class. A value-type collection (<c>ImmutableArray&lt;T&gt;</c>)
    /// also names its CLR <c>typeName</c>: System.Text.Json rejects JSON
    /// <c>null</c> for it, naming that type (measured on .NET 10, #713).
    /// </summary>
    private TsObjectLiteral BuildCollectionDescriptor(
        ITypeSymbol type,
        JsonPropertyKind kind,
        ITypeSymbol elementType
    )
    {
        var descriptor = new TsObjectLiteral([
            CollectionKindProperty(type, kind),
            new TsObjectProperty("element", Build(elementType)),
            new TsObjectProperty("create", CollectionCreateClosure(type, kind)),
        ]);

        return type.IsValueType
            ? WithStringProperty(descriptor, "typeName", ClrTypeName.Of(type))
            : descriptor;
    }

    private TsObjectLiteral BuildDictionaryDescriptor(ITypeSymbol type) =>
        new([
            CollectionKindProperty(type, JsonPropertyKind.Dictionary),
            new TsObjectProperty("key", BuildKeyDescriptor(JsonTypeClassifier.KeyTypeOf(type))),
            new TsObjectProperty("value", Build(JsonTypeClassifier.ValueTypeOf(type))),
            new TsObjectProperty(
                "create",
                CollectionCreateClosure(type, JsonPropertyKind.Dictionary)
            ),
        ]);

    /// <summary>
    /// The <c>kind</c> of a collection descriptor: a stage 011h collection's
    /// own (<see cref="JsonStageHCollections"/>), else the shape's.
    /// </summary>
    private static TsObjectProperty CollectionKindProperty(
        ITypeSymbol type,
        JsonPropertyKind kind
    ) =>
        JsonStageHCollections.WireKindOf(type) is { } wireKind
            ? new TsObjectProperty("kind", new TsStringLiteral(wireKind))
            : KindProperty(kind);

    private TsArrowFunction CollectionCreateClosure(ITypeSymbol type, JsonPropertyKind kind) =>
        JsonStageHCollections.CreateClosureOf(type, WithTypeArguments) ?? CreateClosure(type, kind);

    /// <summary>
    /// <c>(items) =&gt; List.of(items)</c> and the other kinds' factories: a
    /// list takes ownership of the read array, a set and a queue add in
    /// document order, a stack pushes in array order, a dictionary assigns
    /// (the last of a repeated key wins), as System.Text.Json reads them.
    /// </summary>
    private TsArrowFunction CreateClosure(ITypeSymbol type, JsonPropertyKind kind)
    {
        var (collection, factory) = kind switch
        {
            JsonPropertyKind.List => (IrCollectionKind.List, "of"),
            JsonPropertyKind.HashSet => (IrCollectionKind.HashSet, "from"),
            JsonPropertyKind.Queue => (IrCollectionKind.Queue, "from"),
            JsonPropertyKind.Stack => (IrCollectionKind.Stack, "from"),
            JsonPropertyKind.Dictionary => (IrCollectionKind.Dictionary, "assign"),
            _ => throw new ArgumentOutOfRangeException(
                nameof(kind),
                kind,
                "Not a collection kind."
            ),
        };

        var parameter = kind is JsonPropertyKind.Dictionary ? "entries" : "items";

        return new TsArrowFunction(
            [new TsParameter(parameter, Type: null)],
            [
                new TsReturnStatement(
                    WithTypeArguments(
                        new TsCallExpression(
                            new TsPropertyAccess(
                                RuntimeCollections.ReferenceTo(collection),
                                factory
                            ),
                            [new TsIdentifier(parameter)]
                        ),
                        type,
                        collection
                    )
                ),
            ]
        );
    }

    /// <summary>
    /// The factory call with the collection's type-argument slot when the
    /// compilation asks a runtime question about its kind (spec 011 FR-008, D31). The
    /// slot is that of the concrete runtime class the factory builds
    /// (<paramref name="concrete"/>), whatever interface the property declares
    /// (<c>IReadOnlyList&lt;T&gt;</c> builds a <c>List</c>).
    /// </summary>
    private TsExpression WithTypeArguments(
        TsExpression factory,
        ITypeSymbol type,
        IrCollectionKind concrete
    ) =>
        IrTypeRefMapper.Map(type, target: TargetLanguage.TypeScript)
            is IrCollectionTypeRef collection
            ? CollectionTypeArgumentSlots.Append(
                factory,
                collection with
                {
                    Kind = concrete,
                },
                _context.RuntimeTypes,
                TsTypeParameterScope.Empty
            )
            : factory;

    /// <summary>
    /// A dictionary key's descriptor: the value descriptor of its type, plus
    /// what the runtime needs to parse the JSON property name into it the way
    /// System.Text.Json does (#479). A numeric key always names its
    /// <c>numberType</c>, whatever the context's read options, and so does a
    /// numeric enum key for its underlying type. The value descriptor names
    /// its CLR <c>typeName</c> itself (#471), which a rejected key name
    /// reports. A <c>string</c> key and any other key keep the value
    /// descriptor unchanged.
    /// </summary>
    private TsObjectLiteral BuildKeyDescriptor(ITypeSymbol keyType)
    {
        var kind = JsonTypeClassifier.Classify(keyType);

        if (kind is JsonPropertyKind.Int64)
            return BuildInt64Descriptor(keyType);

        var numberType = JsonTypeClassifier.NumberTypeNameOf(keyType);

        if (numberType is not null)
            return BuildNumberDescriptor(numberType);

        return WithEnumUnderlyingType(Build(keyType, kind), keyType, kind);
    }

    /// <summary>
    /// The <c>int64</c> descriptor of a <c>long</c> / <c>ulong</c>, or of a
    /// <c>[Branded]</c> type over one (which unwraps to it):
    /// <c>{ kind: "int64", numberType: … }</c> (spec 012 FR-050), whatever the
    /// context's read options. A dictionary key of a 64-bit type uses it too
    /// (FR-055).
    /// </summary>
    private TsObjectLiteral BuildInt64Descriptor(ITypeSymbol type)
    {
        var descriptor = WithStringProperty(
            BuildBareKindDescriptor(JsonPropertyKind.Int64),
            "numberType",
            JsonTypeClassifier.Int64NumberTypeNameOf(JsonTypeClassifier.UnwrapBranded(type))
        );

        // A [Branded] type keeps its companion factory (the valid
        // [JsonFactory] member when one exists) and its CLR typeName on the
        // int64 descriptor: the runtime calls create after the exact read,
        // as the branded converter does, so MS0034's honored factory stays
        // honored (added by the review of slice 012e, #450).
        if (type is INamedTypeSymbol branded && SymbolHelper.IsPrimitiveBackedBranded(branded))
        {
            var (factoryTypeName, member) = BrandedFactoryTarget(branded);

            descriptor = WithStringProperty(descriptor, "typeName", ClrTypeName.Of(type));
            descriptor = WithProperty(
                descriptor,
                "create",
                FactoryReferenceOf(factoryTypeName, member)
            );
        }

        return descriptor;
    }

    /// <summary>
    /// The companion factory as an expression: the Guid factory points at the
    /// runtime's <c>UUID</c> class — a helper reference, so the printer
    /// aliases it together with the import when a user declaration claims the
    /// name (#484); any other companion is an emitted module member reached
    /// by its plain name.
    /// </summary>
    private static TsExpression FactoryReferenceOf(string typeName, string member) =>
        new TsPropertyAccess(FactoryTargetOf(typeName), member);

    private static TsExpression FactoryTargetOf(string typeName) =>
        typeName is UuidRuntimeReference.Name
            ? UuidRuntimeReference.Value()
            : QualifiedReference(typeName);

    /// <summary>
    /// A temporal descriptor names its CLR <c>typeName</c>, which tells the
    /// runtime to read with System.Text.Json's own grammar and to report its
    /// conversion errors (#485). The <c>parse</c> of the mapped
    /// <c>Temporal</c> type is still emitted, but the runtime reads it only
    /// for a hand-written descriptor without <c>typeName</c> (#512).
    /// </summary>
    private TsObjectLiteral BuildTemporalDescriptor(ITypeSymbol type)
    {
        var typeName = JsonTsTypes.Map(_context, type) is TsNamedType namedTs
            ? namedTs.Name
            : "Temporal.PlainDateTime";

        return new TsObjectLiteral([
            KindProperty(JsonPropertyKind.Temporal),
            new TsObjectProperty("parse", new TsPropertyAccess(new TsIdentifier(typeName), "from")),
            new TsObjectProperty("typeName", new TsStringLiteral(ClrTypeName.Of(type))),
        ]);
    }

    /// <summary>
    /// System.Guid maps to the UUID branded type from metano-runtime. Other
    /// branded types come from user-defined <c>[Branded]</c> structs and use
    /// their TS type reference (qualified when nested). <c>create</c> is the
    /// companion's non-validating factory unless the type declares a valid
    /// <c>[JsonFactory]</c>, whose companion member the descriptor names
    /// instead (FR-021). The descriptor names its CLR <c>typeName</c>, which
    /// the runtime's conversion errors and JSON `null` rule report (#471,
    /// and the dictionary keys of #479).
    /// </summary>
    private TsObjectLiteral BuildBrandedDescriptor(ITypeSymbol type)
    {
        var (typeName, member) = BrandedFactoryTarget((INamedTypeSymbol)type);

        return new TsObjectLiteral([
            KindProperty(JsonPropertyKind.Branded),
            new TsObjectProperty("create", FactoryReferenceOf(typeName, member)),
            new TsObjectProperty("typeName", new TsStringLiteral(ClrTypeName.Of(type))),
        ]);
    }

    /// <summary>
    /// The companion a branded descriptor's <c>create</c> points at: the type
    /// reference and the member name. <c>System.Guid</c> is <c>UUID.create</c>;
    /// any other type uses its valid <c>[JsonFactory]</c>, else <c>create</c>.
    /// </summary>
    private (string TypeName, string Member) BrandedFactoryTarget(INamedTypeSymbol type)
    {
        if (JsonTypeClassifier.IsGuid(type))
        {
            return ("UUID", IrToTsBrandedBridge.CreateMember);
        }

        var factory = JsonBrandedFactoryResolver.Resolve(type);

        return (TypeReferenceName(type), factory?.TsName ?? IrToTsBrandedBridge.CreateMember);
    }

    /// <summary>
    /// The TS type reference of <paramref name="type"/>: the mapped type name,
    /// qualified for a nested type (<c>Outer.Inner</c>) as property types
    /// reference it.
    /// </summary>
    private string TypeReferenceName(INamedTypeSymbol type) =>
        JsonTsTypes.Map(_context, type) is TsNamedType namedTs
            ? namedTs.Name
            : _context.ResolveTsName(type);

    /// <summary>
    /// A possibly qualified type reference as an expression: <c>Episode.Title</c>
    /// is <c>Episode</c> accessed by <c>Title</c>, so the import collector sees
    /// the root binding as a value use instead of an unresolvable dotted name.
    /// </summary>
    private static TsExpression QualifiedReference(string name)
    {
        var segments = name.Split('.');

        return segments
            .Skip(1)
            .Aggregate<string, TsExpression>(new TsIdentifier(segments[0]), (target, segment) =>
                new TsPropertyAccess(target, segment)
            );
    }

    /// <summary>
    /// An enum descriptor: its TS enum object for the member values (reached like
    /// any type reference, so a nested enum reads <c>Outer.Kind</c>), plus the
    /// CLR <c>typeName</c> the runtime's conversion errors and JSON `null`
    /// rule name (#471, and the dictionary keys of #479). A key descriptor
    /// does not repeat it (<see cref="KeyDescriptorCarriesTypeName"/>).
    /// </summary>
    private TsObjectLiteral BuildEnumValuesDescriptor(ITypeSymbol type, JsonPropertyKind kind)
    {
        var values = QualifiedReference(TypeReferenceName((INamedTypeSymbol)type));

        var descriptor = new TsObjectLiteral([
            KindProperty(kind),
            new TsObjectProperty("values", values),
            new TsObjectProperty("typeName", new TsStringLiteral(ClrTypeName.Of(type))),
        ]);

        return
            kind == JsonPropertyKind.NumericEnum
            && NamedUnderlyingNumberTypeOf(type) is { } numberType
            ? WithStringProperty(descriptor, "numberType", numberType)
            : descriptor;
    }

    /// <summary>
    /// The underlying type a numeric enum's value descriptor names in every
    /// slot, or <c>null</c> for an <c>int</c> enum (the runtime's default): the
    /// runtime reads any integer of that type, declared or not, as System.Text.Json
    /// does (#369), and a 64-bit enum's <c>bigint</c> values go through the
    /// int64 path (#701).
    /// </summary>
    private static string? NamedUnderlyingNumberTypeOf(ITypeSymbol enumType) =>
        EnumUnderlyingNumberTypeOf(enumType) is { } numberType
        && numberType != DefaultEnumNumberType
            ? numberType
            : null;

    private TsObjectLiteral BuildRefDescriptor(ITypeSymbol type) =>
        new([
            KindProperty(JsonPropertyKind.Ref),
            new TsObjectProperty("spec", BuildSpecLink(type)),
        ]);

    /// <summary>
    /// <c>{ kind: "decimal", type: Decimal }</c>: the runtime builds the mapped
    /// decimal type (decimal.js <c>Decimal</c>) from the JSON number or text, as
    /// a temporal descriptor parses through its type. It names the CLR
    /// <c>typeName</c> for the conversion errors and the JSON `null` rule
    /// (#471).
    /// </summary>
    private TsObjectLiteral BuildDecimalDescriptor(INamedTypeSymbol type) =>
        new([
            KindProperty(JsonPropertyKind.Decimal),
            new TsObjectProperty("type", QualifiedReference(TypeReferenceName(type))),
            new TsObjectProperty("typeName", new TsStringLiteral(ClrTypeName.Of(type))),
        ]);

    /// <summary>
    /// <c>{ kind: "primitive" }</c>, plus what the runtime needs to read the
    /// type as System.Text.Json does (#471): <c>numberType</c> for a numeric
    /// type, whatever the context's read options (the grammar it names only
    /// applies when the context reads numbers from strings), and the CLR
    /// <c>typeName</c> for a <c>bool</c> or a <c>char</c>. A <c>string</c>
    /// (and a <c>Uri</c>, which maps to one) stays bare: a reference type
    /// reads <c>null</c>.
    /// </summary>
    private TsObjectLiteral BuildPrimitiveDescriptor(ITypeSymbol type)
    {
        var numberType = JsonTypeClassifier.NumberTypeNameOf(type);

        if (numberType is not null)
            return BuildNumberDescriptor(numberType);

        return type.SpecialType is SpecialType.System_Boolean or SpecialType.System_Char
            ? WithStringProperty(
                BuildBareKindDescriptor(JsonPropertyKind.Primitive),
                "typeName",
                ClrTypeName.Of(type)
            )
            : BuildBareKindDescriptor(JsonPropertyKind.Primitive);
    }

    /// <summary><c>{ kind: "primitive", numberType: "System.Int32" }</c>.</summary>
    private static TsObjectLiteral BuildNumberDescriptor(string numberType) =>
        WithStringProperty(
            BuildBareKindDescriptor(JsonPropertyKind.Primitive),
            "numberType",
            numberType
        );

    /// <summary>
    /// Builds a kind-only descriptor for leaf wire kinds with no
    /// payload (primitive, bytes). The runtime <c>SerializerContext</c>
    /// reads the <c>kind</c> field and routes by it without further
    /// fields.
    /// </summary>
    private static TsObjectLiteral BuildBareKindDescriptor(JsonPropertyKind kind) =>
        new([KindProperty(kind)]);

    /// <summary>
    /// A numeric enum key also names its underlying type
    /// (<c>numberType: "System.Byte"</c>): System.Text.Json range-checks an
    /// integer key name by it (#479).
    /// </summary>
    private static TsObjectLiteral WithEnumUnderlyingType(
        TsObjectLiteral descriptor,
        ITypeSymbol keyType,
        JsonPropertyKind kind
    ) =>
        kind == JsonPropertyKind.NumericEnum
        // A value descriptor already names any underlying type but `int` (in
        // every slot, #369 / #701), so the key does not add it a second time.
        && NamedUnderlyingNumberTypeOf(keyType) is null
        && EnumUnderlyingNumberTypeOf(keyType) is { } numberType
            ? WithStringProperty(descriptor, "numberType", numberType)
            : descriptor;

    /// <summary>The CLR name of an enum's underlying integer type; <c>null</c> for any other type.</summary>
    private static string? EnumUnderlyingNumberTypeOf(ITypeSymbol type) =>
        type is INamedTypeSymbol { EnumUnderlyingType: { } underlying }
            ? JsonTypeClassifier.NumberTypeNameOf(underlying)
            : null;

    /// <summary><paramref name="descriptor"/> with one more string-valued property.</summary>
    private static TsObjectLiteral WithStringProperty(
        TsObjectLiteral descriptor,
        string name,
        string value
    ) => new([.. descriptor.Properties, new TsObjectProperty(name, new TsStringLiteral(value))]);

    /// <summary><paramref name="descriptor"/> with one more expression-valued property.</summary>
    private static TsObjectLiteral WithProperty(
        TsObjectLiteral descriptor,
        string name,
        TsExpression value
    ) => new([.. descriptor.Properties, new TsObjectProperty(name, value)]);
}
