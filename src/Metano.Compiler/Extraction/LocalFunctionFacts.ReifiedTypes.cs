using Metano.Compiler.Analysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Metano.Compiler.Extraction;

internal static partial class LocalFunctionFacts
{
    private static bool ReadsReifiedClassSlot(
        IOperation operation,
        SemanticModel model,
        IrExtractionContext context
    )
    {
        if (!context.ReifiedTypeAnalysis.IsEnabled)
            return false;

        var enclosing = model.GetEnclosingSymbol(operation.Syntax.SpanStart);

        return RuntimeTypeReads(operation, model, context)
            .SelectMany(ReifiedSymbols.CollectTypeParameters)
            .Any(parameter =>
                ContainingInstanceUsage.RequiresInstance(
                    context
                        .ReifiedTypeAnalysis.ResolveScope(
                            parameter,
                            enclosing,
                            enclosing?.ContainingType
                        )
                        .Scope
                )
            );
    }

    private static IEnumerable<ITypeSymbol> RuntimeTypeReads(
        IOperation operation,
        SemanticModel model,
        IrExtractionContext context
    ) =>
        operation switch
        {
            IArrayCreationOperation
            {
                Type: IArrayTypeSymbol
                {
                    Rank: 1,
                    ElementType: ITypeParameterSymbol { IsReferenceType: false } parameter
                },
                Initializer: null,
                Syntax: ArrayCreationExpressionSyntax creation
            }
                when context.LowersGenericArrayCreation
                    && !SizedArrayCreationFacts.HasConstantZeroLength(creation, model) =>
            [
                parameter,
            ],
            IDefaultValueOperation
            {
                Type: ITypeParameterSymbol { IsReferenceType: false } parameter
            } => [parameter],
            ITypeOfOperation typeOf => [typeOf.TypeOperand],
            ITypeParameterObjectCreationOperation { Type: { } type } => [type],
            IObjectCreationOperation { Type: INamedTypeSymbol type } => context
                .ReifiedTypeAnalysis.ReifiedParametersOf(type)
                .Count > 0
                ? type.TypeArguments
                : [],
            IInvocationOperation invocation =>
                context.ReifiedTypeAnalysis.ReifiedTypeArgumentSymbolsForCall(
                    invocation.TargetMethod
                ) ?? [],
            IMethodReferenceOperation reference =>
                context.ReifiedTypeAnalysis.ReifiedTypeArgumentSymbolsForCall(reference.Method)
                    ?? [],
            IIsTypeOperation typeTest => [typeTest.TypeOperand],
            ITypePatternOperation typePattern => [typePattern.MatchedType],
            IDeclarationPatternOperation { MatchedType: { } type } => [type],
            IConversionOperation { IsImplicit: false, Type: { } type } conversion
                when Frontend.Roslyn.RuntimeQuestionScanner.IsCheckedCast(
                    conversion,
                    model.Compilation
                ) => [type],
            _ => [],
        };
}
