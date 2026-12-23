using System.Globalization;
using Metano.Compiler.IR;
using Metano.Compiler.TypeScript.Analysis;
using Metano.Compiler.TypeScript.AST;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// The TypeScript spelling of a runtime type descriptor read (spec 011
/// FR-018–FR-025): <c>X$runtimeType</c> for a class, an interface or an enum (an export of
/// the type's own module), <c>E.$runtimeType</c> for a runtime exception (a static getter
/// of the runtime's own class), <c>Int32Type</c> and the other <c>metano-runtime</c>
/// constants for the primitives, <c>specialize&lt;C&lt;number&gt;&gt;(C$runtimeType, [...])</c>
/// for a closed generic class. Every read of a descriptor this compilation declares is checked
/// against the reached set the caller passes (the file group's
/// <see cref="IrToTsBridgeContext.RuntimeTypes"/>): a read outside it is an
/// internal error, so a drift between the reachability phase
/// and the bridges fails loudly instead of emitting a reference to a getter or
/// an export that does not exist (D29).
/// </summary>
internal static class IrToTsRuntimeTypeReferences
{
    /// <summary>
    /// The static getter a runtime class (an exception, a collection) declares its descriptor
    /// on; a transpiled class has an export instead (<see cref="ExportSuffix"/>).
    /// </summary>
    public const string GetterName = "$runtimeType";

    /// <summary>The suffix of a class, interface or enum descriptor's export.</summary>
    public const string ExportSuffix = "$runtimeType";

    private const string SpecializeName = "specialize";
    private const string ClassTypeName = "ClassType";
    private const string InterfaceTypeName = "InterfaceType";

    /// <summary>
    /// The descriptor of <paramref name="type"/>, or <c>null</c> when it has none
    /// (a <c>[PlainObject]</c>, a branded wrapper, a type the analysis reported
    /// as undescribable). <paramref name="site"/> names the construct for the
    /// drift error; <paramref name="reachability"/> is the reached set every
    /// read is checked against (<see cref="RuntimeTypeReachabilityResult.Empty"/>
    /// outside a transform).
    /// </summary>
    public static TsExpression? Of(
        IrTypeRef type,
        string site,
        RuntimeTypeReachabilityResult reachability,
        TsTypeParameterScope scope
    ) =>
        type switch
        {
            _ when type.IsObject => new TsRuntimeHelperReference("ObjectType"),
            IrTypeParameterRef tp => TypeParameterTsResolver.Resolve(tp, scope),
            IrNullableTypeRef { Inner: var inner } => Of(inner, site, reachability, scope)
                is { } innerDescriptor
                ? IsNullableOfItsOwn(inner)
                    ? Helper("nullableType", innerDescriptor)
                    : innerDescriptor
                : null,
            IrPrimitiveTypeRef primitive => TsRuntimePrimitive.Of(
                primitive.Primitive,
                primitive.ExactKind
            )
                is { } runtime
                ? new TsRuntimeHelperReference(runtime.Descriptor)
                : null,
            IrArrayTypeRef => new TsRuntimeHelperReference("ArrayType"),
            IrCollectionTypeRef collection => CollectionDescriptor(
                collection,
                site,
                reachability,
                scope
            ),
            IrFunctionTypeRef => new TsRuntimeHelperReference("DelegateType"),
            IrNamedTypeRef named => NamedDescriptor(named, site, reachability, scope),
            _ => null,
        };

    /// <summary>
    /// <paramref name="descriptor"/> without the closed types it states or is asserted
    /// to (#910), for the positions that hold any type: a C# <c>System.Type</c> value
    /// (<c>typeof</c>, <c>GetType()</c>), where TypeScript rejects a comparison of two
    /// closed descriptors as having no overlap (TS2367), and a descriptor literal's
    /// interface list. Applied to what <see cref="Of"/> builds rather than threaded
    /// through it, so every new <c>System.Type</c> value or interface list calls it.
    /// </summary>
    public static TsExpression WithoutClosedTypes(TsExpression descriptor) =>
        descriptor switch
        {
            TsCastExpression
            {
                Type: TsNamedType { Name: ClassTypeName or InterfaceTypeName }
            } cast => cast.Expression,
            TsCallExpression call => call with
            {
                Arguments = [.. call.Arguments.Select(WithoutClosedTypes)],
                TypeArguments = IsSpecialization(call) ? null : call.TypeArguments,
            },
            TsArrayLiteral array => new TsArrayLiteral([
                .. array.Elements.Select(WithoutClosedTypes),
            ]),
            _ => descriptor,
        };

    /// <summary>
    /// <c>listType(Int32Type)</c>: the collection factory of the kind over its
    /// arguments' descriptors, a type argument with none reading <c>UnknownType</c>.
    /// <c>null</c> for a kind with no factory (a dictionary view).
    /// </summary>
    private static TsExpression? CollectionDescriptor(
        IrCollectionTypeRef collection,
        string site,
        RuntimeTypeReachabilityResult reachability,
        TsTypeParameterScope scope
    ) =>
        RuntimeCollections.DescriptorFactoryOf(collection.Kind) is { } factory
            ? new TsCallExpression(
                factory,
                [
                    .. collection.TypeArguments.Select(argument =>
                        SlotArgumentOf(argument, site, reachability, scope)
                    ),
                ]
            )
            : null;

    /// <summary>
    /// The descriptor of a named type; a type argument with no descriptor
    /// specializes to the <c>UnknownType</c> wildcard.
    /// </summary>
    private static TsExpression? NamedDescriptor(
        IrNamedTypeRef named,
        string site,
        RuntimeTypeReachabilityResult reachability,
        TsTypeParameterScope scope
    )
    {
        if (named.Semantics?.Kind is IrNamedTypeKind.Delegate)
            return new TsRuntimeHelperReference("DelegateType");

        if (BclExceptionClasses.IsBclException(named))
            return IrToTsTypeMapper.ExceptionClasses.IsMapped(named)
                ? new TsPropertyAccess(
                    IrToTsTypeMapper.ExceptionClasses.ClassOf(named).ValueReference(),
                    GetterName
                )
                : null;

        if (!IsDescribable(named, reachability))
            return null;

        AssertReached(named, site, reachability);

        return named.Semantics switch
        {
            { IsPlainObject: true }
            or {
                Kind: IrNamedTypeKind.Interface
                    or IrNamedTypeKind.NumericEnum
                    or IrNamedTypeKind.StringEnum,
            } => ExportedDescriptorOf(named, reachability, scope),
            _ => Specialized(named, site, reachability, scope),
        };
    }

    /// <summary>
    /// The export of an interface or enum descriptor; a generic interface's, or one
    /// nested in generic types, is asserted to its closed type.
    /// </summary>
    private static TsExpression ExportedDescriptorOf(
        IrNamedTypeRef named,
        RuntimeTypeReachabilityResult reachability,
        TsTypeParameterScope scope
    )
    {
        var export = ExportReference(named);

        return IsGenericInterface(named)
            ? Asserted(export, InterfaceTypeName, ClosedTypeOf(named, reachability, scope))
            : export;
    }

    /// <summary>
    /// <c>specialize&lt;C&lt;number&gt;&gt;(C$runtimeType, [...])</c> over every type
    /// argument the class's declaration binds: a class nested in generic types takes
    /// theirs first (#436), and so does its descriptor (#915). A class with no type
    /// parameters of its own reads the open descriptor, the one its instances report:
    /// its construction takes no type arguments, and neither does its zero value.
    /// TypeScript cannot derive the closed type from the open descriptor, so the call
    /// states it, and the open read of a class nested in generic types is asserted to it
    /// (#910).
    /// </summary>
    private static TsExpression Specialized(
        IrNamedTypeRef named,
        string site,
        RuntimeTypeReachabilityResult reachability,
        TsTypeParameterScope scope
    )
    {
        var open = OpenClassDescriptorOf(named);
        var typeArguments = IrToTsTypeMapper.AllTypeArgumentsOf(named);

        if (typeArguments.Count == 0)
            return open;

        var closedType = ClosedTypeOf(named, reachability, scope);

        if (!HasOwnTypeArguments(named))
            return Asserted(open, ClassTypeName, closedType);

        var descriptors = typeArguments
            .Select(argument => ArgumentOf(argument, site, reachability, scope))
            .ToList();

        return Helper(SpecializeName, open, new TsArrayLiteral(descriptors)) with
        {
            TypeArguments = [closedType],
        };
    }

    private static TsType ClosedTypeOf(
        IrNamedTypeRef named,
        RuntimeTypeReachabilityResult reachability,
        TsTypeParameterScope scope
    ) =>
        IrToTsTypeMapper.Map(
            named,
            new ClosedDescriptorTypeOverrides(reachability, scope, IrToTsTypeMapper.BclOverrides)
        );

    /// <summary>
    /// <c>X$runtimeType as InterfaceType&lt;X&lt;number&gt;&gt;</c>: an open descriptor,
    /// read unchanged, typed as the closed type.
    /// </summary>
    private static TsCastExpression Asserted(
        TsExpression open,
        string descriptorType,
        TsType closedType
    ) =>
        new(
            open,
            new TsNamedType(descriptorType, [closedType], RuntimeHelperBinding: descriptorType)
        );

    private static bool IsGenericInterface(IrNamedTypeRef named) =>
        named.Semantics is { Kind: IrNamedTypeKind.Interface }
        && IrToTsTypeMapper.AllTypeArgumentsOf(named).Count > 0;

    private static bool IsSpecialization(TsCallExpression call) =>
        call.Callee is TsRuntimeHelperReference { Name: SpecializeName };

    /// <summary>
    /// Whether the class has type parameters of its own. A nested type with none reads its
    /// open descriptor, even inside generic containers (runtime-types contract,
    /// "Compatibility").
    /// </summary>
    private static bool HasOwnTypeArguments(IrNamedTypeRef named) =>
        named.TypeArguments is { Count: > 0 };

    /// <summary>
    /// <paramref name="allTypeArguments"/> past the type arguments of the generic types a
    /// class is nested in (<paramref name="containerArity"/> of them, which come first in
    /// its descriptor's type arguments, #915): <c>typeArgs?.slice(n)</c>, the arguments the
    /// class is closed over. Unchanged when no container is generic. The one place a
    /// construction drops the containers' arguments.
    /// </summary>
    internal static TsExpression OwnTypeArgumentsOf(
        TsExpression allTypeArguments,
        int containerArity
    ) =>
        containerArity == 0
            ? allTypeArguments
            : new TsCallExpression(
                new TsPropertyAccess(allTypeArguments, "slice", Optional: true),
                [new TsLiteral(containerArity.ToString(CultureInfo.InvariantCulture))]
            );

    /// <summary>
    /// Whether a named type has a descriptor TypeScript can name: a class,
    /// record, struct, interface or enum that is neither a plain object, a
    /// branded wrapper nor a <c>[JsTuple]</c>, and that the analysis did not
    /// report as undescribable in <paramref name="reachability"/>; or an
    /// interface the runtime declares with its descriptor (FR-111).
    /// </summary>
    public static bool IsDescribable(
        IrNamedTypeRef named,
        RuntimeTypeReachabilityResult reachability
    )
    {
        if (named.Semantics is { IsRuntimeDeclared: true })
            return true;

        if (
            named.Semantics
            is not { IsTranspilable: true, IsAmbient: false, IsIgnored: false }
                or { IsJsTuple: true }
                or { Kind: IrNamedTypeKind.Branded or IrNamedTypeKind.Unknown }
        )
            return false;

        // A generic plain object has no descriptor yet (IrRuntimeTypeTest.ExistsFor).
        if (named is { Semantics.IsPlainObject: true, TypeArguments.Count: > 0 })
            return false;

        return !reachability.Undescribable.Contains(named.SupertypeKey);
    }

    /// <summary>
    /// Fails loudly when a descriptor of this compilation is read outside the
    /// reached set. A type of a referenced <c>[EmitPackage]</c> library always
    /// has its descriptor (D29), and so does a type the BCL lowers to a runtime
    /// class. An undescribable type has none to read, so nothing is emitted for it.
    /// </summary>
    public static void AssertReached(
        IrNamedTypeRef named,
        string site,
        RuntimeTypeReachabilityResult reachability
    )
    {
        if (
            named.Origin is not null
            || named.Semantics is not { IsTranspilable: true }
            || reachability.Undescribable.Contains(named.SupertypeKey)
            || reachability.Reaches(named.SupertypeKey)
        )
            return;

        throw new InvalidOperationException(
            $"Internal error: the TypeScript bridge rendered a runtime type descriptor read of "
                + $"'{named.Namespace}.{named.Name}' ({site}), but runtime type reachability did not "
                + "reach it, so the descriptor is not emitted (spec 011 D29). The frontend "
                + "runtime-question scan and the bridge disagree."
        );
    }

    /// <summary>
    /// Fails loudly when a <c>[PlainObject]</c>'s synthesized guard is called
    /// but the reachability phase did not ask for it, so it is not emitted.
    /// </summary>
    public static void AssertGuarded(
        IrNamedTypeRef named,
        RuntimeTypeReachabilityResult reachability
    )
    {
        if (
            named.Semantics is { HasGeneratedGuard: true }
            || reachability.IsUnchecked
            || reachability.GuardedPlainObjects.Contains(named.SupertypeKey)
        )
            return;

        throw new InvalidOperationException(
            $"Internal error: the TypeScript bridge rendered the structural guard of "
                + $"'{named.Namespace}.{named.Name}', but runtime type reachability did not ask for "
                + "it, so the guard is not emitted (spec 011 FR-020)."
        );
    }

    /// <summary>The class value of <paramref name="named"/>, carrying its import.</summary>
    public static TsExpression ClassReference(IrNamedTypeRef named) =>
        IrToTsTypeMapper.Map(named) is TsNamedType mapped
            ? IrToTsExpressionBridge.TypeValueReference(mapped.Name, mapped.Origin)
            : new TsIdentifier(named.Name);

    /// <summary>
    /// The open descriptor of a transpiled class: <c>X$runtimeType</c> exported beside the
    /// class (see <see cref="ExportReference"/>), which a derived class's <c>base</c> reads.
    /// </summary>
    public static TsExpression ClassDescriptorOf(IrNamedTypeRef named) => ExportReference(named);

    private static TsExpression OpenClassDescriptorOf(IrNamedTypeRef named)
    {
        var open = ExportReference(named);

        return IrToTsTypeMapper.ImportableOrigin(named) is not null
            ? Helper("registeredClassType", open)
            : open;
    }

    /// <summary>
    /// <c>X$runtimeType</c> exported beside the type: imported from the type's
    /// own module, through the package of a referenced library, or read off the
    /// container's namespace for a nested type.
    /// </summary>
    private static TsExpression ExportReference(IrNamedTypeRef named)
    {
        var mapped = IrToTsTypeMapper.Map(named) as TsNamedType;
        // The export carries the canonical name even where a `using` alias renames the type.
        var typeName = mapped?.OriginalName ?? mapped?.Name ?? named.Name;
        var containerLength = typeName.LastIndexOf('.');

        if (containerLength > 0)
        {
            return new TsPropertyAccess(
                IrToTsExpressionBridge.TypeValueReference(
                    typeName[..containerLength],
                    mapped?.Origin
                ),
                $"{typeName[(containerLength + 1)..]}{ExportSuffix}"
            );
        }

        var exportName = $"{typeName}{ExportSuffix}";

        return mapped?.Origin is { } origin
            ? new TsTypeReference(exportName, origin)
            : new TsModuleExportReference(exportName, named.Name);
    }

    /// <summary>
    /// <c>X$runtimeType</c> of a top-level type of this compilation known by its
    /// reached-set key, imported from the type's own module.
    /// </summary>
    public static TsExpression LocalExportReference(SupertypeKey key) =>
        new TsModuleExportReference($"{key.Name}{ExportSuffix}", key.Name);

    private static TsCallExpression Helper(string name, params TsExpression[] arguments) =>
        new(new TsRuntimeHelperReference(name), arguments);

    /// <summary>
    /// A generic argument descriptor, or the erased-argument wildcard for a type
    /// with none or a class of this compilation the reachability phase did not reach.
    /// </summary>
    public static TsExpression ArgumentOf(
        IrTypeRef type,
        string site,
        RuntimeTypeReachabilityResult reachability,
        TsTypeParameterScope scope
    ) =>
        type is IrNamedTypeRef { Origin: null, Semantics.IsTranspilable: true } named
        && !reachability.Reaches(named.SupertypeKey)
            ? Wildcard()
            : Of(type, site, reachability, scope) ?? Wildcard();

    /// <summary>
    /// A reified call/new-site type argument descriptor (spec 011 W5-9 R4, R6):
    /// returns <c>unsupportedType(name)</c> instead of <c>UnknownType</c>,
    /// <c>ArrayType</c>, or <c>DelegateType</c> when the argument has no exact
    /// descriptor, and imports the separate <c>*DefaultType</c> descriptors
    /// for <c>decimal</c> and Temporal types so <c>castTo</c> / <c>getRuntimeType</c>
    /// stay free of third-party imports.
    /// </summary>
    public static TsExpression ReifiedArgumentOf(
        IrTypeRef type,
        string site,
        RuntimeTypeReachabilityResult reachability,
        TsTypeParameterScope scope
    ) =>
        type switch
        {
            IrArrayTypeRef or IrFunctionTypeRef => Unsupported(type),
            IrNamedTypeRef { Semantics.Kind: IrNamedTypeKind.Delegate } => Unsupported(type),
            IrPrimitiveTypeRef { Primitive: IrPrimitive.Decimal } => new TsRuntimeHelperReference(
                "DecimalDefaultType"
            ),
            IrPrimitiveTypeRef
            {
                Primitive: IrPrimitive.DateTime
                    or IrPrimitive.DateTimeOffset
                    or IrPrimitive.DateOnly
                    or IrPrimitive.TimeOnly
                    or IrPrimitive.TimeSpan,
            } temporal => new TsRuntimeHelperReference($"{temporal.Primitive}DefaultType"),
            IrNullableTypeRef { Inner: var inner } => ReifiedArgumentOf(
                inner,
                site,
                reachability,
                scope
            )
                is var innerDesc
            && innerDesc
                is TsCallExpression { Callee: TsRuntimeHelperReference { Name: "unsupportedType" } }
                ? innerDesc
            : IsNullableOfItsOwn(inner) ? Helper("nullableType", innerDesc)
            : innerDesc,
            IrNamedTypeRef { Origin: null, Semantics.IsTranspilable: true } named
                when !reachability.Reaches(named.SupertypeKey) => Unsupported(type),
            _ => Of(type, site, reachability, scope) ?? Unsupported(type),
        };

    private static TsExpression Unsupported(IrTypeRef type) =>
        Helper("unsupportedType", new TsStringLiteral(IrTypeRefSignatures.Describe(type)));

    /// <summary>
    /// The descriptor of a collection slot's argument: a class of this compilation is
    /// always reached when the kind is questioned (the reachability phase reaches every
    /// concrete argument), so reading it unreached is an internal error rather than a
    /// silent <c>UnknownType</c>, which would match every value (FR-008, D31).
    /// A concrete named type with no descriptor (non-<c>[Transpile]</c>, nested)
    /// lowers to <c>opaqueType(fullName)</c> so closed collection tests compare
    /// by identity instead of matching everything via <c>UnknownType</c> (#711).
    /// </summary>
    public static TsExpression SlotArgumentOf(
        IrTypeRef type,
        string site,
        RuntimeTypeReachabilityResult reachability,
        TsTypeParameterScope scope
    )
    {
        if (type is IrNamedTypeRef { Origin: null, Semantics.IsTranspilable: true } named)
            AssertReached(named, site, reachability);

        if (Of(type, site, reachability, scope) is { } descriptor)
            return descriptor;

        if (type is IrNamedTypeRef concrete)
            return Helper("opaqueType", new TsStringLiteral(FullNameOf(concrete)));

        return Wildcard();
    }

    private static string FullNameOf(IrNamedTypeRef named) =>
        string.IsNullOrEmpty(named.Namespace) ? named.Name : $"{named.Namespace}.{named.Name}";

    /// <summary><c>UnknownType</c>: the descriptor that matches every value (FR-008).</summary>
    internal static TsExpression Wildcard() => new TsRuntimeHelperReference("UnknownType");

    /// <summary>
    /// Whether <c>T?</c> of <paramref name="type"/> is <c>Nullable&lt;T&gt;</c>, a type with a
    /// descriptor of its own, and not <c>T</c> annotated.
    /// </summary>
    private static bool IsNullableOfItsOwn(IrTypeRef type) =>
        type
            is IrPrimitiveTypeRef { Primitive: not (IrPrimitive.String or IrPrimitive.Object) }
                or IrNamedTypeRef { Semantics.IsValueType: true }
                or IrTypeParameterRef { IsValueType: true }
                or IrNullableTypeRef;
}
