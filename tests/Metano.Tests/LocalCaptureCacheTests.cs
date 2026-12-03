using System.Collections.Frozen;
using Metano.Compiler.Extraction;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Tests;

public class LocalCaptureCacheTests
{
    [Test]
    public async Task MemberFacts_AreSharedAcrossEquivalentExtractionContexts()
    {
        var tree = CSharpSyntaxTree.ParseText(
            "class Counter { int count; int Run() { int L() => count; return L(); } }"
        );

        var compilation = CSharpCompilation.Create(
            "CaptureCache",
            [tree],
            TranspileHelper.BaseReferences,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
        );

        var model = compilation.GetSemanticModel(tree);
        var method = tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Single();
        var context = new IrExtractionContext(Compilation: compilation)
        {
            LowersLocalFunctions = true,
        };

        var analysis = LocalFunctionCaptureAnalysis.For(compilation);
        var first = analysis.CapturingDeclarations(method, model, context);

        var repeated = analysis.CapturingDeclarations(
            method,
            compilation.GetSemanticModel(tree),
            context with
            { }
        );

        var different = analysis.CapturingDeclarations(
            method,
            model,
            context with
            {
                LowersLocalFunctions = false,
            }
        );

        await Assert.That(first.Count).IsEqualTo(1);
        await Assert.That(first is FrozenSet<string>).IsTrue();
        await Assert.That(ReferenceEquals(first, repeated)).IsTrue();
        await Assert.That(ReferenceEquals(first, different)).IsFalse();
        await Assert.That(different).IsEmpty();
    }

    [Test]
    public async Task FailedCaptureExtraction_IsRetriedInsteadOfCachingTheException()
    {
        var tree = CSharpSyntaxTree.ParseText("class Counter { }");

        var compilation = CSharpCompilation.Create(
            "FailedCaptureCache",
            [tree],
            TranspileHelper.BaseReferences,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
        );

        var model = compilation.GetSemanticModel(tree);
        var root = tree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().Single();
        var analysis = LocalFunctionCaptureAnalysis.For(compilation);

        var first = CaptureFailure();
        var repeated = CaptureFailure();

        await Assert.That(first.Message).Contains("Unsupported local-function capture root");
        await Assert.That(repeated.Message).IsEqualTo(first.Message);
        await Assert.That(ReferenceEquals(first, repeated)).IsFalse();

        InvalidOperationException CaptureFailure()
        {
            try
            {
                analysis.CapturingDeclarations(root, model, IrExtractionContext.Empty);
            }
            catch (InvalidOperationException exception)
            {
                return exception;
            }

            throw new InvalidOperationException("Expected unsupported capture root to fail.");
        }
    }

    [Test]
    public async Task DeclarationId_RejectsTreesOutsideTheCompilationExplicitly()
    {
        var tree = CSharpSyntaxTree.ParseText("class A { }");
        var foreign = CSharpSyntaxTree.ParseText("class B { void Run() { void L() { } } }");
        var compilation = CSharpCompilation.Create("ForeignDeclarationId", [tree]);

        var local = foreign
            .GetRoot()
            .DescendantNodes()
            .OfType<LocalFunctionStatementSyntax>()
            .Single();

        await Assert
            .That(() => LocalFunctionFacts.DeclarationId(compilation.GetSemanticModel(tree), local))
            .Throws<InvalidOperationException>()
            .WithMessageContaining(
                "Local function 'L' belongs to a syntax tree outside the semantic model's compilation."
            );
    }

    [Test]
    public async Task DeclarationIds_DistinguishTreesWithIdenticalPathsAndSpans()
    {
        var first = CSharpSyntaxTree.ParseText(
            "class A { void Run() { void L() { } } }",
            path: "same.cs"
        );

        var second = CSharpSyntaxTree.ParseText(
            "class B { void Run() { void L() { } } }",
            path: "same.cs"
        );

        var compilation = CSharpCompilation.Create(
            "DeclarationIds",
            [first, second],
            TranspileHelper.BaseReferences
        );

        var firstLocal = first
            .GetRoot()
            .DescendantNodes()
            .OfType<LocalFunctionStatementSyntax>()
            .Single();

        var secondLocal = second
            .GetRoot()
            .DescendantNodes()
            .OfType<LocalFunctionStatementSyntax>()
            .Single();

        await Assert
            .That(LocalFunctionFacts.DeclarationId(compilation.GetSemanticModel(first), firstLocal))
            .IsEqualTo("0:" + firstLocal.SpanStart);

        await Assert
            .That(
                LocalFunctionFacts.DeclarationId(compilation.GetSemanticModel(second), secondLocal)
            )
            .IsEqualTo("1:" + secondLocal.SpanStart);
    }
}
