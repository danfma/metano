using Metano.Annotations;
using Metano.Compiler;
using Microsoft.CodeAnalysis;

namespace Metano.Tests;

public class ReviewRound2IgnoreTests
{
    [Test]
    public async Task Finding5_DroppedGetterDoesNotReifyClassParameter()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile]
            public abstract class Root<T>
            {
                [Ignore(Inherited = true)] public abstract bool Check { get; }
            }
            [Transpile]
            public class Box<T> : Root<T>
            {
                public override bool Check => (object)1 is T;
            }
            [Transpile]
            public static class Calls { public static Box<int> Make() => new Box<int>(); }
            """
        );

        await Assert.That(diagnostics).IsEmpty();
        await Assert.That(files["box.ts"]).DoesNotContain("$typeArgs");
        await Assert.That(files["box.ts"]).DoesNotContain("typeArgumentOf");
        await Assert.That(files["box.ts"]).DoesNotContain("specializeClass");
    }

    [Test]
    public async Task Finding5_DroppedAccessorDoesNotReportGenericConstruction()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile]
            public abstract class Root<T> where T : new()
            {
                [Ignore(Inherited = true)] public abstract T Value { get; }
            }
            [Transpile]
            public class Box<T> : Root<T> where T : new()
            {
                public override T Value => new T();
            }
            """
        );

        await Assert.That(diagnostics).IsEmpty();
    }

    [Test]
    public async Task Finding5_AssociatedMembersInheritTheirOwnersTargetAwareIgnore()
    {
        var compilation = TranspileHelper.CompileLibrary(
            """
            using Metano.Annotations;
            public class Root
            {
                [Ignore(TargetLanguage.TypeScript, Inherited = true)]
                public virtual int Value { get; set; }
                [Ignore(TargetLanguage.TypeScript, Inherited = true)]
                public virtual event System.Action Changed;
            }
            public class Leaf : Root
            {
                public override int Value { get; set; }
                public override event System.Action Changed;
            }
            """
        );

        var leaf = compilation.GetTypeByMetadataName("Leaf")!;

        var associated = leaf.GetMembers()
            .Where(member =>
                member switch
                {
                    IMethodSymbol method => method.AssociatedSymbol is not null,
                    IFieldSymbol field => field.AssociatedSymbol is not null,
                    _ => false,
                }
            )
            .ToList();

        await Assert.That(associated.Count).IsGreaterThan(0);

        foreach (var member in associated)
        {
            await Assert.That(member.HasIgnore(TargetLanguage.TypeScript)).IsTrue();
            await Assert.That(member.HasIgnore(TargetLanguage.Dart)).IsFalse();
        }
    }
}
