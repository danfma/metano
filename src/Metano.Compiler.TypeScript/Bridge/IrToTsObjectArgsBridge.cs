using Metano.Compiler.IR;
using Metano.Compiler.Mappings;
using Metano.Compiler.TypeScript.AST;
using Metano.Compiler.TypeScript.Transformation;

namespace Metano.Compiler.TypeScript.Bridge;

/// <summary>
/// Lowers <c>[ObjectArgs]</c>-annotated parameter lists into the synthetic
/// <c>args: { p1: T1; p2?: T2 }</c> shape plus the destructuring header
/// statement. Shared by module-function and class-method emission.
/// </summary>
/// <remarks>
/// Every C# parameter becomes a field on the synthesized object type;
/// optional ones (<see cref="IrParameter.IsOptional"/> or carrying a
/// default value) render with the <c>?:</c> suffix so callers may omit
/// them. The destructure header restores the original parameter names so
/// the lowered body keeps working unchanged.
/// </remarks>
internal static class IrToTsObjectArgsBridge
{
    public static bool HasObjectArgs(IReadOnlyList<IrAttribute>? attributes) =>
        attributes is { Count: > 0 } list
        && list.Any(a => a.Name is "ObjectArgsAttribute" or "ObjectArgs");

    /// <param name="parameters">The parameters the object carries.</param>
    /// <param name="bclRegistry">The declarative mappings default values lower through.</param>
    /// <param name="spreadsParams">
    /// Whether the <c>params</c> property is spread into a rest parameter (a
    /// constructor's <c>create</c> factory), so it is typed without <c>| null</c>, as
    /// the rest parameter is (baseline FR-126): call sites pass <c>arr ?? []</c>. A
    /// method reads the property itself, which holds <c>null</c> as in C#.
    /// </param>
    public static (TsParameter ArgsParam, TsRawStatement DestructureHeader) BuildArgsParam(
        IReadOnlyList<IrParameter> parameters,
        DeclarativeMappingRegistry? bclRegistry,
        bool spreadsParams = false
    )
    {
        // Structured TsObjectType (vs. a raw-text TsNamedType) keeps nested
        // type references visible to the import collector — e.g. an
        // [ObjectArgs] factory whose field type lives in another file
        // ("children: Widget[]") only emits the Widget import when the
        // collector can recurse into the field's TsType node.
        var fields = new List<TsObjectTypeField>();
        var destructuringFragments = new List<string>();

        foreach (var p in parameters)
        {
            var (field, destructuringFragment) = BuildArgsObjectField(
                p,
                bclRegistry,
                spreadsParams
            );

            fields.Add(field);
            destructuringFragments.Add(destructuringFragment);
        }

        var argsParam = new TsParameter("args", new TsObjectType(fields));
        // TODO: replace with a structured TsDestructuringDeclaration once the
        // AST gains one — rendering the header as raw text is the same defect
        // we just fixed on the parameter-type side.
        var destructure = new TsRawStatement(
            "const { " + string.Join(", ", destructuringFragments) + " } = args;"
        );
        return (argsParam, destructure);
    }

    private static (TsObjectTypeField Field, string DestructuringFragment) BuildArgsObjectField(
        IrParameter parameter,
        DeclarativeMappingRegistry? bclRegistry,
        bool spreadsParams
    )
    {
        // The wire key is the camelCased name — ToCamelCase escapes a reserved
        // word only when it re-cases an uppercase first letter, so `Of` keys
        // `of_` while `of` keys `of`. The local binding the body reads always
        // escapes, so it is aliased in the destructure when the two differ
        // (`const { of: of_ = 0 } = args;`).
        var key = TypeScriptNaming.ToCamelCase(parameter.Name);
        var binding = IrToTsNamingPolicy.ToParameterName(parameter.Name);
        var isParamsArray = parameter.ParamsElementType is not null;
        var type = IrToTsTypeMapper.Map(FieldTypeOf(parameter, spreadsParams && isParamsArray));
        var isOptional = parameter.CanBeOmitted || isParamsArray;
        var field = new TsObjectTypeField(key, type, isOptional);

        var bindingFragment = key == binding ? key : $"{key}: {binding}";

        var defaultSuffix =
            parameter.HasDefaultValue && parameter.DefaultValue is not null
                ? $" = {RenderDefaultValue(parameter.DefaultValue, bclRegistry)}"
            : isParamsArray ? " = []"
            : "";

        return (field, $"{bindingFragment}{defaultSuffix}");
    }

    private static IrTypeRef FieldTypeOf(IrParameter parameter, bool isSpreadParamsArray) =>
        isSpreadParamsArray && parameter.Type is IrNullableTypeRef nullable
            ? nullable.Inner
            : parameter.Type;

    private static string RenderDefaultValue(
        IrExpression defaultValue,
        DeclarativeMappingRegistry? bclRegistry
    ) =>
        Printer
            .RenderExpression(
                IrToTsExpressionBridge.Map(defaultValue, IrToTsBridgeContext.For(bclRegistry))
            )
            .Trim();
}
