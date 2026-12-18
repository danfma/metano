using System.Diagnostics.CodeAnalysis;
using Metano.Compiler.Analysis;
using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Metano.Compiler.Extraction;

/// <summary>
/// The collection initializers of the stage 011c <c>List</c>, <c>HashSet</c>
/// and <c>Dictionary</c> (spec 011 FR-007, contracts/runtime-collections.md §
/// Compiler contract) and of the stage 011h sorted and concurrent classes
/// (FR-054): <c>new List&lt;T&gt; { a, b }</c>,
/// <c>new Dictionary&lt;K, V&gt; { { k, v } }</c> and <c>{ [k] = v }</c>, after
/// any of their constructors, become one <see cref="IrCollectionInitialization"/>
/// that the target lowers to a factory, with no let-bound instance. A target
/// that keeps native collections, a derived class, and an initializer whose
/// elements are not all plain <c>Add</c> calls (or all plain index writes) keep
/// the general initializer lowering.
/// </summary>
public sealed partial class IrExpressionExtractor
{
    private IrCollectionInitialization? TryExtractCollectionInitialization(
        IrExpression creation,
        ITypeSymbol? createdType,
        InitializerExpressionSyntax initializer
    )
    {
        if (
            FactoryCollectionOf(createdType, initializer)
            is not
            (var named, var type, var operation)
        )
            return null;

        var form = initializer.IsKind(SyntaxKind.CollectionInitializerExpression)
            ? IrCollectionInitializerForm.Add
            : IrCollectionInitializerForm.Assign;

        var elements =
            form is IrCollectionInitializerForm.Add
                ? AddElementsOf(initializer, named)
                : AssignElementsOf(initializer, type);

        if (elements is null)
            return null;

        var construction = ConstructionOf(operation.Constructor);

        if (construction is IrCollectionConstruction.Other && !InitializesAfterAnyConstructor(type))
            return null;

        return new IrCollectionInitialization(
            creation,
            type,
            form,
            construction,
            construction is IrCollectionConstruction.ComparerOnly
                ? (creation as IrNewExpression)?.Arguments[0].Value
                : null,
            elements
        );
    }

    /// <summary>
    /// The created collection when it is one whose initializer lowers to a
    /// factory (a <c>List</c>, <c>HashSet</c> or <c>Dictionary</c> created by
    /// an object creation): its symbol, its IR type and the creation;
    /// <c>null</c> for any other creation.
    /// </summary>
    private (
        INamedTypeSymbol Symbol,
        IrCollectionTypeRef Type,
        IObjectCreationOperation Creation
    )? FactoryCollectionOf(ITypeSymbol? createdType, InitializerExpressionSyntax initializer) =>
        createdType is INamedTypeSymbol named
        && HasInitializerFactory(named)
        && MapNonNullType(named) is IrCollectionTypeRef type
        && _semantic.GetOperation(initializer.Parent!) is IObjectCreationOperation operation
            ? (named, type, operation)
            : null;

    private static bool HasInitializerFactory(INamedTypeSymbol type) =>
        CollectionKindResolver.KindOf(type)
            is IrCollectionKind.List
                or IrCollectionKind.HashSet
                or IrCollectionKind.Dictionary
                or IrCollectionKind.SortedSet
                or IrCollectionKind.SortedDictionary
                or IrCollectionKind.SortedList
                or IrCollectionKind.ConcurrentDictionary;

    /// <summary>
    /// Whether an initializer of <paramref name="type"/> becomes the node
    /// after any of its constructors: the stage 011c classes (spec 011 FR-007).
    /// The stage 011h classes (FR-054) take it only after the parameterless
    /// or comparer constructor, the forms their factories build; after any
    /// other constructor the initializer keeps the general lowering.
    /// </summary>
    private static bool InitializesAfterAnyConstructor(IrCollectionTypeRef type) =>
        type.Kind
            is IrCollectionKind.List
                or IrCollectionKind.HashSet
                or IrCollectionKind.Dictionary;

    /// <summary>
    /// The values of each <c>Add</c> element, or <c>null</c> when an element
    /// binds anything but the collection's own <c>Add</c>.
    /// </summary>
    private List<IReadOnlyList<IrExpression>>? AddElementsOf(
        InitializerExpressionSyntax initializer,
        INamedTypeSymbol collection
    )
    {
        foreach (var element in initializer.Expressions)
        {
            var add = _semantic.GetCollectionInitializerSymbolInfo(element).Symbol as IMethodSymbol;

            var isOwnAdd =
                IsInstanceAdd(add)
                && SymbolEqualityComparer.Default.Equals(
                    add.ContainingType.OriginalDefinition,
                    collection.OriginalDefinition
                );

            if (!isOwnAdd)
                return null;
        }

        return
        [
            .. initializer.Expressions.Select(element =>
                (IReadOnlyList<IrExpression>)[.. AddArguments(element).Select(Extract)]
            ),
        ];
    }

    /// <summary>
    /// The key and value of each <c>[k] = v</c> element of a dictionary, or
    /// <c>null</c> when an element is anything else (a member, a nested
    /// initializer, several indices, a list).
    /// </summary>
    private List<IReadOnlyList<IrExpression>>? AssignElementsOf(
        InitializerExpressionSyntax initializer,
        IrCollectionTypeRef type
    )
    {
        if (
            type.Kind is IrCollectionKind.ImmutableDictionaryBuilder
            || !IrCollectionKinds.IsKeyed(type.Kind)
        )
            return null;

        var isPlainIndexWrite = initializer.Expressions.All(element =>
            element
                is AssignmentExpressionSyntax
                {
                    Left: ImplicitElementAccessSyntax { ArgumentList.Arguments.Count: 1 },
                    Right: not InitializerExpressionSyntax,
                }
        );

        if (!isPlainIndexWrite)
            return null;

        return
        [
            .. initializer
                .Expressions.Cast<AssignmentExpressionSyntax>()
                .Select(element =>
                    (IReadOnlyList<IrExpression>)
                        [
                            Extract(
                                ((ImplicitElementAccessSyntax)element.Left)
                                    .ArgumentList
                                    .Arguments[0]
                                    .Expression
                            ),
                            Extract(element.Right),
                        ]
                ),
        ];
    }

    private static IrCollectionConstruction ConstructionOf(IMethodSymbol? constructor) =>
        constructor?.Parameters switch
        {
            [] => IrCollectionConstruction.Parameterless,
            [{ Type: INamedTypeSymbol { Name: "IEqualityComparer" or "IComparer" } }] =>
                IrCollectionConstruction.ComparerOnly,
            _ => IrCollectionConstruction.Other,
        };

    /// <summary>
    /// Whether a call to <paramref name="symbol"/> builds the value of its
    /// <c>params</c> parameter: a C# 13 <c>params</c> collection (<c>params
    /// List&lt;T&gt; xs</c>, not an array) for a target whose collections are
    /// runtime classes, or a <c>params</c> span of a method the toolchain declares
    /// (spec 011 FR-059). The declaration side of the same decision is
    /// <see cref="IrParameter.IsRestParams"/>: the toolchain declares exactly the
    /// methods this answers for, so the two agree.
    /// </summary>
    private bool BuildsParamsAtCallSite(IMethodSymbol symbol)
    {
        if (symbol.Parameters is not [.., { IsParams: true } parameter])
            return false;

        if (SpanTypes.IsSpan(parameter.Type))
            return IsToolchainDeclaredCallee(symbol);

        return !_context.KeepsNativeCollections
            && MapNonNullType(parameter.Type) is IrCollectionTypeRef or IrIterableTypeRef;
    }

    /// <summary>
    /// Whether the toolchain emits <paramref name="method"/>'s declaration, so its
    /// <c>params</c> span is declared as one value (<see cref="IrParameter.IsRestParams"/>).
    /// A BCL method keeps its elements one by one: its declarative mappings address
    /// them by position. So does a hand-written binding, whose JavaScript side
    /// declares its own signature.
    /// </summary>
    private bool IsToolchainDeclaredCallee(IMethodSymbol method) =>
        method.ContainingType is { } type
        && SymbolHelper.IsToolchainDeclared(type, _semantic.Compilation.Assembly)
        && !IsHandWrittenBinding(method);

    private static bool IsHandWrittenBinding(IMethodSymbol method) =>
        method.HasEmit() || method.HasImport() || method.HasExternal();

    /// <summary>
    /// A call whose <c>params</c> value the call site builds
    /// (<see cref="BuildsParamsAtCallSite"/>): in the expanded form (<c>F(a, b)</c>,
    /// <c>F(first: 1, rest: 2)</c>) the elements the call passes become the value C#
    /// builds, an <see cref="IrArrayLiteral"/> with its
    /// <see cref="IrArrayLiteral.TargetCollection"/> (a <c>List</c>, a read-only
    /// adopted array, a plain array for <c>IEnumerable&lt;T&gt;</c> or a span), a
    /// <c>HashSet</c> construction or the string of a <c>params
    /// ReadOnlySpan&lt;char&gt;</c>, in the place of the first element; the normal
    /// form (<c>F(xs)</c>) passes the value unchanged, with no array spread. An
    /// omitted value follows the arguments a positional call passes, after the
    /// defaults of the optional parameters it omits before it
    /// (<see cref="OmittedDefault"/>); a construction or a constructor initializer
    /// that names its arguments gets it named, placed by the normalization that
    /// follows, and an invocation that names them gets it from
    /// <see cref="WithOmittedParamsCollection"/>, after every argument it
    /// evaluates.
    /// </summary>
    private void BuildParamsValue(
        List<IrArgument> args,
        IMethodSymbol symbol,
        SeparatedSyntaxList<ArgumentSyntax> syntaxArgs
    )
    {
        if (ParamsElementPositionsOf(syntaxArgs, symbol) is not { } positions)
            return;

        if (positions.Count == 0)
        {
            AppendOmittedParamsValue(args, symbol, syntaxArgs);

            return;
        }

        var parameter = symbol.Parameters[^1];
        var elements = positions.Select(position => args[position].Value).ToList();
        var slot = positions[0];
        var name = args[slot].Name;

        foreach (var position in positions.OrderDescending())
            args.RemoveAt(position);

        args.Insert(slot, new IrArgument(ParamsCollectionOf(parameter, elements), name));
    }

    /// <summary>
    /// The empty value of an omitted <c>params</c> parameter, appended to
    /// <paramref name="args"/> (see <see cref="BuildParamsValue"/>).
    /// </summary>
    private void AppendOmittedParamsValue(
        List<IrArgument> args,
        IMethodSymbol symbol,
        SeparatedSyntaxList<ArgumentSyntax> syntaxArgs
    )
    {
        var parameter = symbol.Parameters[^1];
        var value = ParamsCollectionOf(parameter, []);

        if (!syntaxArgs.Any(argument => argument.NameColon is not null))
        {
            var omitted = symbol.Parameters.Skip(args.Count).SkipLast(1);

            args.AddRange(omitted.Select(optional => OmittedDefault(symbol, optional)));
            args.Add(new IrArgument(value));

            return;
        }

        if (syntaxArgs.First().Parent?.Parent is not InvocationExpressionSyntax)
            args.Add(new IrArgument(value, parameter.Name));
    }

    /// <summary>
    /// The positions, among <paramref name="syntaxArgs"/>, of the elements a call
    /// passes to the <c>params</c> parameter of <paramref name="symbol"/> in the
    /// expanded form (none when it omits them); <c>null</c> in the normal form,
    /// where one argument passes the value itself. An element is found by the
    /// argument that contains it (Roslyn's element syntax drops parentheses and
    /// <c>checked</c>); without a bound operation, or when an element is not
    /// found, the positional arguments from the <c>params</c> parameter's position.
    /// </summary>
    private List<int>? ParamsElementPositionsOf(
        SeparatedSyntaxList<ArgumentSyntax> syntaxArgs,
        IMethodSymbol symbol
    )
    {
        var first = symbol.Parameters.Length - 1;
        var positional = Enumerable.Range(first, Math.Max(0, syntaxArgs.Count - first)).ToList();

        if (ParamsArgumentOf(syntaxArgs, symbol) is not { } bound)
            return positional;

        if (bound.ArgumentKind is not ArgumentKind.ParamCollection)
            return null;

        var positions = (ParamsCollectionElementsOf(bound) ?? [])
            .Select(element =>
                syntaxArgs.IndexOf(argument => argument.Span.Contains(element.Syntax.Span))
            )
            .ToList();

        return positions.Contains(-1) ? positional : positions;
    }

    /// <summary>
    /// The argument Roslyn binds to the <c>params</c> parameter of the call
    /// <paramref name="syntaxArgs"/> belong to; <c>null</c> when the call writes
    /// no argument or is not bound to an invocation or a creation.
    /// </summary>
    private IArgumentOperation? ParamsArgumentOf(
        SeparatedSyntaxList<ArgumentSyntax> syntaxArgs,
        IMethodSymbol symbol
    )
    {
        var parameter = symbol.Parameters[^1];

        var arguments = syntaxArgs.FirstOrDefault()?.Parent?.Parent is { } call
            ? WrittenArgumentsOf(_semantic.GetOperation(call))
            : null;

        return arguments?.FirstOrDefault(argument =>
            argument.Parameter is { IsParams: true } bound && bound.Name == parameter.Name
        );
    }

    /// <summary>
    /// The value C# builds for a <c>params</c> collection or span parameter from
    /// <paramref name="elements"/>: the string of a <c>params
    /// ReadOnlySpan&lt;char&gt;</c> (<see cref="StringOfChars"/>), a set
    /// construction, or an <see cref="IrArrayLiteral"/> with the collection it
    /// targets (none for a span, which is the array itself).
    /// </summary>
    private IrExpression ParamsCollectionOf(
        IParameterSymbol parameter,
        IReadOnlyList<IrExpression> elements
    )
    {
        if (SpanTypes.IsReadOnlyCharSpan(parameter.Type))
            return StringOfChars(elements);

        var literal = new IrArrayLiteral(elements);

        return
            parameter.Type is INamedTypeSymbol named
            && CollectionKindResolver.KindOf(named) is { } kind
            && IrCollectionKinds.IsSet(kind)
            ? new IrNewExpression(
                MapNonNullType(named),
                elements.Count == 0 ? [] : [new IrArgument(literal)]
            )
            : literal with
            {
                TargetCollection = TargetCollectionOf(parameter.Type),
            };
    }

    /// <summary>
    /// <paramref name="value"/> viewed as the list interface C# converts the
    /// array <paramref name="expression"/> to implicitly (spec 011 FR-003):
    /// an <see cref="IrArrayToCollectionConversion"/>; unchanged for any other
    /// expression.
    /// </summary>
    private IrExpression WithArrayToCollectionConversion(
        ExpressionSyntax expression,
        IrExpression value
    )
    {
        var info = _semantic.GetTypeInfo(expression);

        return ArrayToCollectionConversionOf(value, info.Type, info.ConvertedType) ?? value;
    }

    /// <summary>
    /// <paramref name="value"/> converted from the array <paramref name="source"/> to
    /// the list interface <paramref name="target"/>
    /// (<c>IList&lt;T&gt;</c>, <c>ICollection&lt;T&gt;</c>,
    /// <c>IReadOnlyList&lt;T&gt;</c>, <c>IReadOnlyCollection&lt;T&gt;</c>), with the
    /// array's own element type; <c>null</c> for any other pair.
    /// </summary>
    private IrArrayToCollectionConversion? ArrayToCollectionConversionOf(
        IrExpression value,
        ITypeSymbol? source,
        ITypeSymbol? target
    )
    {
        if (
            source is not IArrayTypeSymbol array
            || target is not INamedTypeSymbol named
            || !IsListInterface(named)
            || MapNonNullType(named) is not IrCollectionTypeRef collection
        )
            return null;

        return new IrArrayToCollectionConversion(value, collection)
        {
            SourceElementType = MapNonNullType(array.ElementType),
        };
    }

    private static bool IsListInterface(INamedTypeSymbol type) =>
        CollectionKindResolver.KindOf(type)
            is IrCollectionKind.IList
                or IrCollectionKind.ICollection
                or IrCollectionKind.IReadOnlyList
                or IrCollectionKind.IReadOnlyCollection;

    /// <summary>
    /// An explicit cast to a list interface (spec 011 FR-003, data-model § 2
    /// B3): from an array it views the array as a fixed-size list; from a type
    /// that is neither an array nor a stage 011c collection (<c>object</c>,
    /// <c>IEnumerable&lt;T&gt;</c>) the value may be a native array at run
    /// time, an <see cref="IrListInterfaceCast"/>. <c>null</c> for any other
    /// cast.
    /// </summary>
    private IrExpression? TryExtractListInterfaceCast(
        CastExpressionSyntax cast,
        IrExpression inner,
        ITypeSymbol sourceType,
        ITypeSymbol targetType
    )
    {
        if (targetType is not INamedTypeSymbol named || !IsListInterface(named))
            return null;

        if (ArrayToCollectionConversionOf(inner, sourceType, targetType) is { } conversion)
            return conversion;

        if (IsStageCollectionOrImplementer(sourceType))
            return null;

        return MapNonNullType(named) is IrCollectionTypeRef collection
            ? new IrListInterfaceCast(inner, collection, ExtractTargetType(cast))
            {
                TargetClrTypeName = ClrTypeName.Of(named),
            }
            : null;
    }

    /// <summary>
    /// Whether a value of <paramref name="type"/> is never a native array: a
    /// stage 011c collection, a class deriving from one, or a class or struct
    /// implementing a list interface itself.
    /// </summary>
    private static bool IsStageCollectionOrImplementer(ITypeSymbol type)
    {
        for (var named = type as INamedTypeSymbol; named is not null; named = named.BaseType)
        {
            if (CollectionKindResolver.KindOf(named) is not null)
                return true;
        }

        return type.TypeKind is TypeKind.Class or TypeKind.Struct
            && type.AllInterfaces.Any(IsListInterface);
    }

    /// <summary>
    /// Whether a call to <paramref name="symbol"/> passes the value of an omitted
    /// <c>params</c> parameter as an argument of its own: the call site builds it
    /// (<see cref="BuildsParamsAtCallSite"/>), and the method is not
    /// <c>[ObjectArgs]</c>, whose argument object already holds it as a property.
    /// </summary>
    private bool AppendsOmittedParamsValue([NotNullWhen(true)] IMethodSymbol? symbol)
    {
        if (symbol is null || SymbolHelper.HasObjectArgs(symbol))
            return false;

        return BuildsParamsAtCallSite(symbol);
    }

    /// <summary>
    /// <paramref name="args"/>, in parameter order, with the value of an omitted
    /// <c>params</c> parameter appended when <paramref name="callee"/> builds it
    /// at the call site and <paramref name="invocation"/> names its arguments
    /// (<see cref="WithOmittedParamsCollection"/>), for a call that keeps no
    /// evaluation order of its own.
    /// </summary>
    private IReadOnlyList<IrArgument> WithOmittedParamsValue(
        InvocationExpressionSyntax invocation,
        IMethodSymbol callee,
        IReadOnlyList<IrArgument> args
    ) =>
        BuildsParamsAtCallSite(callee)
            ? WithOmittedParamsCollection(invocation, [.. args], order: null).Args
            : args;

    /// <summary>
    /// <paramref name="args"/> with the empty collection C# passes for an
    /// omitted <c>params</c> collection when the call names its arguments (the
    /// positional form builds it in <see cref="BuildParamsValue"/>),
    /// appended last, after every argument the source evaluates.
    /// </summary>
    private (List<IrArgument> Args, IReadOnlyList<int>? Order) WithOmittedParamsCollection(
        InvocationExpressionSyntax invocation,
        List<IrArgument> args,
        IReadOnlyList<int>? order
    )
    {
        var omitted =
            invocation.ArgumentList.Arguments.Any(argument => argument.NameColon is not null)
            && _semantic.GetOperation(invocation) is IInvocationOperation operation
                ? operation.Arguments.FirstOrDefault(argument =>
                    argument.ArgumentKind is ArgumentKind.ParamCollection
                    && IsOmittedParams(argument)
                )
                : null;

        if (omitted?.Parameter is not { } parameter)
            return (args, order);

        return (
            [.. args, new IrArgument(ParamsCollectionOf(parameter, []))],
            order is null ? null : [.. order, args.Count]
        );
    }
}
