using System.Runtime.CompilerServices;
using Metano.Compiler.Analysis;
using Metano.Compiler.IR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Compiler.Extraction;

/// <summary>One IR capture graph per enclosing member, including nested and forward declarations.</summary>
internal sealed class LocalFunctionCaptureAnalysis
{
    private static readonly ConditionalWeakTable<
        IrExtractionContext,
        LocalFunctionCaptureAnalysis
    > Analyses = new();

    private readonly ConditionalWeakTable<SyntaxNode, HashSet<string>> _capturing = new();

    public static LocalFunctionCaptureAnalysis For(IrExtractionContext context) =>
        Analyses.GetValue(context, static _ => new());

    public bool UsesContainingInstance(
        LocalFunctionStatementSyntax function,
        SemanticModel model,
        IrExtractionContext context
    )
    {
        var root = function
            .Ancestors()
            .FirstOrDefault(node =>
                node is BaseMethodDeclarationSyntax or AccessorDeclarationSyntax
            )
            ?? function
                .Ancestors()
                .OfType<AnonymousFunctionExpressionSyntax>()
                .LastOrDefault(lambda => lambda.Body is BlockSyntax)
            ?? function.SyntaxTree.GetRoot();

        return _capturing
            .GetValue(root, declaration =>
                ContainingInstanceUsage.CapturingDeclarations(
                    ExtractRoot(
                        declaration,
                        model,
                        context with
                        {
                            DefersLocalFunctionCapture = true,
                        }
                    )
                )
            )
            .Contains(LocalFunctionFacts.DeclarationId(model, function));
    }

    private static IReadOnlyList<IrStatement> ExtractRoot(
        SyntaxNode root,
        SemanticModel model,
        IrExtractionContext context
    )
    {
        // The emitted extraction reports diagnostics; this pass only computes facts.
        using var diagnostics = ExtractionDiagnostics.Suppress();
        var extractor = new IrStatementExtractor(model, context);

        return root switch
        {
            BaseMethodDeclarationSyntax method => extractor
                .ExtractBody(method.Body, method.ExpressionBody)
                .Statements,
            AccessorDeclarationSyntax accessor => extractor
                .ExtractBody(accessor.Body, accessor.ExpressionBody)
                .Statements,
            AnonymousFunctionExpressionSyntax { Body: BlockSyntax block } => extractor
                .ExtractBody(block, null)
                .Statements,
            CompilationUnitSyntax compilation => extractor
                .ExtractStatements(
                    compilation
                        .Members.OfType<GlobalStatementSyntax>()
                        .Select(statement => statement.Statement)
                        .ToList()
                )
                .Statements,
            _ => throw new InvalidOperationException(
                $"Unsupported local-function capture root: {root.GetType().Name}"
            ),
        };
    }
}
