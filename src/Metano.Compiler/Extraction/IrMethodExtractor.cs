using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Extraction;

/// <summary>
/// Builds an <see cref="IrMethodDeclaration"/> from a Roslyn <see cref="IMethodSymbol"/>.
/// Extracts the full signature (name, parameters, return type, type parameters) plus
/// semantic flags (async, generator, operator kind, virtual/override/abstract/sealed).
/// Method bodies are left null and filled in when statement extraction is available.
/// </summary>
public static class IrMethodExtractor
{
    public static IrMethodDeclaration Extract(
        IMethodSymbol method,
        IrExtractionContext? context = null
    )
    {
        context ??= IrExtractionContext.Empty;
        var originResolver = context.OriginResolver;
        var compilation = context.Compilation;
        var target = context.Target;

        var hasYield = DetectYield(method);

        OutParameterFlow.ReportOverloadCollision(method);

        var returnType = hasYield
            ? IrTypeRefMapper.MapForGeneratorReturn(method.ReturnType, originResolver, target)
            : IrTypeRefMapper.Map(method.ReturnType, originResolver, target);

        // One map covers the parameters and the body: the walk's root is the
        // whole method declaration, so a collision between a parameter and a
        // body local renames one name both halves agree on (#398).
        var localNames = LocalBindingDisambiguator.ForMember(method, context);

        var parameters = method
            .Parameters.Select(p =>
                OutParameterFlow.Annotate(
                    new IrParameter(
                        localNames.NameOf(
                            p,
                            IrParameterNaming.IrNameOf(p, compilation, context.GroupingPolicy)
                        ),
                        IrTypeRefMapper.Map(p.Type, originResolver, target),
                        HasDefaultValue: p.HasExplicitDefaultValue,
                        DefaultValue: ParameterDefaultValues.Extract(p, context),
                        IsParams: p.IsParams,
                        IsOptional: p.HasOptional(),
                        IsConstant: p.HasConstant()
                    ),
                    p,
                    originResolver,
                    target
                )
            )
            .ToList();

        var typeParameters = IrTypeParameterExtractor.ExtractAll(
            method.TypeParameters,
            originResolver,
            target
        );

        var semantics = new IrMethodSemantics(
            IsAsync: hasYield ? false : method.IsAsync,
            IsGenerator: hasYield,
            IsExtension: method.IsExtensionMethod,
            IsOperator: method.IsUserDefinedOperatorOrConversion(),
            OperatorKind: OperatorKindOf(method),
            IsAbstract: method.IsAbstract,
            IsVirtual: method.IsVirtual,
            IsOverride: method.IsOverride,
            IsSealed: method.IsSealed,
            IsEmitTemplate: SymbolHelper.HasEmit(method)
        )
        {
            ConversionName = ConversionNaming.Of(method, target),
            TakesDeclaringTypeFirst = TakesDeclaringTypeFirst(method),
        };

        ConversionNaming.ReportIfDeadEnd(method, target);

        var body = compilation is not null ? TryExtractBody(method, context, localNames) : null;

        return new IrMethodDeclaration(
            method.Name,
            IrVisibilityMapper.MapMember(method, context),
            method.IsStatic,
            parameters,
            returnType,
            Body: body,
            Semantics: semantics,
            TypeParameters: typeParameters
        )
        {
            Attributes = IrAttributeExtractor.Extract(method),
            ReifiedTypeParameters = context.ReifiedTypeAnalysis.ReifiedParametersOf(method),
            SelfTyped = SelfTypedOf(method, context.ReifiedTypeAnalysis.SelfTyped),
        };
    }

    /// <summary>The self parameter of a self-typed static method (spec 001 FR-113).</summary>
    private static IrSelfTypedMember? SelfTypedOf(
        IMethodSymbol method,
        Analysis.SelfTypedMembers selfTyped
    ) =>
        selfTyped.Contains(method)
        && Analysis.CrtpSelfParameter.Of(method.ContainingType) is { } self
            ? new IrSelfTypedMember(self.Name, selfTyped.Forwards(method))
            : null;

    /// <summary>
    /// The signature of a method another declaration owns — an inherited
    /// dispatcher overload, an interface member's construction: no body, and
    /// no diagnostics, which its declaring type reports where it is extracted.
    /// </summary>
    public static IrMethodDeclaration ExtractForeignSignature(
        IMethodSymbol method,
        IrExtractionContext context
    )
    {
        using var _ = ExtractionDiagnostics.Suppress();

        return Extract(method, context with { Compilation = null });
    }

    private static IReadOnlyList<IrStatement>? TryExtractBody(
        IMethodSymbol method,
        IrExtractionContext context,
        LocalBindingNames? localNames
    )
    {
        var syntax = method.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax();
        // Method, operator, conversion-operator, and destructor declarations
        // all derive from BaseMethodDeclarationSyntax, which carries the Body
        // member; ArrowExpressionClause sits on the leaf types so we read it
        // through the concrete shapes.
        var (body, expressionBody) = syntax switch
        {
            MethodDeclarationSyntax m => ((BlockSyntax?)m.Body, m.ExpressionBody),
            LocalFunctionStatementSyntax local => ((BlockSyntax?)local.Body, local.ExpressionBody),
            OperatorDeclarationSyntax o => ((BlockSyntax?)o.Body, o.ExpressionBody),
            ConversionOperatorDeclarationSyntax c => ((BlockSyntax?)c.Body, c.ExpressionBody),
            _ => (null, null),
        };

        if (body is null && expressionBody is null)
            return null;

        var model = context.Compilation!.GetSemanticModel(syntax!.SyntaxTree);
        var extractor = new IrStatementExtractor(model, context, inheritedLocalNames: localNames);

        return extractor.ExtractBody(body, expressionBody, method.ReturnsVoid).Statements;
    }

    private static bool DetectYield(IMethodSymbol method)
    {
        var syntax = method.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax();
        return syntax is not null && LocalFunctionFacts.HasYield(syntax);
    }

    /// <summary>
    /// Whether a user-defined operator applies to its declaring type as its
    /// left (or only) operand, which is what an instance form of it needs.
    /// </summary>
    private static bool TakesDeclaringTypeFirst(IMethodSymbol method) =>
        method.MethodKind == MethodKind.UserDefinedOperator
        && method.Parameters is [var first, ..]
        && first.Type.IsDeclaringTypeOf(method);

    /// <summary>
    /// The operator kind of a user-defined operator or conversion
    /// (<c>op_Addition</c> → <c>Addition</c>, <c>op_Implicit</c> →
    /// <c>Implicit</c>); <c>null</c> for any other method.
    /// </summary>
    internal static IrOperatorKind? OperatorKindOf(IMethodSymbol method)
    {
        if (!method.IsUserDefinedOperatorOrConversion())
            return null;

        return IrOperatorKind.FromMetadataName(method.Name);
    }
}
