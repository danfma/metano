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
        await Assert.That(ReferenceEquals(first, repeated)).IsTrue();
        await Assert.That(ReferenceEquals(first, different)).IsFalse();
        await Assert.That(different).IsEmpty();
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
