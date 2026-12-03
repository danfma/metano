using System.Reflection;
using Metano.Annotations;
using Metano.Compiler;
using Metano.Compiler.Extraction;

namespace Metano.Tests;

public class FinalFixContractTests
{
    [Test]
    public async Task IgnoreResults_AreCachedWithoutTargetOrConstructedSymbolLeaks()
    {
        await Assert
            .That(
                typeof(SymbolHelper).GetField(
                    "IgnoreResults",
                    BindingFlags.Static | BindingFlags.NonPublic
                )
            )
            .IsNotNull();

        var compilation = TranspileHelper.CompileLibrary(
            """
            using Metano.Annotations;
            public interface IContract<T>
            {
                [Ignore(TargetLanguage.TypeScript, Inherited = true)] T Value { get; }
            }
            public class Holder<T> : IContract<T>
            {
                public virtual T Value => default!;
            }
            public class Child : Holder<int> { public override int Value => 7; }
            """
        );

        var type = compilation.GetTypeByMetadataName("Child")!;
        var member = type.GetMembers("Value").Single();
        var getter = ((Microsoft.CodeAnalysis.IPropertySymbol)member).GetMethod!;
        var constructed = type.BaseType!.GetMembers("Value").Single();

        await Task.WhenAll(
            Enumerable
                .Range(0, 32)
                .Select(_ =>
                    Task.Run(async () =>
                    {
                        await Assert.That(member.HasIgnore(TargetLanguage.TypeScript)).IsTrue();
                        await Assert.That(getter.HasIgnore(TargetLanguage.TypeScript)).IsTrue();

                        await Assert
                            .That(constructed.HasIgnore(TargetLanguage.TypeScript))
                            .IsTrue();

                        await Assert.That(member.HasIgnore(TargetLanguage.Dart)).IsFalse();
                        await Assert.That(member.HasIgnore(null)).IsFalse();
                    })
                )
        );
    }

    [Test]
    public async Task GroupingCapability_IsOwnedOnlyByThePolicy()
    {
        await Assert
            .That(typeof(IrExtractionContext).GetProperty("SeparatesUndispatchedOverrideOverloads"))
            .IsNull();
    }

    [Test]
    public async Task SynthesizedOnlyRecord_GroupsDoNotThrow()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            "[Transpile] public record Empty;"
        );

        await Assert.That(diagnostics).IsEmpty();
        await Assert.That(files["empty.ts"]).Contains("export class Empty");
    }
}
