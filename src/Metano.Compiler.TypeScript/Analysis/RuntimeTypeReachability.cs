using Metano.Annotations;
using Metano.Compiler.Diagnostics;
using Metano.Compiler.Extraction;
using Metano.Compiler.IR;
using Metano.Compiler.TypeScript.Bridge;
using Metano.Compiler.TypeScript.Transformation;
using Microsoft.CodeAnalysis;

namespace Metano.Compiler.TypeScript.Analysis;

/// <summary>
/// The TypeScript reachability of runtime type descriptors (spec 011 FR-027 as
/// amended by D29): one sequential phase over the frontend's
/// <see cref="IrCompilation.RuntimeQuestions"/>, run before the parallel group
/// transforms so every group lowers against the same answer, and so its
/// diagnostics survive a warm group cache.
/// <list type="bullet">
///   <item>Only a descriptor read reaches: a test, <c>as</c>, cast or overload
///   dispatch of an interface or an enum (TypeScript tests those through
///   <c>isType</c> / <c>asType</c> / <c>castTo</c> with the descriptor),
///   <c>typeof(X)</c>, a <c>GetType()</c> receiver under the receiver rules,
///   <c>[EmitRuntimeType]</c>, every public type of an <c>[EmitPackage]</c>
///   library, every internal class with a public or reached describable ancestor
///   (it would otherwise inherit its base's descriptor and answer its interfaces
///   wrongly, #819), and every transpiled exception class (tracked separately
///   from <see cref="RuntimeTypeReachabilityResult.Questioned"/> so unasked
///   program exceptions stay unlinked). A class test, pattern, cast or dispatch
///   renders <c>instanceof</c> or <c>castTo(x, Ctor)</c> and reaches
///   nothing.</item>
///   <item>The receiver rules: a class or struct <c>C</c> reaches <c>C</c> and
///   every transpiled type derived from it; an enum reaches itself; a
///   transpiled interface reaches its transpiled implementers; a constrained
///   type parameter applies the rule of each constraint; <c>object</c>,
///   <c>dynamic</c>, a BCL class and an unconstrained type parameter reach
///   nothing.</item>
///   <item>The closure: a reached class reaches its whole transpiled base chain;
///   a reached interface reaches its transpiled base interfaces (not its
///   implementers: a class lists the full names of the interfaces a test finds it
///   by in its own <c>$interfaces</c>, and a test of a reached interface needs no
///   class descriptor).</item>
///   <item>What the phase also decides for the emitter: whether the compilation
///   asks <c>GetType()</c> of a value it cannot fold
///   (<see cref="RuntimeTypeReachabilityResult.AsksRuntimeTypeOfValues"/>) —
///   linking reached classes, self-registering concrete unlinked classes in
///   their constructors, and registering the classes of referenced libraries it
///   mentions (plus public custom <c>Exception</c> subclasses of referenced
///   libraries) via <c>$registerRuntimeTypes</c> — together with the compilation's
///   <c>Questioned</c> roots and program non-exception linking rules; and whether
///   every class lists every describable interface (a library,
///   <c>[EmitRuntimeType]</c>).</item>
/// </list>
/// It reports <c>MS0045</c> (a delegate test), <c>MS0048</c> (a
/// <c>GetType()</c> that may meet a plain object), <c>MS0055</c> (an unchecked
/// cast) and <c>UnsupportedFeature</c> (<c>MS0001</c>) for an undescribable
/// <c>typeof</c> or unanswerable collection test.</summary>
internal sealed partial class RuntimeTypeReachability
{
    private const string UnsafeCastHint =
        "Use x.UnsafeCast<T>() to state that the cast is intentionally unchecked.";

    private readonly Compilation _compilation;
    private readonly Action<MetanoDiagnostic> _report;
    private readonly IReadOnlyList<DescribableType> _types;
    private readonly Dictionary<SupertypeKey, DescribableType> _typesByKey;
    private readonly HashSet<SupertypeKey> _emittedKeys;
    private readonly IReadOnlyList<INamedTypeSymbol> _plainObjects;
    private readonly List<SupertypeKey> _reachedOrder = [];
    private readonly HashSet<SupertypeKey> _reached = [];
    private readonly HashSet<SupertypeKey> _questioned = [];
    private readonly HashSet<SupertypeKey> _undescribable = [];
    private readonly HashSet<SupertypeKey> _guarded = [];
    private readonly HashSet<SupertypeKey> _foldedPlainObjects = [];
    private readonly bool _boxingEnabled;
    private readonly IReadOnlyList<INamedTypeSymbol> _boxableValueTypes;
    private readonly Metano.Compiler.Analysis.ReifiedTypeAnalysisResult _reifiedTypeAnalysis;

    private readonly Dictionary<
        SupertypeKey,
        IReadOnlyList<SupertypeKey>
    > _libraryPlainImplementers = [];

    private bool _hasBoxingConversion;
    private bool _listsAllInterfaces;
    private bool _listsTypeNames;
    private bool _asksRuntimeTypeOfValues;

    private RuntimeTypeReachability(
        Compilation compilation,
        IReadOnlyList<INamedTypeSymbol> emittedTypes,
        Action<MetanoDiagnostic> report,
        Metano.Compiler.Analysis.ReifiedTypeAnalysisResult reifiedTypeAnalysis
    )
    {
        _compilation = compilation;
        _report = report;
        _reifiedTypeAnalysis = reifiedTypeAnalysis;
        _types = [.. emittedTypes.Select(DescribableType.Of).OfType<DescribableType>()];

        _typesByKey = _types
            .GroupBy(type => type.Key)
            .ToDictionary(group => group.Key, group => group.First());

        _emittedKeys = [.. emittedTypes.Select(KeyOf)];
        _plainObjects = [.. emittedTypes.Where(SymbolHelper.HasPlainObject)];
        _boxingEnabled = !compilation.Assembly.HasAttribute(nameof(DisableBoxingAttribute));

        _boxableValueTypes =
        [
            .. emittedTypes.Where(type =>
                type.TypeKind is TypeKind.Enum || SymbolHelper.HasInlineWrapper(type)
            ),
        ];
    }

    /// <summary>
    /// Computes the reached descriptors of <paramref name="ir"/>'s questions over
    /// <paramref name="emittedTypes"/> (every type this transform emits, nested
    /// ones included), reporting the phase's diagnostics to
    /// <paramref name="report"/>.
    /// </summary>
    public static RuntimeTypeReachabilityResult Compute(
        IrCompilation ir,
        Compilation compilation,
        IReadOnlyList<INamedTypeSymbol> emittedTypes,
        Action<MetanoDiagnostic> report,
        JsonReachabilityInputs? json = null
    )
    {
        var analysis = new RuntimeTypeReachability(
            compilation,
            emittedTypes,
            report,
            ir.ReifiedTypeAnalysis
        );

        analysis.MarkUnimportableDescriptors();
        analysis.ReachRoots(ir);
        analysis.ReachCollectionConstructions(ir, json?.CollectionTypes ?? []);
        analysis.ReportUnanswerableInterfaceTests(ir);
        analysis.Close();

        return analysis.ToResult(ir);
    }

    /// <summary>
    /// The non-public types of the assemblies that show this compilation their
    /// internals have no descriptor it can import, yet their source symbols can
    /// classify them as transpilable. Recording them as undescribable makes every
    /// bridge leave them alone, whether or not a runtime question names them.
    /// </summary>
    private void MarkUnimportableDescriptors()
    {
        var friendAssemblies = _compilation.SourceModule.ReferencedAssemblySymbols.Where(assembly =>
            assembly.GivesAccessTo(_compilation.Assembly)
        );

        foreach (var assembly in friendAssemblies)
            MarkUnimportableDescriptorsIn(assembly.GlobalNamespace);
    }

    private void MarkUnimportableDescriptorsIn(INamespaceOrTypeSymbol container)
    {
        if (
            container is INamedTypeSymbol type
            && !IsPublic(type)
            && !HasRuntimeDescriptor(type)
            && IsOnlyTypeOfItsKey(type)
        )
            _undescribable.Add(KeyOf(type));

        foreach (var nested in container.GetMembers().OfType<INamespaceOrTypeSymbol>())
            MarkUnimportableDescriptorsIn(nested);
    }

    /// <summary>
    /// A <see cref="SupertypeKey"/> names no assembly, so marking one that a type of
    /// this compilation or of another assembly also answers to would take that type's
    /// descriptor away.
    /// </summary>
    private bool IsOnlyTypeOfItsKey(INamedTypeSymbol type) =>
        !_emittedKeys.Contains(KeyOf(type))
        && _compilation.GetTypesByMetadataName(IrTypeKeys.Of(type).MetadataName).Length == 1;

    private void ReachRoots(IrCompilation ir)
    {
        foreach (var question in ir.RuntimeQuestions)
            Answer(question);

        _questioned.UnionWith(_reached);

        var assemblyForcesAll = HasEmitRuntimeType(_compilation.Assembly);
        var isLibrary = ir.PackageName is not null;

        _listsAllInterfaces = assemblyForcesAll || isLibrary;
        _listsTypeNames |= assemblyForcesAll || isLibrary;

        foreach (var type in _types)
        {
            if (HasEmitRuntimeType(type.Symbol) || (assemblyForcesAll && IsPublic(type.Symbol)))
                _questioned.Add(type.Key);
        }

        foreach (var type in _types)
        {
            if (
                type.IsException
                || _questioned.Contains(type.Key)
                || (
                    (assemblyForcesAll || isLibrary)
                    && IsPublicOrInheritsADescriptor(type, _questioned)
                )
            )
                Reach(type);
        }
    }

    /// <summary>
    /// A public type keeps D29 (libraries are complete). An internal type (W9-9) gets a
    /// descriptor only when it is a class with a describable ancestor that is public or
    /// already reached by a question, whose descriptor it would otherwise inherit with the
    /// wrong interfaces (#819); any other internal type is reached only by a descriptor read.
    /// </summary>
    private bool IsPublicOrInheritsADescriptor(
        DescribableType type,
        IReadOnlySet<SupertypeKey> questioned
    ) =>
        IsPublic(type.Symbol)
        || (
            type.Kind is DescriptorKind.Class
            && BasesOf(type).Any(@base => IsPublic(@base.Symbol) || questioned.Contains(@base.Key))
        );

    private void Answer(IrRuntimeQuestion question)
    {
        if (question.IsStaticallySatisfied)
            return;

        // A failed cast names both classes; the class of the value is not named by any question.
        _listsTypeNames |= question.Kind is IrRuntimeQuestionKind.Cast;

        ReportUnboxedTypeQuestion(question);

        switch (question.Kind)
        {
            case IrRuntimeQuestionKind.Test:
                ReportDelegateTest(question);
                ReportErasedElementTest(question);
                AnswerCollectionTest(question);
                ReachTestedType(question, DescriptorRead.None);
                break;
            case IrRuntimeQuestionKind.As:
                ReportDelegateTest(question);
                ReportErasedElementTest(question);
                AnswerCollectionTest(question);
                ReachTestedType(question, DescriptorRead.Enum);
                break;
            case IrRuntimeQuestionKind.OverloadParameter:
                ReachTestedType(question, DescriptorRead.None);
                break;
            case IrRuntimeQuestionKind.Cast:
                ReportUncheckedCast(question);
                ReachTestedType(question, DescriptorRead.EnumAndPlainObject);
                break;
            case IrRuntimeQuestionKind.TypeOf:
            case IrRuntimeQuestionKind.StructDefault:
                ReachTypeOf(question);
                break;
            case IrRuntimeQuestionKind.GetType:
                ReachReceiver(question);

                _asksRuntimeTypeOfValues |= AsksTypeOfValue(question);
                break;
            case IrRuntimeQuestionKind.Box when _boxingEnabled:
                AnswerBox(question);
                break;
        }
    }

    /// <summary>
    /// A boxing conversion (FR-050): to <c>object</c>, <c>ValueType</c> or
    /// <c>Enum</c>, an enum with a descriptor is boxed with it, so the
    /// conversion reaches it; an enum without one, or any conversion to an
    /// interface, stays raw and reports <c>MS0058</c> reason 2 where a type
    /// question reads the value.
    /// </summary>
    private void AnswerBox(IrRuntimeQuestion question)
    {
        var toInterface = question.InputType?.AcceptsBoxedValues is not true;

        if (BoxedEnumOf(question.Type) is not { } boxed)
            return;

        if (toInterface)
        {
            ReportUnboxedConversion(question, "a conversion to an interface stays raw");

            return;
        }

        if (DescribableOf(boxed) is { } described)
        {
            Reach(described);
            _hasBoxingConversion = true;

            return;
        }

        if (HasRuntimeDescriptor(boxed))
        {
            _hasBoxingConversion = true;

            return;
        }

        ReportUnboxedConversion(question, $"'{boxed.ToDisplayString()}' has no runtime descriptor");
    }

    /// <summary>
    /// Whether a tested value of static type <paramref name="input"/> may hold a
    /// box with boxing on (<c>object</c>, <c>ValueType</c>, <c>Enum</c>, an
    /// interface, a type parameter): an enum test then reads the enum's
    /// descriptor (FR-050).
    /// </summary>
    private bool MayHoldBox(IrQuestionedType? input) =>
        _boxingEnabled
        && input is not null
        && input.Shape is not IrQuestionedTypeShape.Dynamic
        && (
            input.AcceptsBoxedValues
            || input.Shape is IrQuestionedTypeShape.TypeParameter
            || (
                input is { Shape: IrQuestionedTypeShape.Named, Key: { } key }
                && IrTypeKeys.Find(key, _compilation) is { TypeKind: TypeKind.Interface }
            )
        );

    private INamedTypeSymbol? BoxedEnumOf(IrQuestionedType boxed) =>
        boxed is { Shape: IrQuestionedTypeShape.Named, Key: { } key }
        && IrTypeKeys.Find(key, _compilation) is { TypeKind: TypeKind.Enum } symbol
            ? symbol
            : null;

    private void ReportUnboxedConversion(IrRuntimeQuestion question, string reason)
    {
        if (!question.FeedsTypeQuestion)
            return;

        _report(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Warning,
                DiagnosticCodes.TypeQuestionOnUnboxedValue,
                $"'{question.Text}' is not boxed ({reason}), so a type question on its value "
                    + "answers for the raw value (spec 011 FR-050).",
                LocationOf(question)
            )
        );
    }

    /// <summary>
    /// <c>MS0058</c> reason 1: with <c>[assembly: DisableBoxing]</c>, a
    /// <c>GetType()</c>, or a test, <c>as</c> or cast of an enum, a primitive or an
    /// interface, on a value whose static type may hold a raw enum or wrapper of
    /// the compilation.
    /// </summary>
    private void ReportUnboxedTypeQuestion(IrRuntimeQuestion question)
    {
        if (_boxingEnabled || _boxableValueTypes.Count == 0)
            return;

        var receiver = question.Kind switch
        {
            IrRuntimeQuestionKind.GetType => question.Type,
            IrRuntimeQuestionKind.Test
            or IrRuntimeQuestionKind.As
            or IrRuntimeQuestionKind.Cast when MayBeRawValueTest(question.Type) =>
                question.InputType,
            _ => null,
        };

        if (receiver is null || !MayHoldRawValue(receiver))
            return;

        _report(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Warning,
                DiagnosticCodes.TypeQuestionOnUnboxedValue,
                $"'{question.Text ?? "GetType()"}' may meet an enum or [InlineWrapper] value that "
                    + "carries no runtime type: [assembly: DisableBoxing] keeps those values raw, "
                    + "so the answer is the raw value's (spec 011 FR-050).",
                LocationOf(question)
            )
        );
    }

    private bool MayBeRawValueTest(IrQuestionedType tested) =>
        tested.Shape is IrQuestionedTypeShape.Primitive
        || (
            tested is { Shape: IrQuestionedTypeShape.Named, Key: { } key }
            && IrTypeKeys.Find(key, _compilation)
                is { TypeKind: TypeKind.Enum or TypeKind.Interface }
                    or { IsValueType: true }
        );

    private bool MayHoldRawValue(IrQuestionedType receiver) =>
        receiver.AcceptsBoxedValues
        || (
            receiver is { Shape: IrQuestionedTypeShape.Named, Key: { } key }
            && IrTypeKeys.Find(key, _compilation) is { TypeKind: TypeKind.Interface } iface
            && _boxableValueTypes.Any(type =>
                type.AllInterfaces.Contains(iface, SymbolEqualityComparer.Default)
            )
        );

    /// <summary>
    /// TypeScript tests an interface through its descriptor everywhere. An
    /// enum is read only where a cast or <c>as</c> checks the value with its
    /// descriptor, a <c>[PlainObject]</c> only where a cast does (<paramref name="read"/>);
    /// every other test renders inline (the enum's value test, the plain
    /// object's synthesized guard, which the test makes the compilation emit).
    /// A class, struct or record tests by <c>instanceof</c> and reaches nothing.
    /// An interface of a referenced library has its descriptor there; the
    /// classes of this compilation that implement it are reached, so their
    /// descriptors list it, and its <c>[PlainObject]</c> implementers, which the
    /// test site passes to <c>withImplementers</c>.
    /// </summary>
    private void ReachTestedType(IrRuntimeQuestion question, DescriptorRead read)
    {
        if (DescribableOf(question.Type) is { } type)
        {
            ReachTested(type, question, read);

            return;
        }

        if (LibraryInterfaceOf(question.Type) is not { } iface)
            return;

        var plainImplementers = PlainImplementersOf(iface).ToList();

        foreach (var plain in plainImplementers)
            Reach(plain);

        if (plainImplementers.Count > 0)
            _libraryPlainImplementers[KeyOf(iface)] = [.. plainImplementers.Select(p => p.Key)];
    }

    /// <summary>
    /// Whether <c>GetType()</c> on <paramref name="question"/>'s receiver can reach
    /// <c>getRuntimeType</c>: a folded <c>GetType()</c>, a primitive, or an enum receiver
    /// answers without registering classes.
    /// </summary>
    private bool AsksTypeOfValue(IrRuntimeQuestion question)
    {
        if (question.IsFoldedGetType)
            return false;

        var receiver = question.Type;

        if (receiver.Shape is IrQuestionedTypeShape.Primitive)
            return false;

        if (receiver is not { Shape: IrQuestionedTypeShape.Named, Key: { } key })
            return true;

        return IrTypeKeys.Find(key, _compilation) is not { TypeKind: TypeKind.Enum };
    }

    private void ReachTested(DescribableType type, IrRuntimeQuestion question, DescriptorRead read)
    {
        switch (type.Kind)
        {
            case DescriptorKind.Interface:
            case DescriptorKind.Enum when read is not DescriptorRead.None:
            case DescriptorKind.Enum when MayHoldBox(question.InputType):
                Reach(type);
                break;
            case DescriptorKind.PlainObject:
                GuardPlainObject(type, question);

                if (read is DescriptorRead.EnumAndPlainObject)
                    Reach(type);

                break;
        }
    }

    /// <summary>
    /// A tested <c>[PlainObject]</c> is recognized by its synthesized guard
    /// (FR-020), which the compilation then emits; one that can get no guard
    /// reports <c>MS0045</c>.
    /// </summary>
    private void GuardPlainObject(DescribableType type, IrRuntimeQuestion? question)
    {
        if (TypeGuardBuilder.CanHaveGuard(type.Symbol))
        {
            _guarded.Add(type.Key);

            return;
        }

        _report(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Error,
                DiagnosticCodes.UnanswerableRuntimeTypeTest,
                $"'{type.Symbol.ToDisplayString()}' is a [PlainObject] that gets no structural "
                    + "guard, so no runtime test can recognize it (spec 011 FR-020).",
                question is null ? type.Symbol.Locations.FirstOrDefault() : LocationOf(question)
            )
        );
    }

    private INamedTypeSymbol? LibraryInterfaceOf(IrQuestionedType tested) =>
        tested is { Shape: IrQuestionedTypeShape.Named, Key: { } key }
        && IrTypeKeys.Find(key, _compilation) is { TypeKind: TypeKind.Interface } iface
        && HasRuntimeDescriptor(iface)
            ? iface
            : null;

    private void ReachTypeOf(IrRuntimeQuestion question)
    {
        if (question.Type is not { Shape: IrQuestionedTypeShape.Named, Key: { } key })
            return;

        if (DescribableOf(question.Type) is { } type)
        {
            Reach(type);
            ReachTypeArguments(question.Type);

            return;
        }

        if (question.Type.CollectionDefinitionName is not null)
        {
            ReachTypeArguments(question.Type);

            return;
        }

        if (IrTypeKeys.Find(key, _compilation) is { } symbol && !HasRuntimeDescriptor(symbol))
            ReportUndescribableTypeOf(symbol, question);
    }

    /// <summary>
    /// A closed generic's descriptor read specializes the open descriptor with
    /// the arguments' (FR-023), so a describable argument is reached too; an
    /// argument with none specializes to the <c>UnknownType</c> wildcard.
    /// </summary>
    private void ReachTypeArguments(IrQuestionedType type)
    {
        foreach (var argument in type.TypeArguments)
        {
            if (DescribableOf(argument) is { } describable)
                Reach(describable);

            ReachTypeArguments(argument);
        }
    }

    /// <summary>
    /// A type outside this compilation has a descriptor when it emits a
    /// declaration that carries one: a public type of an <c>[EmitPackage]</c>
    /// library (D29: libraries are complete), an exception with a runtime
    /// class, or an interface the runtime declares (FR-111); never an
    /// <c>[Import]</c>, <c>[External]</c> or ignored type, nor one shaped
    /// without a class (a plain object, a branded wrapper).
    /// </summary>
    private bool HasRuntimeDescriptor(INamedTypeSymbol type) =>
        !SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, _compilation.Assembly)
        && DescribableType.Of(type) is not null
        && (
            IsException(type)
            || (type.ContainingAssembly.HasTranspileAssembly() && IsPublic(type))
            || BclExportReader.IsRuntimeDeclaredInterface(type, _compilation)
        );

    private void ReportUndescribableTypeOf(INamedTypeSymbol type, IrRuntimeQuestion question)
    {
        _undescribable.Add(KeyOf(type));

        if (question.IsReportedUndescribable)
            return;

        _report(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Warning,
                DiagnosticCodes.UnsupportedFeature,
                $"'typeof({type.ToDisplayString()})' has no runtime type descriptor in TypeScript: "
                    + "only transpiled classes, structs, interfaces and enums, the primitives and "
                    + "the runtime exceptions have one (spec 011 FR-025).",
                LocationOf(question)
            )
        );
    }

    private void ReachReceiver(IrRuntimeQuestion question)
    {
        var receiver = question.Type;

        switch (receiver.Shape)
        {
            case IrQuestionedTypeShape.Named:
                ReachNamedReceiver(receiver, question);
                break;
            case IrQuestionedTypeShape.TypeParameter when receiver.Constraints.Count > 0:
                foreach (var constraint in receiver.Constraints)
                    ReachNamedReceiver(
                        new IrQuestionedType
                        {
                            Shape = IrQuestionedTypeShape.Named,
                            Key = constraint,
                        },
                        question
                    );

                break;
            case IrQuestionedTypeShape.TypeParameter
            or IrQuestionedTypeShape.Object
            or IrQuestionedTypeShape.Dynamic:
                ReportPlainObjectReceiver(question);
                break;
        }

        if (IsPlainObjectInterface(receiver))
            ReportPlainObjectReceiver(question);
    }

    private void ReachNamedReceiver(IrQuestionedType receiver, IrRuntimeQuestion question)
    {
        if (DescribableOf(receiver) is not { } type)
            return;

        switch (type.Kind)
        {
            case DescriptorKind.PlainObject:
                ReachPlainObjectReceiver(type, question);
                break;
            case DescriptorKind.Class:
                foreach (var derived in _types.Where(candidate => candidate.DerivesFrom(type)))
                    Reach(derived);

                // A struct receiver folds to its specialized descriptor.
                if (type.Symbol.IsValueType)
                    ReachTypeArguments(receiver);

                break;
            case DescriptorKind.Enum:
                Reach(type);
                break;
            case DescriptorKind.Interface:
                foreach (var implementer in ImplementersOf(type.Symbol))
                    Reach(implementer);

                break;
        }
    }

    /// <summary>
    /// <c>dto.GetType()</c> on a static <c>[PlainObject]</c> type folds to its
    /// descriptor when no other plain object derives from it (FR-020); with
    /// derived plain objects the runtime answers <c>System.Object</c> for any
    /// of them, so it warns (MS0048 reason 2).
    /// </summary>
    private void ReachPlainObjectReceiver(DescribableType type, IrRuntimeQuestion question)
    {
        var hasDerived = _types.Any(candidate =>
            candidate.Kind is DescriptorKind.PlainObject
            && !ReferenceEquals(candidate, type)
            && candidate.DerivesFrom(type)
        );

        if (!hasDerived)
        {
            _foldedPlainObjects.Add(type.Key);
            Reach(type);

            return;
        }

        _report(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Warning,
                DiagnosticCodes.RuntimeTypeOfPlainObject,
                $"GetType() on a '{type.Symbol.Name}' answers 'System.Object' at runtime: other "
                    + "[PlainObject] types derive from it, and a plain object has no runtime "
                    + "identity (spec 011 FR-020).",
                LocationOf(question)
            )
        );
    }

    private bool IsPlainObjectInterface(IrQuestionedType receiver) =>
        receiver.Key is { } key
        && IrTypeKeys.Find(key, _compilation) is { TypeKind: TypeKind.Interface } iface
        && _plainObjects.Any(plain =>
            plain.AllInterfaces.Contains(iface, SymbolEqualityComparer.Default)
        );

    private void ReportPlainObjectReceiver(IrRuntimeQuestion question)
    {
        if (_plainObjects.Count == 0)
            return;

        _report(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Warning,
                DiagnosticCodes.RuntimeTypeOfPlainObject,
                "GetType() on a value whose static type may hold a [PlainObject] answers "
                    + "'System.Object' for a plain object: a plain object has no runtime identity "
                    + "(spec 011 FR-020).",
                LocationOf(question)
            )
        );
    }

    private void ReportDelegateTest(IrRuntimeQuestion question)
    {
        if (question.Type.Shape is not IrQuestionedTypeShape.Delegate)
            return;

        _report(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Error,
                DiagnosticCodes.UnanswerableRuntimeTypeTest,
                "A delegate type has no runtime type test in TypeScript: a function carries no "
                    + "signature to test (spec 011 FR-021).",
                LocationOf(question)
            )
        );
    }

    /// <summary>
    /// <c>MS0046</c> reason 1: a test of an array of a non-<c>object</c>
    /// element checks the array only (a cast reports <c>MS0055</c> instead).
    /// </summary>
    private void ReportErasedElementTest(IrRuntimeQuestion question)
    {
        if (question.Type is not { Shape: IrQuestionedTypeShape.Array, ElementIsObject: false })
            return;

        _report(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Warning,
                DiagnosticCodes.ErasedTypeArgumentTest,
                $"'{question.Text}' tests only that the value is an array: an array's element "
                    + "type is erased at runtime (spec 011 FR-021).",
                LocationOf(question)
            )
        );
    }

    private void ReportUncheckedCast(IrRuntimeQuestion question)
    {
        var reason = question.Type switch
        {
            { Shape: IrQuestionedTypeShape.Array, ElementIsObject: false } =>
                "an array's element type is erased at runtime",
            { Shape: IrQuestionedTypeShape.Delegate } =>
                "a delegate type has no runtime descriptor",
            { Shape: IrQuestionedTypeShape.TypeParameter }
                when !IsReifiedTypeParameterCast(question) =>
                "a type parameter that is not reified has no runtime descriptor",
            _ => null,
        };

        if (reason is null)
            return;

        _report(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Warning,
                DiagnosticCodes.UncheckedCast,
                $"The cast is emitted unchecked because {reason} (spec 011 FR-026). "
                    + UnsafeCastHint,
                LocationOf(question)
            )
        );
    }

    private bool IsReifiedTypeParameterCast(IrRuntimeQuestion question)
    {
        if (!_reifiedTypeAnalysis.IsEnabled || question.Span is not { } span)
            return false;

        var tree = _compilation.SyntaxTrees.FirstOrDefault(t =>
            string.Equals(t.FilePath, span.FilePath, StringComparison.Ordinal)
        );

        if (tree is null)
            return false;

        var model = _compilation.GetSemanticModel(tree);
        var textSpan = new Microsoft.CodeAnalysis.Text.TextSpan(span.Start, span.Length);
        var node = tree.GetRoot().FindNode(textSpan);

        if (node is not Microsoft.CodeAnalysis.CSharp.Syntax.CastExpressionSyntax cast)
            return false;

        if (model.GetTypeInfo(cast.Type).Type is not ITypeParameterSymbol tp)
            return false;

        var enclosingMember = model.GetEnclosingSymbol(cast.SpanStart);

        var (scope, unheld) = _reifiedTypeAnalysis.ResolveScope(tp, enclosingMember);

        // A static member holds no descriptor to check against, so its cast stays unchecked.
        if (
            unheld is not null
            && enclosingMember is not null
            && Metano.Compiler.Analysis.ReifiedTypeAnalysisResult.IsReadByStaticMember(
                enclosingMember
            )
        )
            return false;

        return unheld is not null || scope != IrTypeParameterScope.None;
    }

    private void Reach(DescribableType type)
    {
        if (!_reached.Add(type.Key))
            return;

        _reachedOrder.Add(type.Key);

        if (type.Kind is DescriptorKind.PlainObject)
            GuardPlainObject(type, question: null);
    }

    /// <summary>
    /// The closure, breadth-first in reaching order: base chains, base
    /// interfaces and the implementers of every reached interface.
    /// </summary>
    private void Close()
    {
        for (var index = 0; index < _reachedOrder.Count; index++)
        {
            var type = _typesByKey[_reachedOrder[index]];

            foreach (var linked in LinkedTypesOf(type))
                Reach(linked);
        }
    }

    private IEnumerable<DescribableType> LinkedTypesOf(DescribableType type) =>
        type.Kind switch
        {
            DescriptorKind.Class => BasesOf(type),
            DescriptorKind.Interface => BaseInterfacesOf(type)
                .Concat(PlainImplementersOf(type.Symbol)),
            _ => [],
        };

    private IEnumerable<DescribableType> BasesOf(DescribableType type)
    {
        for (var current = type.Symbol.BaseType; current is not null; current = current.BaseType)
        {
            if (DescribableOf(current) is { } describable)
                yield return describable;
        }
    }

    private IEnumerable<DescribableType> BaseInterfacesOf(DescribableType type) =>
        type.Symbol.AllInterfaces.Select(DescribableOf).OfType<DescribableType>();

    /// <summary>
    /// The classes of this compilation whose <c>AllInterfaces</c> contain
    /// <paramref name="iface"/>, constructed or not.
    /// </summary>
    private IEnumerable<DescribableType> ImplementersOf(INamedTypeSymbol iface) =>
        _types.Where(candidate =>
            candidate.Kind is DescriptorKind.Class
            && candidate.Symbol.AllInterfaces.Any(implemented =>
                SymbolEqualityComparer.Default.Equals(implemented.OriginalDefinition, iface)
            )
        );

    /// <summary>
    /// The <c>[PlainObject]</c> types of this compilation that implement
    /// <paramref name="iface"/>, in declaration order (OD-8).
    /// </summary>
    private IEnumerable<DescribableType> PlainImplementersOf(INamedTypeSymbol iface) =>
        _types.Where(candidate =>
            candidate.Kind is DescriptorKind.PlainObject
            && candidate.Symbol.AllInterfaces.Any(implemented =>
                SymbolEqualityComparer.Default.Equals(
                    implemented.OriginalDefinition,
                    iface.OriginalDefinition
                )
            )
        );

    private RuntimeTypeReachabilityResult ToResult(IrCompilation ir) =>
        new()
        {
            Reached = _reached,
            Questioned = _questioned,
            GuardedPlainObjects = _guarded,
            FoldedPlainObjects = _foldedPlainObjects,
            LibraryPlainImplementers = _libraryPlainImplementers,
            PlainImplementers = PlainImplementersOfReachedInterfaces(),
            QuestionedCollectionTypes = ir.QuestionedCollectionTypes,
            QuestionedCollectionClasses = QuestionedCollectionClassesOf(ir),
            UnanswerableCollectionTests = _unanswerableCollectionTests,
            IsLibrary = ir.PackageName is not null,
            ReadsClassDescriptors = ReadsClassDescriptorsIn(ir),
            ListsAllInterfaces = _listsAllInterfaces,
            ListsTypeNames = _listsTypeNames,
            AsksRuntimeTypeOfValues = _asksRuntimeTypeOfValues,
            ReachedClasses = _asksRuntimeTypeOfValues ? ReachedClassSymbols() : [],
            LibraryClasses = _asksRuntimeTypeOfValues ? LibraryClassSymbols() : [],
            Undescribable = _undescribable,
            BoxingEnabled = _boxingEnabled,
            HasBoxingConversion = _hasBoxingConversion,
        };

    private IReadOnlyList<INamedTypeSymbol> ReachedClassSymbols() =>
        [
            .. _reachedOrder
                .Select(key => _typesByKey[key])
                .Where(type => type.Kind is DescriptorKind.Class)
                .Select(type => type.Symbol),
        ];

    /// <summary>
    /// The public classes with a descriptor of the referenced <c>[TranspileAssembly]</c>
    /// libraries that this compilation can meet: those it mentions (constructs, names in a
    /// signature, or receives from a call) and those that derive from, or implement, one it
    /// mentions. A class of a library nothing here names stays out, so a program pays only for
    /// the library types it can actually hold. Ordered by assembly, then metadata name.
    /// </summary>
    private IReadOnlyList<INamedTypeSymbol> LibraryClassSymbols()
    {
        var libraries = _compilation
            .SourceModule.ReferencedAssemblySymbols.Where(assembly =>
                assembly.HasTranspileAssembly()
            )
            .OrderBy(assembly => assembly.Name, StringComparer.Ordinal)
            .ToList();

        if (libraries.Count == 0)
            return [];

        var mentioned = MentionedLibraryTypes();
        var classes = new List<INamedTypeSymbol>();

        foreach (var assembly in libraries)
            CollectLibraryClasses(assembly.GlobalNamespace, mentioned, classes);

        return classes;
    }

    private static void CollectLibraryClasses(
        INamespaceOrTypeSymbol container,
        IReadOnlySet<INamedTypeSymbol> mentioned,
        List<INamedTypeSymbol> classes
    )
    {
        foreach (
            var member in container
                .GetMembers()
                .OrderBy(member => member.MetadataName, StringComparer.Ordinal)
        )
        {
            switch (member)
            {
                case INamespaceSymbol ns:
                    CollectLibraryClasses(ns, mentioned, classes);
                    break;
                case INamedTypeSymbol type when IsPublic(type):
                    if (IsLibraryClassWithDescriptor(type) && IsMentionedOrDerived(type, mentioned))
                        classes.Add(type);

                    CollectLibraryClasses(type, mentioned, classes);
                    break;
            }
        }
    }

    private static bool IsMentionedOrDerived(
        INamedTypeSymbol type,
        IReadOnlySet<INamedTypeSymbol> mentioned
    )
    {
        if (IsException(type))
            return true;

        for (INamedTypeSymbol? current = type; current is not null; current = current.BaseType)
        {
            if (mentioned.Contains(current.OriginalDefinition))
                return true;
        }

        return type.AllInterfaces.Any(iface => mentioned.Contains(iface.OriginalDefinition));
    }

    /// <summary>
    /// The types of referenced <c>[TranspileAssembly]</c> libraries this compilation's source
    /// names: the declared or inferred type of every expression and declaration, type arguments
    /// and array elements included.
    /// </summary>
    private HashSet<INamedTypeSymbol> MentionedLibraryTypes()
    {
        var mentioned = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);

        foreach (var tree in _compilation.SyntaxTrees)
        {
            var model = _compilation.GetSemanticModel(tree);

            foreach (var node in tree.GetRoot().DescendantNodes())
            {
                switch (node)
                {
                    case Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionSyntax expression:
                        var info = model.GetTypeInfo(expression);

                        AddMentioned(info.Type, _compilation.Assembly, mentioned);
                        AddMentioned(info.ConvertedType, _compilation.Assembly, mentioned);
                        break;
                    case Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeSyntax baseType:
                        AddMentioned(
                            model.GetTypeInfo(baseType.Type).Type,
                            _compilation.Assembly,
                            mentioned
                        );
                        break;
                }
            }
        }

        return mentioned;
    }

    private static void AddMentioned(
        ITypeSymbol? type,
        IAssemblySymbol currentAssembly,
        HashSet<INamedTypeSymbol> mentioned
    )
    {
        switch (type)
        {
            case IArrayTypeSymbol array:
                AddMentioned(array.ElementType, currentAssembly, mentioned);
                break;
            case INamedTypeSymbol named:
                if (
                    named.OriginalDefinition.ContainingAssembly is { } assembly
                    && !SymbolEqualityComparer.Default.Equals(assembly, currentAssembly)
                    && assembly.HasTranspileAssembly()
                )
                    mentioned.Add(named.OriginalDefinition);

                if (named.ContainingType is { } containing)
                    AddMentioned(containing, currentAssembly, mentioned);

                foreach (var argument in named.TypeArguments)
                    AddMentioned(argument, currentAssembly, mentioned);

                break;
        }
    }

    private Dictionary<
        SupertypeKey,
        IReadOnlyList<SupertypeKey>
    > PlainImplementersOfReachedInterfaces() =>
        _reachedOrder
            .Select(key => _typesByKey[key])
            .Where(type => type.Kind is DescriptorKind.Interface)
            .ToDictionary(
                type => type.Key,
                type =>
                    (IReadOnlyList<SupertypeKey>)
                        PlainImplementersOf(type.Symbol).Select(plain => plain.Key).ToList()
            );

    private DescribableType? DescribableOf(IrQuestionedType questioned) =>
        questioned is { Shape: IrQuestionedTypeShape.Named, Key: { } key }
        && IrTypeKeys.Find(key, _compilation) is { } symbol
            ? DescribableOf(symbol)
            : null;

    private DescribableType? DescribableOf(INamedTypeSymbol symbol) =>
        SymbolEqualityComparer.Default.Equals(symbol.ContainingAssembly, _compilation.Assembly)
        && _typesByKey.TryGetValue(KeyOf(symbol), out var type)
            ? type
            : null;

    /// <summary>
    /// Whether <paramref name="type"/> is an interface of this compilation a runtime test can
    /// name: a class lists it in its <c>$interfaces</c> when its compilation lists every
    /// describable interface (<see cref="RuntimeTypeReachabilityResult.ListsAllInterfaces"/>).
    /// </summary>
    internal static bool IsDescribableInterface(INamedTypeSymbol type) =>
        DescribableType.Of(type) is { Kind: DescriptorKind.Interface };

    /// <summary>Whether <paramref name="type"/> is a public class of a referenced <c>[TranspileAssembly]</c> library.</summary>
    internal static bool IsLibraryClassWithDescriptor(INamedTypeSymbol type) =>
        type.ContainingAssembly.HasTranspileAssembly()
        && IsPublic(type)
        && DescribableType.Of(type) is { Kind: DescriptorKind.Class };

    /// <summary>
    /// Whether <paramref name="type"/> is a class of the runtime that declares a descriptor
    /// getter of its own: an exception or a collection class.
    /// </summary>
    internal static bool IsRuntimeClassWithDescriptor(INamedTypeSymbol type) =>
        !type.ContainingAssembly.HasTranspileAssembly()
        && (
            IsException(type)
            || (
                RuntimeCollections.KindOfClrName(ClrNameOf(type.OriginalDefinition)) is { } kind
                && !RuntimeCollections.IsInterface(kind)
            )
        );

    /// <summary>Whether <paramref name="type"/> is a class this compilation emits as a TypeScript class.</summary>
    internal static bool IsDescribableClass(INamedTypeSymbol type) =>
        DescribableType.Of(type) is { Kind: DescriptorKind.Class };

    internal static bool HasEmitRuntimeType(ISymbol symbol) =>
        symbol.HasAttribute(nameof(EmitRuntimeTypeAttribute));

    private static Location? LocationOf(IrRuntimeQuestion question) =>
        question.Span is { } span ? IrSourceSpanLocations.ToLocation(span) : null;

    internal static bool IsPublic(INamedTypeSymbol type)
    {
        for (
            ISymbol? current = type;
            current is INamedTypeSymbol named;
            current = named.ContainingType
        )
        {
            if (named.DeclaredAccessibility is not Accessibility.Public)
                return false;
        }

        return true;
    }

    internal static bool IsException(INamedTypeSymbol type)
    {
        for (INamedTypeSymbol? current = type; current is not null; current = current.BaseType)
        {
            if (current.ToDisplayString() == "System.Exception")
                return true;
        }

        return false;
    }

    /// <summary>The reached-set key of <paramref name="type"/> (<see cref="IrNamedTypeRef.SupertypeKey"/>).</summary>
    internal static SupertypeKey KeyOf(INamedTypeSymbol type) =>
        IrTypeRefMapper.SupertypeKeyOf(type, TargetLanguage.TypeScript);

    private static bool ReadsClassDescriptorsIn(IrCompilation ir) =>
        ir.QuestionedCollectionTypes.Count > 0
        || ir.RuntimeQuestions.Any(question =>
            !question.IsStaticallySatisfied
            && question.Kind
                is IrRuntimeQuestionKind.TypeOf
                    or IrRuntimeQuestionKind.GetType
                    or IrRuntimeQuestionKind.StructDefault
        );

    /// <summary>The kind of descriptor a transpiled type carries.</summary>
    internal enum DescriptorKind
    {
        Class,
        Interface,
        Enum,
        PlainObject,
    }

    /// <summary>Which descriptors a test of a tested type reads.</summary>
    private enum DescriptorRead
    {
        /// <summary>Only an interface's: a test, a pattern, a dispatch.</summary>
        None,

        /// <summary>An interface's and an enum's: <c>as</c>.</summary>
        Enum,

        /// <summary>An interface's, an enum's and a plain object's: a cast.</summary>
        EnumAndPlainObject,
    }

    /// <summary>
    /// A type of this compilation that TypeScript can describe: a class,
    /// record or struct emitted as a class, a <c>[PlainObject]</c>, an emitted
    /// interface or an enum. Branded wrappers, <c>[JsTuple]</c>s, static classes
    /// and types with no emitted declaration have none.
    /// </summary>
    private sealed record DescribableType(INamedTypeSymbol Symbol, DescriptorKind Kind)
    {
        public SupertypeKey Key { get; } = KeyOf(Symbol);

        public bool IsException =>
            Kind is DescriptorKind.Class && RuntimeTypeReachability.IsException(Symbol);

        public bool DerivesFrom(DescribableType other)
        {
            for (
                INamedTypeSymbol? current = Symbol;
                current is not null;
                current = current.BaseType
            )
            {
                if (SymbolEqualityComparer.Default.Equals(current.OriginalDefinition, other.Symbol))
                    return true;
            }

            return false;
        }

        public static DescribableType? Of(INamedTypeSymbol type) =>
            DescriptorKindOf(type) is { } kind
                ? new DescribableType(type.OriginalDefinition, kind)
                : null;

        private static DescriptorKind? DescriptorKindOf(INamedTypeSymbol type)
        {
            if (HasNoEmittedDeclaration(type))
                return null;

            return type.TypeKind switch
            {
                TypeKind.Enum => DescriptorKind.Enum,
                TypeKind.Interface when !SymbolHelper.HasJsCallable(type) =>
                    DescriptorKind.Interface,
                TypeKind.Class or TypeKind.Struct when IsEmittedAsClass(type) =>
                    DescriptorKind.Class,
                TypeKind.Class or TypeKind.Struct when IsPlainObjectShape(type) =>
                    DescriptorKind.PlainObject,
                _ => null,
            };
        }

        private static bool HasNoEmittedDeclaration(INamedTypeSymbol type) =>
            SymbolHelper.HasImport(type)
            || type.IsAmbient()
            || SymbolHelper.HasIgnore(type, TargetLanguage.TypeScript)
            || SymbolHelper.HasAttribute(type, "NoEmit");

        /// <summary>
        /// A generic plain object has no runtime test yet (its TS interface and
        /// guard are not emitted generically), so it gets no descriptor.
        /// </summary>
        private static bool IsPlainObjectShape(INamedTypeSymbol type) =>
            !type.IsStatic
            && SymbolHelper.HasPlainObject(type)
            && !SymbolHelper.HasJsTuple(type)
            && type.TypeParameters.Length == 0;

        private static bool IsEmittedAsClass(INamedTypeSymbol type) =>
            !type.IsStatic
            && !SymbolHelper.HasPlainObject(type)
            && !SymbolHelper.HasJsTuple(type)
            && !SymbolHelper.IsPrimitiveBackedBranded(type)
            && !SymbolHelper.IsJsxComponent(type);
    }
}
