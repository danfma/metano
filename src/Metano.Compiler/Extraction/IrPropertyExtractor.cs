using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Extraction;

/// <summary>
/// Builds an <see cref="IrPropertyDeclaration"/> from a Roslyn <see cref="IPropertySymbol"/>.
/// Extracts the shape (type, accessors, visibility, per-accessor visibility, static flag,
/// attributes) plus semantic flags. When a <see cref="Compilation"/> is supplied, also
/// fills in getter/setter bodies and initializer expressions via
/// <see cref="IrStatementExtractor"/> / <see cref="IrExpressionExtractor"/>.
/// </summary>
public static class IrPropertyExtractor
{
    public static IrPropertyDeclaration Extract(
        IPropertySymbol prop,
        IrExtractionContext? context = null
    )
    {
        context ??= IrExtractionContext.Empty;
        var originResolver = context.OriginResolver;
        var target = context.Target;

        var accessors = ResolveAccessors(prop);

        var setterVisibility =
            prop.SetMethod is not null
            && prop.SetMethod.DeclaredAccessibility != prop.DeclaredAccessibility
                ? IrVisibilityMapper.Map(prop.SetMethod.DeclaredAccessibility)
                : (IrVisibility?)null;

        var syntax =
            prop.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax()
            as PropertyDeclarationSyntax;

        var semantics = BuildSemantics(prop, syntax, context);

        IReadOnlyList<IrStatement>? getterBody = null;
        IReadOnlyList<IrStatement>? setterBody = null;
        IrExpression? initializer = null;
        IrExpression? zeroValue = null;

        if (context.Compilation is { } compilation && syntax is not null)
        {
            var model = compilation.GetSemanticModel(syntax.SyntaxTree);
            var stmtExtractor = new IrStatementExtractor(model, context);
            var exprExtractor = new IrExpressionExtractor(model, context);

            // Expression-bodied property: the whole `=> expr;` is the getter.
            if (syntax.ExpressionBody is not null)
            {
                getterBody = stmtExtractor
                    .ExtractBody(null, syntax.ExpressionBody, isVoid: false)
                    .Statements;
            }
            else if (syntax.AccessorList is not null)
            {
                var getter = syntax.AccessorList.Accessors.FirstOrDefault(a =>
                    a.IsKind(SyntaxKind.GetAccessorDeclaration)
                );

                var setter = SetterBodySyntax(prop, syntax.AccessorList);

                if (
                    getter is not null
                    && (getter.Body is not null || getter.ExpressionBody is not null)
                )
                {
                    getterBody = stmtExtractor
                        .ExtractBody(getter.Body, getter.ExpressionBody, isVoid: false)
                        .Statements;
                }

                if (setter is not null)
                {
                    setterBody = stmtExtractor
                        .ExtractBody(setter.Body, setter.ExpressionBody, isVoid: true)
                        .Statements;
                }
            }

            if (syntax.Initializer is not null)
                initializer = exprExtractor.ExtractStandalone(syntax.Initializer.Value);
            else if (getterBody is null && setterBody is null && !prop.IsStatic)
                zeroValue = exprExtractor.DeclaredZeroValueOf(syntax, prop.Type);
        }

        return new IrPropertyDeclaration(
            prop.Name,
            IrVisibilityMapper.MapMember(prop, context),
            prop.IsStatic,
            IrTypeRefMapper.Map(prop.Type, originResolver, target),
            accessors,
            SetterVisibility: setterVisibility,
            Initializer: initializer,
            GetterBody: getterBody,
            SetterBody: setterBody,
            Semantics: semantics,
            IsOptional: prop.HasOptional(),
            ZeroValue: zeroValue
        )
        {
            Attributes = IrAttributeExtractor.Extract(prop),
        };
    }

    internal static IrPropertyAccessors ResolveAccessors(IPropertySymbol prop)
    {
        if (prop.SetMethod is null)
            return IrPropertyAccessors.GetOnly;
        if (prop.SetMethod.IsInitOnly)
            return IrPropertyAccessors.GetInit;
        return IrPropertyAccessors.GetSet;
    }

    private static IrPropertySemantics BuildSemantics(
        IPropertySymbol prop,
        PropertyDeclarationSyntax? syntax,
        IrExtractionContext context
    )
    {
        var hasGetterBody = DetectGetterBody(syntax);
        var hasSetterBody = SetterBodySyntax(prop, syntax?.AccessorList) is not null;
        var hasInitializer = syntax?.Initializer is not null;

        return new IrPropertySemantics(
            HasGetterBody: hasGetterBody,
            HasSetterBody: hasSetterBody,
            HasInitializer: hasInitializer,
            IsAbstract: prop.IsAbstract,
            IsVirtual: prop.IsVirtual,
            IsOverride: prop.IsOverride,
            IsSealed: prop.IsSealed,
            IsRequired: prop.IsRequired,
            OwnsPerClassStorage: OverrideChains.OwnsPerClassStorage(prop),
            DeclaresBackingField: BackingFieldDeclarations.Declares(prop, context.Target),
            InheritedAccessor: OverrideChains.InheritedAccessorOf(prop, context.Compilation),
            IsAssignedByStaticConstructor: IsAssignedByStaticConstructor(prop, context.Compilation)
        )
        {
            IsIndexer = prop.IsIndexer,
            IsIteratorGetter = IteratorFacts.HasYield(GetterSyntaxOf(syntax)),
            IsFieldBacked = FieldBackedProperty.Is(prop),
        };
    }

    private static bool IsAssignedByStaticConstructor(
        IPropertySymbol prop,
        Compilation? compilation
    ) =>
        prop is { IsStatic: true, SetMethod: null }
        && compilation is not null
        && IrStaticConstructorExtractor.WritesMember(prop, compilation);

    private static bool DetectGetterBody(PropertyDeclarationSyntax? syntax)
    {
        if (syntax is null)
            return false;
        if (syntax.ExpressionBody is not null)
            return true;
        return GetterSyntaxOf(syntax) is { Body: not null } or { ExpressionBody: not null };
    }

    private static AccessorDeclarationSyntax? GetterSyntaxOf(PropertyDeclarationSyntax? syntax) =>
        syntax?.AccessorList?.Accessors.FirstOrDefault(accessor =>
            accessor.IsKind(SyntaxKind.GetAccessorDeclaration)
        );

    /// <summary>
    /// The accessor whose body lowers to the target's setter: a <c>set</c> with a
    /// body, or an <c>init</c> with a body that <see cref="CustomInitAccessor"/>
    /// transpiles. Null for auto accessors and get-only properties.
    /// </summary>
    private static AccessorDeclarationSyntax? SetterBodySyntax(
        IPropertySymbol prop,
        AccessorListSyntax? accessorList
    ) => accessorList?.Accessors.FirstOrDefault(accessor => LowersToSetter(accessor, prop));

    private static bool LowersToSetter(AccessorDeclarationSyntax accessor, IPropertySymbol prop)
    {
        if (!AccessorBodies.HasBody(accessor))
            return false;

        return accessor.IsKind(SyntaxKind.SetAccessorDeclaration)
            || accessor.IsKind(SyntaxKind.InitAccessorDeclaration)
                && CustomInitAccessor.HasTranspiledBody(prop);
    }
}
