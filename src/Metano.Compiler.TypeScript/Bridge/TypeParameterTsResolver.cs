using System.Globalization;
using Metano.Compiler.IR;
using Metano.Compiler.TypeScript.Analysis;
using Metano.Compiler.TypeScript.AST;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// Where a reified type parameter's runtime descriptor lives in TypeScript
/// (spec 011 W5-5(b)): a method's trailing <c>T$type</c> parameter, the arguments on a
/// class instance's prototype (<c>typeArgumentOf&lt;T&gt;(this, Box, i)</c>), or a
/// constructor/field-initializer's <c>$typeArgs?.[i] ?? UnknownType</c> read.
/// </summary>
internal enum TsTypeParameterScopeKind
{
    Method,
    Instance,
    CtorParam,
}

/// <summary>
/// One type parameter binding in the active TypeScript scope.
/// </summary>
internal sealed record TsTypeParameterBinding(
    string Name,
    TsTypeParameterScopeKind Scope,
    int Position,
    string? HiddenParameterName = null,
    string? ClassName = null,
    string TypeArgsParameterName = IrToTsClassBridge.TypeArgsParameterName
);

/// <summary>
/// Active scope mapping C# type parameter names to their runtime descriptor
/// bindings in TypeScript (spec 011 W5-5(g)).
/// </summary>
internal sealed class TsTypeParameterScope
{
    private readonly IReadOnlyDictionary<string, TsTypeParameterBinding> _bindings;

    public static readonly TsTypeParameterScope Empty = new(
        new Dictionary<string, TsTypeParameterBinding>(StringComparer.Ordinal)
    );

    /// <summary>
    /// The scope of a site that writes no read of a class type parameter: a runtime
    /// collection's type argument slot, which takes <c>UnknownType</c> where nothing
    /// describes the argument, and a dispatcher's type check, which admits any value.
    /// </summary>
    public static readonly TsTypeParameterScope Silent = new(
        new Dictionary<string, TsTypeParameterBinding>(StringComparer.Ordinal),
        isSilent: true
    );

    private TsTypeParameterScope(
        IReadOnlyDictionary<string, TsTypeParameterBinding> bindings,
        bool isSilent = false
    )
    {
        _bindings = bindings;
        IsSilent = isSilent;
    }

    /// <summary>
    /// Whether the site writes no read: a class parameter has no spelling there, and a
    /// read of an unheld one is not reported.
    /// </summary>
    public bool IsSilent { get; }

    /// <summary>
    /// Creates a scope from explicit <paramref name="bindings"/>; later entries
    /// shadow earlier ones with the same type parameter name.
    /// </summary>
    public static TsTypeParameterScope FromBindings(
        IEnumerable<TsTypeParameterBinding> bindings,
        TsTypeParameterScope? enclosing = null
    )
    {
        var map = enclosing is not null
            ? new Dictionary<string, TsTypeParameterBinding>(
                enclosing._bindings,
                StringComparer.Ordinal
            )
            : new Dictionary<string, TsTypeParameterBinding>(StringComparer.Ordinal);

        foreach (var binding in bindings)
            map[binding.Name] = binding;

        return map.Count == 0 ? Empty : new TsTypeParameterScope(map);
    }

    /// <summary>
    /// Binds a class's full-arity type parameters to the arguments its instances carry
    /// for <paramref name="className"/> (<c>typeArgumentOf&lt;T&gt;(this, Box, i)</c>).
    /// </summary>
    public static TsTypeParameterScope ForInstance(
        string className,
        IReadOnlyList<string> typeParameterNames
    ) =>
        FromBindings(
            typeParameterNames.Select(
                (name, index) =>
                    new TsTypeParameterBinding(
                        name,
                        TsTypeParameterScopeKind.Instance,
                        index,
                        ClassName: className
                    )
            )
        );

    /// <summary>
    /// Binds a class's full-arity type parameters to the constructor's
    /// <c>$typeArgs</c> parameter (<c>$typeArgs?.[i] ?? UnknownType</c>).
    /// </summary>
    public static TsTypeParameterScope ForCtorParam(
        IReadOnlyList<string> typeParameterNames,
        string typeArgsParameterName = IrToTsClassBridge.TypeArgsParameterName
    ) =>
        FromBindings(
            typeParameterNames.Select(
                (name, index) =>
                    new TsTypeParameterBinding(
                        name,
                        TsTypeParameterScopeKind.CtorParam,
                        index,
                        TypeArgsParameterName: typeArgsParameterName
                    )
            )
        );

    /// <summary>
    /// Looks up the binding for <paramref name="typeParameterName"/>, or
    /// <c>null</c> when the type parameter is not reified in this scope.
    /// </summary>
    public TsTypeParameterBinding? TryGet(string typeParameterName) =>
        _bindings.TryGetValue(typeParameterName, out var binding) ? binding : null;
}

/// <summary>
/// Single scope-aware <c>TypeParameter -&gt; TS</c> resolver (spec 011 W5-5(g)).
/// Lowers a reified type parameter reference according to its scope token
/// (<see cref="TsTypeParameterScopeKind"/>) and resolves nested type
/// references containing reified type parameters (e.g. <c>List&lt;T&gt;</c>,
/// <c>Box&lt;T&gt;</c>).
/// </summary>
internal static class TypeParameterTsResolver
{
    /// <summary>
    /// Resolves <paramref name="typeParameterName"/> in <paramref name="scope"/>,
    /// returning <c>null</c> when the type parameter is not reified in scope.
    /// </summary>
    public static TsExpression? ResolveParameter(
        string typeParameterName,
        TsTypeParameterScope scope
    )
    {
        if (scope.TryGet(typeParameterName) is not { } binding)
            return null;

        return binding.Scope switch
        {
            TsTypeParameterScopeKind.Method => new TsIdentifier(
                binding.HiddenParameterName ?? $"{binding.Name}$type"
            ),
            TsTypeParameterScopeKind.Instance => InstanceTypeArgument(binding),
            TsTypeParameterScopeKind.CtorParam => DefaultingTypeArg(
                binding.Position,
                binding.TypeArgsParameterName
            ),
            _ => null,
        };
    }

    /// <summary>
    /// <c>typeArgumentOf&lt;T&gt;(this, Box, i)</c>: the argument the instance's class is
    /// closed over, which throws on an instance created without it.
    /// </summary>
    private static TsExpression InstanceTypeArgument(TsTypeParameterBinding binding)
    {
        var className = binding.ClassName
            ?? throw new InvalidOperationException(
                $"Instance binding for '{binding.Name}' is missing its class."
            );

        return new TsCallExpression(
            new TsRuntimeHelperReference("typeArgumentOf"),
            [
                new TsIdentifier("this"),
                IrToTsExpressionBridge.TypeValueReference(className, origin: null),
                new TsLiteral(binding.Position.ToString(CultureInfo.InvariantCulture)),
            ],
            TypeArguments: [new TsNamedType(binding.Name)]
        );
    }

    /// <summary>
    /// Whether <paramref name="scope"/> can spell <paramref name="typeParameter"/>'s
    /// descriptor, reporting nothing. An unheld one has no spelling.
    /// </summary>
    public static bool HasDescriptor(
        IrTypeParameterRef typeParameter,
        TsTypeParameterScope scope
    ) =>
        typeParameter.Unheld is null
        && (
            scope.TryGet(typeParameter.Name) is not null
            || typeParameter.Scope is IrTypeParameterScope.Method
        );

    /// <summary>
    /// Resolves <paramref name="typeParameter"/> using <paramref name="scope"/>. A method's
    /// own parameter outside the scope names its hidden parameter. A read by code that holds
    /// no descriptor of it (<see cref="IrTypeParameterRef.Unheld"/>) reports MS0054: this is
    /// where the read would be written. Any other class parameter has no spelling without the
    /// binding of the class being emitted, so a site that passes a scope without it is a
    /// compiler defect. Returns <c>null</c> when the type parameter is not reified, and in a
    /// silent scope when no read can be written.
    /// </summary>
    public static TsExpression? Resolve(
        IrTypeParameterRef typeParameter,
        TsTypeParameterScope scope
    )
    {
        if (typeParameter.Unheld is { } unheld)
            return scope.IsSilent
                ? null
                : UnheldTypeParameterReads.Report(typeParameter.Name, unheld);

        if (ResolveParameter(typeParameter.Name, scope) is { } scoped)
            return scoped;

        return typeParameter.Scope switch
        {
            IrTypeParameterScope.Method => new TsIdentifier($"{typeParameter.Name}$type"),
            IrTypeParameterScope.Instance or IrTypeParameterScope.CtorParam => scope.IsSilent
                ? null
                : throw new InvalidOperationException(
                    $"Class type parameter '{typeParameter.Name}' has no binding at this emission site."
                ),
            _ => null,
        };
    }

    /// <summary>
    /// Resolves <paramref name="type"/> to its TypeScript runtime descriptor
    /// expression in <paramref name="scope"/>, or <c>null</c> when
    /// <paramref name="type"/> has no descriptor (an un-reified type parameter
    /// or an undescribable type).
    /// </summary>
    public static TsExpression? ResolveTypeRef(
        IrTypeRef type,
        string site,
        RuntimeTypeReachabilityResult reachability,
        TsTypeParameterScope scope
    ) => IrToTsRuntimeTypeReferences.Of(type, site, reachability, scope);

    /// <summary>
    /// Resolves <paramref name="type"/> as a generic/slot argument descriptor in
    /// <paramref name="scope"/>, falling back to <c>UnknownType</c> when it
    /// has no descriptor.
    /// </summary>
    public static TsExpression ResolveArgument(
        IrTypeRef type,
        string site,
        RuntimeTypeReachabilityResult reachability,
        TsTypeParameterScope scope
    ) => IrToTsRuntimeTypeReferences.ReifiedArgumentOf(type, site, reachability, scope);

    /// <summary>
    /// <c>($typeArgs?.[i] ?? UnknownType)</c>: reads a constructor's optional
    /// <c>$typeArgs</c> tuple element with <c>UnknownType</c> as the fallback
    /// when omitted (spec 011 W5-5(i)).
    /// </summary>
    public static TsExpression DefaultingTypeArg(
        int index,
        string typeArgsParameterName = IrToTsClassBridge.TypeArgsParameterName
    ) =>
        new TsParenthesized(
            new TsBinaryExpression(
                new TsElementAccess(
                    new TsIdentifier(typeArgsParameterName),
                    new TsLiteral(index.ToString(CultureInfo.InvariantCulture)),
                    Optional: true
                ),
                "??",
                new TsRuntimeHelperReference("UnknownType")
            )
        );
}
