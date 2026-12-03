using Metano.Annotations;
using Metano.Compiler;
using Microsoft.CodeAnalysis;

namespace Metano.Tests;

public class ReviewRound3ModuleShapeTests
{
    [Test]
    public async Task A5_ModuleShapeHasOnePublicTargetAwarePredicate()
    {
        var predicate = typeof(SymbolHelper).GetMethod(
            "DeclaresModuleFunctions",
            [typeof(INamedTypeSymbol), typeof(TargetLanguage?)]
        );

        await Assert.That(predicate).IsNotNull();

        var compilation = TranspileHelper.CompileLibrary(
            """
            using Metano.Annotations;
            [Transpile] public static class Plain { public static int Run() => 1; }
            [Transpile, NoContainer] public static class Module { public static int Run() => 1; }
            [Transpile] public static class Targeted
            {
                [Ignore(TargetLanguage.TypeScript)] public static int Run(this int x) => x;
            }
            """
        );

        foreach (
            var (name, target, expected) in new[]
            {
                ("Plain", TargetLanguage.TypeScript, false),
                ("Module", TargetLanguage.TypeScript, true),
                ("Targeted", TargetLanguage.TypeScript, false),
                ("Targeted", TargetLanguage.Dart, true),
            }
        )
        {
            var actual = predicate!.Invoke(null, [compilation.GetTypeByMetadataName(name), target]);

            await Assert.That(actual).IsEqualTo(expected);
        }
    }

    [Test]
    public async Task A5_ExtensionDetectionRequiresAnExplicitTarget()
    {
        var predicate = typeof(SymbolHelper).GetMethod("HasExtensionMembers")!;

        await Assert.That(predicate.GetParameters()[1].IsOptional).IsFalse();
    }
}
