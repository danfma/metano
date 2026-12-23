using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Extraction;

/// <summary>
/// Builds an <see cref="IrFieldDeclaration"/> from a Roslyn <see cref="IFieldSymbol"/>:
/// shape (type, visibility, static / readonly / const flags, attributes) plus the
/// initializer expression when a <see cref="Compilation"/> is supplied. Shared by
/// the class extractor (fields of an emitted type) and the module-variable
/// extractor (fields of a containerless static class).
/// </summary>
public static class IrFieldExtractor
{
    /// <summary>
    /// Returns <c>null</c> for fields that are not declared as fields of their own:
    /// compiler-generated property backing fields and enum members.
    /// </summary>
    public static IrFieldDeclaration? TryExtract(
        IFieldSymbol field,
        IrExtractionContext? context = null
    )
    {
        context ??= IrExtractionContext.Empty;
        var originResolver = context.OriginResolver;
        var compilation = context.Compilation;
        var target = context.Target;

        if (field.AssociatedSymbol is IPropertySymbol)
            return null;

        if (field.ContainingType.TypeKind == TypeKind.Enum)
            return null;

        var initializer = compilation is not null
            ? TryExtractInitializer(field, compilation, context)
            : null;

        return new IrFieldDeclaration(
            field.Name,
            IrVisibilityMapper.Map(field.DeclaredAccessibility),
            field.IsStatic,
            IrTypeRefMapper.Map(field.Type, originResolver, target),
            // A C# `const` is read-only too; Roslyn reports it through IsConst only.
            IsReadonly: field.IsReadOnly || field.IsConst,
            Initializer: initializer,
            IsConstant: field.HasConstant(),
            IsRequired: field.IsRequired,
            IsAssignedByInitAccessor: IsAssignedByInitAccessor(field, compilation),
            IsAssignedByStaticConstructor: IsAssignedByStaticConstructor(field, compilation),
            IsCompileTimeConstant: field.IsConst,
            // Static state is built while its module loads, where no type argument is at hand.
            ZeroValue: initializer is null && !field.IsStatic && compilation is not null
                ? TryExtractZeroValue(field, compilation, context)
                : null
        )
        {
            Attributes = IrAttributeExtractor.Extract(field),
        };
    }

    private static IrExpression? TryExtractZeroValue(
        IFieldSymbol field,
        Compilation compilation,
        IrExtractionContext context
    )
    {
        if (
            field.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax()
            is not VariableDeclaratorSyntax declarator
        )
            return null;

        var model = compilation.GetSemanticModel(declarator.SyntaxTree);

        return new IrExpressionExtractor(model, context).DeclaredZeroValueOf(
            declarator,
            field.Type
        );
    }

    private static bool IsAssignedByInitAccessor(IFieldSymbol field, Compilation? compilation) =>
        field.IsReadOnly
        && compilation is not null
        && CustomInitAccessor.WritesField(field, compilation);

    private static bool IsAssignedByStaticConstructor(
        IFieldSymbol field,
        Compilation? compilation
    ) =>
        field is { IsStatic: true, IsReadOnly: true }
        && compilation is not null
        && IrStaticConstructorExtractor.WritesMember(field, compilation);

    /// <summary>
    /// The initializer of <paramref name="field"/>: a string <c>const</c> folds to
    /// the literal Roslyn computed (<c>"a" + "b"</c> is <c>"ab"</c>, an interpolation
    /// of constants too).
    /// </summary>
    private static IrExpression? TryExtractInitializer(
        IFieldSymbol field,
        Compilation compilation,
        IrExtractionContext context
    )
    {
        var declarator =
            field.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax()
            as VariableDeclaratorSyntax;

        if (declarator?.Initializer is null)
            return null;

        if (field is { IsConst: true, ConstantValue: string folded })
            return new IrLiteral(folded, IrLiteralKind.String);

        var model = compilation.GetSemanticModel(declarator.SyntaxTree);
        var expr = new IrExpressionExtractor(model, context);

        return expr.ExtractStandalone(declarator.Initializer.Value);
    }
}
