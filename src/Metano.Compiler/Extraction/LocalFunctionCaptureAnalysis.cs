using System.Collections.Concurrent;
using System.Collections.Frozen;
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
        Compilation,
        LocalFunctionCaptureAnalysis
    > Analyses = new();

    // Context records compare by value: repeated extraction of a member shares facts,
    // while different capabilities or reification results retain separate analyses.
    // The host keeps primary-constructor facts fixed for the root's containing type
    // and delegate/reachability policies fixed for the compilation. Context resolvers
    // and callbacks must likewise remain stable during extraction. Under that invariant,
    // capture facts depend only on (root, model, context); equivalent semantic models
    // of the same compilation tree share facts. Ambient diagnostic sinks affect only
    // reporting, suppressed in ExtractRoot, and are not extraction inputs.
    // PublicationOnly retries failures and may run competing factories: extraction
    // must be idempotent for the same key, with no externally visible side effects.
    private readonly ConditionalWeakTable<
        SyntaxNode,
        ConcurrentDictionary<IrExtractionContext, Lazy<FrozenSet<string>>>
    > _capturing = new();

    public static LocalFunctionCaptureAnalysis For(Compilation compilation) =>
        Analyses.GetValue(compilation, static _ => new());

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

        return CapturingDeclarations(root, model, context)
            .Contains(LocalFunctionFacts.DeclarationId(model, function));
    }

    internal IReadOnlySet<string> CapturingDeclarations(
        SyntaxNode root,
        SemanticModel model,
        IrExtractionContext context
    ) =>
        _capturing
            .GetValue(root, static _ => new())
            .GetOrAdd(context, inputs => new Lazy<FrozenSet<string>>(
                () =>
                    ContainingInstanceUsage
                        .CapturingDeclarations(
                            ExtractRoot(
                                root,
                                model,
                                inputs with
                                {
                                    DefersLocalFunctionCapture = true,
                                }
                            )
                        )
                        .ToFrozenSet(StringComparer.Ordinal),
                LazyThreadSafetyMode.PublicationOnly
            ))
            .Value;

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
