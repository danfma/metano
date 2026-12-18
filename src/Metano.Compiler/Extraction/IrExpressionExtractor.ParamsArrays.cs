using Metano.Compiler.Diagnostics;
using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Metano.Compiler.Extraction;

/// <summary>
/// An array passed to a <c>params</c> parameter in normal form, whose value may be
/// <c>null</c> (#320, #739, #756, baseline FR-126).
/// </summary>
public sealed partial class IrExpressionExtractor
{
    /// <summary>
    /// The one lowering point of an array passed to a <c>params</c> parameter in normal
    /// form. A callee that <see cref="ReceivesParamsAsRestParameter">receives it through
    /// a rest parameter</see> cannot hold <c>null</c>, so it receives an empty array where
    /// C# passes <c>null</c>:
    /// <list type="bullet">
    ///   <item>a constant <c>null</c> (<c>f(null)</c>, <c>f((T[]?)null)</c>,
    ///   <c>f(default)</c>) is dropped: the result is <c>null</c>, which each caller
    ///   turns into its own empty form, reported as an MS0001 warning at the
    ///   argument;</item>
    ///   <item>any other value becomes <c>value ?? []</c>, unless it is
    ///   <see cref="IsProvablyNonNullArray">provably non-null</see>.</item>
    /// </list>
    /// Any other callee keeps the value, a constant <c>null</c> as the null literal: a
    /// Dart list parameter, a <c>[PlainObject]</c> property, an <c>[ObjectArgs]</c>
    /// method's property (which omits a constant <c>null</c> for its <c>= []</c>
    /// default, #739) and a BCL parameter hold <c>null</c>; an <c>[Emit]</c> template
    /// addresses the array by position; an <c>[Import]</c>, <c>[External]</c> or
    /// <c>[Ignore]</c> callee is not transpiled.
    /// </summary>
    private IrExpression? NormalizeNullParamsArray(
        IrExpression value,
        ExpressionSyntax syntax,
        IMethodSymbol callee
    )
    {
        var spreadsIntoRestParameter = ReceivesParamsAsRestParameter(callee);

        if (IsConstantNull(syntax))
            return DroppedOrNullLiteral(syntax, spreadsIntoRestParameter);

        return spreadsIntoRestParameter && !IsProvablyNonNullArray(syntax)
            ? WithEmptyArrayFallback(value)
            : value;
    }

    /// <summary>
    /// Whether a call passes <paramref name="argument"/> as the array itself to a
    /// <c>params</c> parameter (the normal form): Roslyn binds the slot as
    /// <see cref="ArgumentKind.Explicit"/> then, and as
    /// <see cref="ArgumentKind.ParamArray"/> when the call passes the elements.
    /// </summary>
    private static bool IsNormalFormParams(IArgumentOperation argument) =>
        argument is { ArgumentKind: ArgumentKind.Explicit, Parameter.IsParams: true };

    /// <summary>The method whose <c>params</c> parameter <paramref name="argument"/> binds.</summary>
    private static IMethodSymbol ParamsCalleeOf(IArgumentOperation argument) =>
        (IMethodSymbol)argument.Parameter!.ContainingSymbol;

    /// <summary>
    /// A normal-form <c>params</c> argument, marked to spread into the rest
    /// parameter; its value, which may be <c>null</c>, follows
    /// <see cref="NormalizeNullParamsArray"/>. A dropped array goes back to the null
    /// literal here: a backend with rest parameters leaves a spread <c>null</c> out of
    /// the call (TypeScript's <c>WithoutNullRestArray</c>), and the callee receives an
    /// empty array.
    /// </summary>
    private IrArgument AsSpreadParamsArray(
        IrArgument argument,
        ExpressionSyntax syntax,
        IMethodSymbol callee
    ) =>
        argument with
        {
            IsSpread = true,
            Value = NormalizeNullParamsArray(argument.Value, syntax, callee) ?? NullLiteral,
        };

    /// <summary>
    /// The <c>[ObjectArgs]</c> property value of an argument the source writes, or
    /// <c>null</c> to omit the property. An array passed to the <c>params</c> parameter
    /// in normal form follows <see cref="NormalizeNullParamsArray"/>, as on a positional
    /// call: the <c>create</c> factory spreads the property into the constructor's rest
    /// parameter, and its <c>= []</c> default fills only an omitted property, so a
    /// dropped array omits it, and so does a constant <c>null</c> passed to an
    /// <c>[ObjectArgs]</c> method (#739). A <c>params</c> span or collection is a
    /// required property the call site builds (spec 011 FR-059): its value is kept,
    /// and a <c>null</c> passed to a span is the empty span (<c>xs: []</c>).
    /// </summary>
    private IrExpression? ObjectArgsValueOf(IArgumentOperation argument, ExpressionSyntax syntax)
    {
        var value = Extract(syntax);

        if (!IsNormalFormParams(argument) || IsBuiltByCallSite(argument))
            return value;

        var normalized = NormalizeNullParamsArray(value, syntax, ParamsCalleeOf(argument));

        return normalized is IrLiteral { Kind: IrLiteralKind.Null } ? null : normalized;
    }

    /// <summary>
    /// Whether <paramref name="callee"/> receives its <c>params</c> array through a rest
    /// parameter: a transpiled method or constructor whose <c>params</c> parameter is
    /// an array (a <c>params</c> collection is constructed at the call site) on a
    /// target that lowers <c>params</c> to a rest parameter
    /// (<see cref="IrExtractionContext.LowersParamsToRestParameters"/>),
    /// unless the array <see cref="BindsParamsAsProperty">binds to a property</see>.
    /// </summary>
    private bool ReceivesParamsAsRestParameter(IMethodSymbol callee)
    {
        if (!_context.LowersParamsToRestParameters)
            return false;

        if (callee.Parameters is not [.., { IsParams: true, Type: IArrayTypeSymbol }])
            return false;

        if (!IsTranspiledCallee(callee))
            return false;

        return !BindsParamsAsProperty(callee);
    }

    /// <summary>
    /// Whether the <c>params</c> array of <paramref name="callee"/> becomes a property
    /// that holds <c>null</c>: the object literal a <c>[PlainObject]</c> construction
    /// builds, or the argument object an <c>[ObjectArgs]</c> method reads. An
    /// <c>[ObjectArgs]</c> constructor spreads its property into a rest parameter.
    /// </summary>
    private static bool BindsParamsAsProperty(IMethodSymbol callee) =>
        callee.MethodKind is MethodKind.Constructor
            ? callee.ContainingType.HasPlainObject()
            : callee.HasObjectArgs();

    /// <summary>
    /// Whether <paramref name="callee"/>'s declaration is emitted from this compilation
    /// or a transpiled package, and the call reaches it: not one that something else
    /// <see cref="IsProvidedElsewhere">provides</see>.
    /// </summary>
    private bool IsTranspiledCallee(IMethodSymbol callee)
    {
        if (callee.ContainingAssembly is not { } assembly)
            return false;

        if (!IsTranspiledAssembly(assembly))
            return false;

        return !IsProvidedElsewhere(callee);
    }

    private bool IsTranspiledAssembly(IAssemblySymbol assembly) =>
        SymbolEqualityComparer.Default.Equals(assembly, _semantic.Compilation.Assembly)
        || HasAssemblyTranspileAttribute(assembly);

    /// <summary>
    /// Whether the call does not reach a transpiled declaration of
    /// <paramref name="callee"/>, as <see cref="HasTranspiledDeclaration"/> decides for
    /// defaults: an <c>[Emit]</c> template takes its place, an <c>[Import]</c> or
    /// <c>[External]</c> binding provides it from JavaScript, or <c>[Ignore]</c> leaves
    /// it out, on the member or on any type that contains it (an ambient type
    /// included).
    /// </summary>
    private bool IsProvidedElsewhere(IMethodSymbol callee)
    {
        if (callee.HasEmit() || callee.HasIgnore(_target))
            return true;

        if (callee.HasImport() || callee.HasExternal())
            return true;

        for (var type = callee.ContainingType; type is not null; type = type.ContainingType)
        {
            if (IsTypeProvidedElsewhere(type))
                return true;
        }

        return false;
    }

    private bool IsTypeProvidedElsewhere(INamedTypeSymbol type)
    {
        if (type.HasImport() || type.IsAmbient())
            return true;

        return type.HasIgnore(_target);
    }

    /// <summary>
    /// Whether an array value is non-null by construction or by declaration, never by
    /// C# flow state,
    /// which is unsound for a null guard: what
    /// <see cref="ReferenceNullability.MayBeNullThroughVarLocalAssignments"/> proves (an array
    /// creation, a collection expression, a declaration non-nullable in a
    /// nullable-enabled context, a <c>var</c> local only ever assigned such values),
    /// or a <see cref="IsUnwrittenRestParameter">rest parameter its body never
    /// writes</see>. A value a user-defined conversion turns into the array is judged
    /// by the operator's declared result.
    /// </summary>
    private bool IsProvablyNonNullArray(ExpressionSyntax syntax) =>
        !ReferenceNullability.MayBeNullThroughVarLocalAssignments(_semantic, syntax)
        || IsUnwrittenRestParameter(syntax);

    /// <summary>
    /// A <c>params</c> parameter lowered to a rest parameter, which always holds an
    /// array, and that its body never writes (C# lets a <c>params</c> array be
    /// <c>null</c>, a rest parameter does not). Every caller fills it through
    /// <see cref="NormalizeNullParamsArray"/>, a <c>: this(...)</c> chain included
    /// (<see cref="WithChainedParamsArray"/>). A lambda's <c>params</c> does not
    /// count (a delegate type without <c>params</c> calls it with the array itself),
    /// nor an <c>[Inline]</c> member's, the attribute on it or its static class (its
    /// body takes the caller's argument as it is).
    /// </summary>
    private bool IsUnwrittenRestParameter(ExpressionSyntax syntax)
    {
        if (
            _semantic.GetSymbolInfo(syntax).Symbol
            is not IParameterSymbol { IsParams: true } parameter
        )
            return false;

        if (
            parameter.ContainingSymbol
            is not IMethodSymbol { MethodKind: not MethodKind.AnonymousFunction } method
        )
            return false;

        if (method.IsInlineMember() || !ReceivesParamsAsRestParameter(method))
            return false;

        return !ReferenceNullability.IsWrittenInItsMember(_semantic, parameter);
    }

    /// <summary>
    /// The arguments of a <c>: this(...)</c> chain with the array it passes to the
    /// target's <c>params</c> parameter in normal form normalized as on a call. The
    /// chain binds the parameter to a local rather than spreading into it, so a
    /// constant <c>null</c> becomes the empty array the target's rest parameter would
    /// have received, typed as the parameter (TypeScript cannot infer <c>[]</c>).
    /// </summary>
    private List<IrArgument> WithChainedParamsArray(
        List<IrArgument> args,
        ConstructorInitializerSyntax thisCall
    )
    {
        if (ChainedParamsSlotOf(thisCall) is not var (target, index))
            return args;

        var syntax = thisCall.ArgumentList.Arguments[index].Expression;

        var value = NormalizeNullParamsArray(args[index].Value, syntax, target)
            ?? EmptyParamsArrayOf(target, syntax);

        return [.. args.Take(index), args[index] with { Value = value }, .. args.Skip(index + 1)];
    }

    /// <summary>
    /// The constructor a <c>: this(...)</c> chain targets and the position of the
    /// argument it passes to that constructor's <c>params</c> parameter in normal form;
    /// <c>null</c> when it passes the elements, or nothing.
    /// </summary>
    private (IMethodSymbol Target, int Index)? ChainedParamsSlotOf(
        ConstructorInitializerSyntax thisCall
    ) =>
        _semantic.GetSymbolInfo(thisCall).Symbol is IMethodSymbol target
        && NormalFormParamsArgumentIndex(thisCall.ArgumentList.Arguments) is { } index
            ? (target, index)
            : null;

    /// <summary>
    /// A constant <c>null</c> array: dropped (<c>null</c>, reported) for a rest
    /// parameter, the null literal for a callee that holds it.
    /// </summary>
    private static IrExpression? DroppedOrNullLiteral(
        ExpressionSyntax syntax,
        bool spreadsIntoRestParameter
    )
    {
        if (!spreadsIntoRestParameter)
            return NullLiteral;

        ReportNullParamsArray(syntax);

        return null;
    }

    /// <summary>
    /// The empty array a rest parameter of <paramref name="target"/> receives,
    /// typed with its element type.
    /// </summary>
    private IrArrayLiteral EmptyParamsArrayOf(IMethodSymbol target, ExpressionSyntax site) =>
        new([], ElementType: MapTypeWithReifiedScope(ParamsElementTypeOf(target), site));

    private static ITypeSymbol ParamsElementTypeOf(IMethodSymbol callee) =>
        ((IArrayTypeSymbol)callee.Parameters[^1].Type).ElementType;

    private bool IsConstantNull(ExpressionSyntax syntax) =>
        _semantic.GetConstantValue(syntax) is { HasValue: true, Value: null };

    /// <summary>
    /// <c>array ?? []</c>. A <c>!</c> asserts a value the fallback then tests, so it is
    /// dropped under it: <c>arr ?? []</c>, not <c>arr! ?? []</c> (TS2869).
    /// </summary>
    private static IrExpression WithEmptyArrayFallback(IrExpression array) =>
        new IrBinaryExpression(
            WithoutNonNullAssertion(array),
            IrBinaryOp.NullCoalescing,
            new IrArrayLiteral([])
        );

    private static void ReportNullParamsArray(ExpressionSyntax argument) =>
        ExtractionDiagnostics.Report(
            new MetanoDiagnostic(
                MetanoDiagnosticSeverity.Warning,
                DiagnosticCodes.UnsupportedFeature,
                $"'{argument}' passes a null array to a params parameter: a rest parameter "
                    + "cannot hold null, so the callee receives an empty array.",
                argument.GetLocation()
            )
        );
}
