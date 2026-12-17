using Metano.Compiler.IR;
using Metano.Compiler.TypeScript.AST;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// Converts an <see cref="IrInterfaceDeclaration"/> to a TypeScript
/// <see cref="TsInterface"/> declaration. An overload group declares its
/// dispatcher signatures and, after the interface's methods, one fast-path
/// signature per overload (spec 013 FR-031), which implementers emit under
/// the same names. A method that overloads a base interface's method of its
/// name re-declares the inherited signatures beside it, since a TS interface
/// member replaces the base member of its name instead of adding overloads.
/// </summary>
public static class IrToTsInterfaceBridge
{
    public static void Convert(
        IrInterfaceDeclaration ir,
        List<TsTopLevel> statements,
        string? nameOverride = null
    ) => Convert(ir, statements, nameOverride, TsInterfaceFastPaths.Of(ir));

    internal static void Convert(
        IrInterfaceDeclaration ir,
        List<TsTopLevel> statements,
        string? nameOverride,
        TsInterfaceFastPaths fastPaths
    )
    {
        var properties = new List<TsProperty>();
        var methods = new List<TsInterfaceMethod>();

        if (ir.Members is not null)
        {
            foreach (var member in ir.Members)
            {
                switch (member)
                {
                    case IrPropertyDeclaration prop:
                        properties.Add(ConvertProperty(prop));
                        break;

                    case IrMethodDeclaration method:
                        methods.Add(ConvertMethod(method));
                        methods.AddRange((method.InheritedOverloads ?? []).Select(ConvertMethod));
                        break;

                    // Events in interfaces are not currently rendered by the legacy
                    // transformer; skip them for output parity.
                }
            }

            methods.AddRange(
                ir.Members.OfType<IrMethodDeclaration>()
                    .Where(method => method.OverloadName is not null)
                    .Select(method =>
                        ConvertMethod(method) with
                        {
                            Name = fastPaths.NameOf(method),
                        }
                    )
            );
        }

        // A transformer-provided override (e.g.,
        // `--strip-interface-prefix`) takes precedence over the naming
        // policy so the emitted declaration matches the name the
        // transformer already registered in `TypeNamesBySymbol` (and
        // consequently the file name + import collector).
        var tsName = nameOverride ?? IrToTsNamingPolicy.ToTypeName(ir.Name, ir.Attributes);
        var typeParams = IrToTsTypeParameterMapper.ConvertDeclared(ir);
        var extends = BuildExtends(ir.BaseInterfaces);

        statements.Add(
            new TsInterface(
                tsName,
                properties,
                TypeParameters: typeParams,
                Methods: methods.Count > 0 ? methods : null,
                Extends: extends
            )
        );
    }

    /// <summary>
    /// Convert IR base-interface references into TS extends entries.
    /// Delegates to <see cref="IrToTsClassBridge.ConvertHeritageList"/>
    /// so the same filtering and array-shorthand normalization apply
    /// to both <c>extends</c> (interface) and <c>implements</c>
    /// (class) clauses.
    /// </summary>
    public static IReadOnlyList<TsType>? BuildExtends(IReadOnlyList<IrTypeRef>? baseInterfaces) =>
        IrToTsClassBridge.ConvertHeritageList(
            IrToTsIterationProtocolBridge.ExtendedInterfaces(baseInterfaces)
        );

    private static TsProperty ConvertProperty(IrPropertyDeclaration prop)
    {
        var name = IrToTsNamingPolicy.ToDeclaredDataMemberName(prop.Name, prop.Attributes);
        var type = IrToTsTypeMapper.Map(prop.Type);
        var isReadonly = prop.Accessors == IrPropertyAccessors.GetOnly;
        return new TsProperty(name, type, isReadonly, Optional: prop.IsOptional);
    }

    private static TsInterfaceMethod ConvertMethod(IrMethodDeclaration method)
    {
        var name = TsClassMemberTable.MethodNameOf(method);
        var returnType = IrToTsTypeMapper.Map(method.ReturnType);

        var parameters = method
            .Parameters.Select(p => new TsParameter(
                IrToTsNamingPolicy.ToParameterName(p.Name),
                IrToTsTypeMapper.MapParameterType(p),
                Optional: p.IsOptional,
                Rest: p.IsRestParams
            ))
            .ToList();

        var allParameters = IrToTsClassBridge.InsertReifiedParameters(
            parameters,
            method.ReifiedTypeParameters,
            asOptionalSignature: true
        );
        var typeParams = ConvertTypeParameters(method.TypeParameters);
        return new TsInterfaceMethod(name, allParameters, returnType, typeParams);
    }

    private static IReadOnlyList<TsTypeParameter>? ConvertTypeParameters(
        IReadOnlyList<IrTypeParameter>? typeParameters
    ) => IrToTsTypeParameterMapper.Convert(typeParameters);
}
