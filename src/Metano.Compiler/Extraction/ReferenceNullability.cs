using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Metano.Compiler.Extraction;

/// <summary>
/// Whether an expression may hold <c>null</c>, for the lowerings that guard
/// against it (string concatenation and interpolation, list patterns, the
/// message of an exception, #649). Roslyn's flow state alone cannot decide
/// that: it is optimistic after <c>x!</c>, after a null check of a field or
/// property that a call then clears, and for a local a lambda clears, and it
/// is absent in nullable-disabled code. The guard therefore stays unless the
/// operand cannot be <c>null</c> by construction: a constant, an
/// interpolated string, a concatenation, an object or array creation, a
/// collection expression, a value of a non-nullable value type, or a symbol
/// declared with a non-nullable reference type in a nullable-enabled context.
/// The same rule decides when a <c>params</c> array needs no empty fallback
/// (#756), where a <c>var</c> local is also judged through its assignments,
/// cycles between locals included.
/// </summary>
internal static class ReferenceNullability
{
    private const string CodeAnalysisNamespace = "System.Diagnostics.CodeAnalysis";

    private static readonly ImmutableHashSet<ISymbol> EmptyJudging =
        ImmutableHashSet.Create<ISymbol>(SymbolEqualityComparer.Default);

    /// <summary>Whether a value written to a <c>var</c> local is never <c>null</c>.</summary>
    private delegate bool NeverNullJudge(SemanticModel model, ExpressionSyntax value);

    public static bool MayBeNull(SemanticModel model, ExpressionSyntax expression)
    {
        // A user-defined conversion replaces the value with its operator's result,
        // whatever the operand is (a struct included).
        if (UserDefinedConversionOf(model, expression) is { } conversion)
            return MayBeNullAsReturnOf(conversion);

        // Never null by construction, whatever the type says (a collection
        // expression has no natural type to read below).
        if (IsNeverNull(model, expression))
            return false;

        var info = model.GetTypeInfo(expression);

        if (info.Type is null || info.Type.IsNullableValueType())
            return true;

        if (info.Type is { IsValueType: true } && info.Type is not ITypeParameterSymbol)
            return false;

        if (info.Nullability.FlowState == NullableFlowState.MaybeNull)
            return true;

        return DeclaredAnnotation(model, expression) != NullableAnnotation.NotAnnotated;
    }

    /// <summary>
    /// <see cref="MayBeNull(SemanticModel, ExpressionSyntax)"/> for a string
    /// compound assignment's target, where a <c>var</c> local that is never null
    /// by construction needs no guard: its initializer and every simple assignment
    /// to it in its scope (closures included) is a string expression that cannot
    /// yield <c>null</c> (a constant, an interpolation, a concatenation). Roslyn's
    /// flow state proves nothing here: it is the state where a closure is created,
    /// and an element of <c>new string[n]</c> is not-null by type.
    /// </summary>
    public static bool MayBeNullAsTarget(SemanticModel model, ExpressionSyntax target) =>
        MayBeNull(model, target) && !IsNeverNullVarLocal(model, target, IsNeverNull);

    /// <summary>
    /// <see cref="MayBeNull(SemanticModel, ExpressionSyntax)"/> judging a <c>var</c>
    /// local through the values assigned to it (a <c>params</c> array, #756): such a
    /// local is never null when its initializer and every simple assignment to it in
    /// its scope (closures included) cannot yield <c>null</c>, by construction (an
    /// array creation, a collection expression, a string constant) or by declaration
    /// (a symbol declared non-nullable, another such local). A local reached again
    /// while it is being judged (<c>a = b; b = a;</c>) may be null.
    /// </summary>
    public static bool MayBeNullThroughVarLocalAssignments(
        SemanticModel model,
        ExpressionSyntax expression
    ) => MayBeNullThroughVarLocalAssignments(model, expression, EmptyJudging);

    private static bool MayBeNullThroughVarLocalAssignments(
        SemanticModel model,
        ExpressionSyntax expression,
        ImmutableHashSet<ISymbol> judging
    )
    {
        if (!MayBeNull(model, expression))
            return false;

        // The conversion's result may be null, whatever the local it converts holds.
        if (UserDefinedConversionOf(model, expression) is not null)
            return true;

        if (
            model.GetSymbolInfo(expression).Symbol is not ILocalSymbol local
            || judging.Contains(local)
        )
            return true;

        var judgingLocal = judging.Add(local);

        bool IsNeverNullValue(SemanticModel valueModel, ExpressionSyntax value) =>
            !MayBeNullThroughVarLocalAssignments(valueModel, value, judgingLocal);

        return !IsNeverNullVarLocal(model, expression, IsNeverNullValue);
    }

    /// <summary>
    /// Whether the body of <paramref name="parameter"/>'s declaring member writes
    /// it (<see cref="IsWrite"/>), closures included. A member whose body has no
    /// operation to inspect (a primary constructor, whose parameter every part of a
    /// partial type may write) or lies in another syntax tree than
    /// <paramref name="model"/>'s counts as writing it.
    /// </summary>
    public static bool IsWrittenInItsMember(SemanticModel model, IParameterSymbol parameter)
    {
        if (parameter.ContainingSymbol.DeclaringSyntaxReferences is not [var member])
            return true;

        if (member.SyntaxTree != model.SyntaxTree)
            return true;

        if (model.GetOperation(member.GetSyntax()) is not { } body)
            return true;

        return body.DescendantsAndSelf()
            .OfType<IParameterReferenceOperation>()
            .Where(reference =>
                SymbolEqualityComparer.Default.Equals(reference.Parameter, parameter)
            )
            .Any(IsWrite);
    }

    /// <summary>
    /// Whether <paramref name="target"/> is a <c>var</c> local whose initializer and
    /// every write keep it non-null, as <paramref name="isNeverNull"/> judges a value.
    /// </summary>
    private static bool IsNeverNullVarLocal(
        SemanticModel model,
        ExpressionSyntax target,
        NeverNullJudge isNeverNull
    )
    {
        if (NeverNullVarDeclaration(model, target, isNeverNull) is not var (local, declaration))
        {
            return false;
        }

        var member = declaration.Ancestors().FirstOrDefault(IsMemberBody);

        // A top-level statement has no operation to scan, and the other statements
        // may write the local, so the local is not judged there.
        if (member is null or GlobalStatementSyntax)
            return false;

        if (model.GetOperation(member) is not { } body)
            return false;

        return body.DescendantsAndSelf()
            .OfType<ILocalReferenceOperation>()
            .Where(reference => SymbolEqualityComparer.Default.Equals(reference.Local, local))
            .All(reference =>
                !IsWrite(reference) || IsNeverNullWrite(model, reference, isNeverNull)
            );
    }

    /// <summary>
    /// The local and declaration of a <c>var</c> local whose initializer
    /// <paramref name="isNeverNull"/> judges never null; <c>null</c> for any other target.
    /// </summary>
    private static (
        ILocalSymbol Local,
        VariableDeclarationSyntax Declaration
    )? NeverNullVarDeclaration(
        SemanticModel model,
        ExpressionSyntax target,
        NeverNullJudge isNeverNull
    ) =>
        model.GetSymbolInfo(target).Symbol is ILocalSymbol local
        && local.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax()
            is VariableDeclaratorSyntax
            {
                Initializer: { } initializer,
                Parent: VariableDeclarationSyntax { Type.IsVar: true } declaration
            }
        && isNeverNull(model, initializer.Value)
            ? (local, declaration)
            : null;

    private static bool IsMemberBody(SyntaxNode node) =>
        node is MemberDeclarationSyntax or AccessorDeclarationSyntax;

    /// <summary>
    /// Whether a reference to a local or parameter writes it: the target of any
    /// assignment (simple, compound, coalescing, an element of a deconstruction), an
    /// <c>out</c> / <c>ref</c> argument or an increment. Every other use reads it.
    /// </summary>
    private static bool IsWrite(IOperation reference)
    {
        var current = reference;

        while (current.Parent is ITupleOperation tuple)
            current = tuple;

        return current.Parent switch
        {
            IAssignmentOperation assignment => assignment.Target == current,
            IArgumentOperation argument => argument.Parameter?.RefKind != RefKind.None,
            IIncrementOrDecrementOperation => true,
            _ => false,
        };
    }

    /// <summary>
    /// A write that keeps the local non-null: a simple <c>=</c> of a never-null
    /// expression, or a <c>+=</c> that is the built-in concatenation (which never yields
    /// null; a user-defined <c>operator +</c> may). Any other write (a deconstruction,
    /// <c>out</c>, <c>ref</c>, <c>??=</c>, an increment) is not classified and keeps the
    /// guard.
    /// </summary>
    private static bool IsNeverNullWrite(
        SemanticModel model,
        ILocalReferenceOperation reference,
        NeverNullJudge isNeverNull
    ) =>
        reference.Parent switch
        {
            ISimpleAssignmentOperation { Value.Syntax: ExpressionSyntax value } assignment =>
                assignment.Target == reference && isNeverNull(model, value),
            ICompoundAssignmentOperation
            {
                OperatorKind: BinaryOperatorKind.Add,
                OperatorMethod: null,
                Type.SpecialType: SpecialType.System_String
            } compound => compound.Target == reference,
            _ => false,
        };

    private static bool IsNeverNull(SemanticModel model, ExpressionSyntax expression) =>
        expression switch
        {
            ParenthesizedExpressionSyntax parenthesized => IsNeverNull(
                model,
                parenthesized.Expression
            ),
            InterpolatedStringExpressionSyntax => true,
            ArrayCreationExpressionSyntax
            or ImplicitArrayCreationExpressionSyntax
            or CollectionExpressionSyntax => true,
            BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression } =>
                IsBuiltInStringConcatenation(model, expression),
            _ => model.GetConstantValue(expression) is { HasValue: true, Value: string },
        };

    /// <summary>
    /// Whether <paramref name="expression"/> is the built-in string <c>+</c>, which never
    /// yields <c>null</c>. A user-defined <c>operator +</c> (an <c>OperatorMethod</c>) can
    /// return <c>null</c> even when its result type reads as <c>string</c>.
    /// </summary>
    private static bool IsBuiltInStringConcatenation(
        SemanticModel model,
        ExpressionSyntax expression
    ) =>
        model.GetOperation(expression)
            is IBinaryOperation
            {
                OperatorKind: BinaryOperatorKind.Add,
                OperatorMethod: null,
                Type.SpecialType: SpecialType.System_String
            };

    /// <summary>
    /// Whether a value read from a symbol of <paramref name="type"/> may hold
    /// <c>null</c>: the declared-annotation rule of the expression form, for a
    /// read the compiler synthesizes (a record member in its text, baseline FR-093).
    /// </summary>
    public static bool MayBeNull(ITypeSymbol type)
    {
        if (type.IsNullableValueType())
            return true;

        if (type is { IsValueType: true } && type is not ITypeParameterSymbol)
            return false;

        return type.NullableAnnotation != NullableAnnotation.NotAnnotated;
    }

    private static NullableAnnotation DeclaredAnnotation(
        SemanticModel model,
        ExpressionSyntax expression
    )
    {
        if (UserDefinedConversionOf(model, expression) is { } conversion)
            return AnnotationOf(conversion.ReturnType, conversion.GetReturnTypeAttributes());

        if (model.GetConstantValue(expression) is { HasValue: true } constant)
            return constant.Value is null
                ? NullableAnnotation.Annotated
                : NullableAnnotation.NotAnnotated;

        return expression switch
        {
            ThrowExpressionSyntax => NullableAnnotation.NotAnnotated,
            CastExpressionSyntax cast => CastAnnotation(model, cast),
            SwitchExpressionSyntax switchExpression => switchExpression
                .Arms.Select(arm => DeclaredAnnotation(model, arm.Expression))
                .Aggregate(NullableAnnotation.NotAnnotated, Either),
            ParenthesizedExpressionSyntax parenthesized => DeclaredAnnotation(
                model,
                parenthesized.Expression
            ),
            PostfixUnaryExpressionSyntax
            {
                RawKind: (int)SyntaxKind.SuppressNullableWarningExpression
            } forgiven => DeclaredAnnotation(model, forgiven.Operand),
            LiteralExpressionSyntax literal
                when literal.IsKind(SyntaxKind.StringLiteralExpression) =>
                NullableAnnotation.NotAnnotated,
            InterpolatedStringExpressionSyntax => NullableAnnotation.NotAnnotated,
            BaseObjectCreationExpressionSyntax
            or ArrayCreationExpressionSyntax
            or ImplicitArrayCreationExpressionSyntax
            or CollectionExpressionSyntax => NullableAnnotation.NotAnnotated,
            BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression } => AdditionAnnotation(
                model,
                expression
            ),
            BinaryExpressionSyntax { RawKind: (int)SyntaxKind.CoalesceExpression } coalesce =>
                CoalesceAnnotation(model, coalesce),
            ConditionalExpressionSyntax conditional => Either(
                DeclaredAnnotation(model, conditional.WhenTrue),
                DeclaredAnnotation(model, conditional.WhenFalse)
            ),
            ConditionalAccessExpressionSyntax => NullableAnnotation.Annotated,
            _ => AnnotationOfSymbol(model, expression),
        };
    }

    /// <summary>
    /// A <c>+</c>: the built-in string concatenation never yields <c>null</c>; a
    /// user-defined operator answers with its declared return annotation.
    /// </summary>
    private static NullableAnnotation AdditionAnnotation(
        SemanticModel model,
        ExpressionSyntax expression
    ) =>
        IsBuiltInStringConcatenation(model, expression)
            ? NullableAnnotation.NotAnnotated
            : AnnotationOfSymbol(model, expression);

    /// <summary>
    /// A cast: a user-defined conversion answers with its operator's declared return
    /// annotation; any other keeps the reference it converts, <c>null</c> included,
    /// whatever type it names.
    /// </summary>
    private static NullableAnnotation CastAnnotation(
        SemanticModel model,
        CastExpressionSyntax cast
    ) =>
        model.GetOperation(cast) is IConversionOperation { OperatorMethod: { } conversion }
            ? AnnotationOf(conversion.ReturnType, conversion.GetReturnTypeAttributes())
            : DeclaredAnnotation(model, cast.Expression);

    /// <summary>
    /// <c>a ?? b</c>: <c>b</c>'s annotation, or either when a user-defined conversion
    /// turns a non-null <c>a</c> into the result (its operator may return <c>null</c>).
    /// </summary>
    private static NullableAnnotation CoalesceAnnotation(
        SemanticModel model,
        BinaryExpressionSyntax coalesce
    )
    {
        var right = DeclaredAnnotation(model, coalesce.Right);

        if (LeftConversionOf(model, coalesce) is not { } conversion)
            return right;

        return Either(
            AnnotationOf(conversion.ReturnType, conversion.GetReturnTypeAttributes()),
            right
        );
    }

    private static IMethodSymbol? LeftConversionOf(
        SemanticModel model,
        BinaryExpressionSyntax coalesce
    ) =>
        model.GetOperation(coalesce)
            is ICoalesceOperation
            {
                ValueConversion: { IsUserDefined: true, MethodSymbol: { } method }
            }
            ? method
            : UserDefinedConversionOf(model, coalesce.Left);

    private static NullableAnnotation Either(NullableAnnotation first, NullableAnnotation second) =>
        first == NullableAnnotation.NotAnnotated ? second : first;

    /// <summary>
    /// The declared annotation of the symbol <paramref name="expression"/> reads. A
    /// <c>[MaybeNull]</c> field or property and a <c>[return: MaybeNull]</c> method
    /// may yield <c>null</c> whatever their type says.
    /// </summary>
    private static NullableAnnotation AnnotationOfSymbol(
        SemanticModel model,
        ExpressionSyntax expression
    ) =>
        model.GetSymbolInfo(expression).Symbol switch
        {
            ILocalSymbol local => local.Type.NullableAnnotation,
            IParameterSymbol parameter => ParameterAnnotation(parameter),
            IFieldSymbol field => AnnotationOf(field.Type, field.GetAttributes()),
            IPropertySymbol property => PropertyAnnotation(property),
            IMethodSymbol method => AnnotationOf(
                method.ReturnType,
                method.GetReturnTypeAttributes()
            ),
            _ => model.GetTypeInfo(expression).Nullability.Annotation,
        };

    private static NullableAnnotation AnnotationOf(
        ITypeSymbol type,
        ImmutableArray<AttributeData> attributes
    ) => HasMaybeNull(attributes) ? NullableAnnotation.Annotated : type.NullableAnnotation;

    /// <summary>
    /// A parameter: <c>[MaybeNull]</c> or <c>[AllowNull]</c> lets it hold <c>null</c>
    /// whatever its type says.
    /// </summary>
    private static NullableAnnotation ParameterAnnotation(IParameterSymbol parameter)
    {
        var attributes = parameter.GetAttributes();

        if (HasCodeAnalysisAttribute(attributes, "AllowNullAttribute"))
            return NullableAnnotation.Annotated;

        return AnnotationOf(parameter.Type, attributes);
    }

    /// <summary>
    /// A property: <c>[MaybeNull]</c> on it or <c>[return: MaybeNull]</c> on its getter
    /// lets a read yield <c>null</c> whatever its type says.
    /// </summary>
    private static NullableAnnotation PropertyAnnotation(IPropertySymbol property)
    {
        if (property.GetMethod is { } getter && HasMaybeNull(getter.GetReturnTypeAttributes()))
            return NullableAnnotation.Annotated;

        return AnnotationOf(property.Type, property.GetAttributes());
    }

    private static bool MayBeNullAsReturnOf(IMethodSymbol method) =>
        HasMaybeNull(method.GetReturnTypeAttributes()) || MayBeNull(method.ReturnType);

    private static bool HasMaybeNull(ImmutableArray<AttributeData> attributes) =>
        HasCodeAnalysisAttribute(attributes, "MaybeNullAttribute");

    private static bool HasCodeAnalysisAttribute(
        ImmutableArray<AttributeData> attributes,
        string name
    ) => attributes.Any(attribute => IsCodeAnalysisAttribute(attribute.AttributeClass, name));

    private static bool IsCodeAnalysisAttribute(INamedTypeSymbol? attributeClass, string name) =>
        attributeClass?.Name == name
        && attributeClass.ContainingNamespace.ToDisplayString() == CodeAnalysisNamespace;

    /// <summary>
    /// The operator of the user-defined conversion C# applies to
    /// <paramref name="expression"/> where it stands (an implicit one into an
    /// argument, an assignment, a branch); <c>null</c> for any other conversion.
    /// </summary>
    private static IMethodSymbol? UserDefinedConversionOf(
        SemanticModel model,
        ExpressionSyntax expression
    ) =>
        model.GetConversion(expression) is { IsUserDefined: true, MethodSymbol: { } conversion }
            ? conversion
            : null;
}
