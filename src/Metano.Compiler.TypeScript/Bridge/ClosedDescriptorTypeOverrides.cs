using Metano.Compiler.IR;
using Metano.Compiler.TypeScript.Analysis;
using Metano.Compiler.TypeScript.AST;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// Spells the closed type a generic type's descriptor states (#910). It names what
/// the output can name there: a type parameter whose descriptor is in scope, and a
/// type that has a descriptor. Everything else reads <c>any</c>:
/// <list type="bullet">
///   <item>a type parameter with no descriptor, which a static member of the generic
///   class cannot name (TS2302);</item>
///   <item>a type with no descriptor, which may have no TypeScript declaration
///   (<c>Version</c>, TS2304);</item>
///   <item>a nullable argument, which a <c>notnull</c> or <c>class</c> constraint
///   (<c>T extends {}</c>) rejects while C# only warns (CS8714).</item>
/// </list>
/// </summary>
internal sealed class ClosedDescriptorTypeOverrides(
    RuntimeTypeReachabilityResult reachability,
    TsTypeParameterScope scope,
    IrToTsTypeOverrides? next
) : IrToTsTypeOverrides
{
    public TsType? TryResolve(IrTypeRef type) =>
        CanStateExactly(type) ? next?.TryResolve(type) : new TsAnyType();

    private bool CanStateExactly(IrTypeRef type) =>
        type switch
        {
            // A type position writes no read: an unheld parameter still has its name.
            IrTypeParameterRef parameter => parameter.Unheld is not null
                || TypeParameterTsResolver.Resolve(parameter, scope) is not null,
            IrNamedTypeRef named => HasNameableDescriptor(named),
            IrNullableTypeRef => false,
            _ => true,
        };

    private bool HasNameableDescriptor(IrNamedTypeRef named) =>
        BclExceptionClasses.IsBclException(named)
            ? IrToTsTypeMapper.ExceptionClasses.IsMapped(named)
            : IrToTsRuntimeTypeReferences.IsDescribable(named, reachability);
}
