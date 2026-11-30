using Metano.Tests.TreeShaking;

namespace Metano.Tests;

/// <summary>Round 3 A1: shared class extraction respects each target's heritage types.</summary>
public class Wave16SharedExtractionReviewTests
{
    [Test]
    public async Task TypeScript_RenamedInterface_HeritageAndConstraint()
    {
        var files = TranspileHelper.Transpile(
            """
            [Transpile, Name(TargetLanguage.TypeScript, "JsEntity")]
            public interface IEntity { int Id { get; } }
            [Transpile]
            public class Impl : IEntity { public int Id => 7; }
            [Transpile]
            public class Box<T> where T : IEntity { }
            """
        );

        await Assert.That(files["impl.ts"]).Contains("implements JsEntity");
        await Assert.That(files["box.ts"]).Contains("T extends JsEntity");

        var (exitCode, output) = await StrictTypeCheck.Run(new Dictionary<string, string>(), files);

        await Assert.That(exitCode).IsEqualTo(0).Because(output);
    }

    [Test]
    public async Task Dart_RenamedInterface_HeritageAndConstraint()
    {
        var (files, diagnostics) = DartTranspileHelper.Transpile(
            """
            [Transpile, Name(TargetLanguage.Dart, "DartEntity")]
            public interface IEntity { int Id { get; } }
            [Transpile]
            public class Impl : IEntity { public int Id => 7; }
            [Transpile]
            public class Box<T> where T : IEntity { }
            """
        );

        await Assert.That(diagnostics).IsEmpty();

        await Assert
            .That(files.Values.Single(text => text.Contains("class Impl")))
            .Contains("implements DartEntity");

        await Assert
            .That(files.Values.Single(text => text.Contains("class Box")))
            .Contains("T extends DartEntity");
    }

    [Test]
    public async Task Dart_CollectionInterface_HeritageAndConstraintKeepNominalReadOnlySet()
    {
        var (files, diagnostics) = DartTranspileHelper.Transpile(
            """
            using System.Collections;
            using System.Collections.Generic;
            [Transpile]
            public abstract class Items<T> : IReadOnlySet<T>
            {
                public abstract int Count { get; }
                public abstract bool Contains(T item);
                public abstract bool IsProperSubsetOf(IEnumerable<T> other);
                public abstract bool IsProperSupersetOf(IEnumerable<T> other);
                public abstract bool IsSubsetOf(IEnumerable<T> other);
                public abstract bool IsSupersetOf(IEnumerable<T> other);
                public abstract bool Overlaps(IEnumerable<T> other);
                public abstract bool SetEquals(IEnumerable<T> other);
                public abstract IEnumerator<T> GetEnumerator();
                IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
            }
            [Transpile]
            public class Box<T, U> where U : IReadOnlySet<T> { }
            """
        );

        await Assert.That(diagnostics).IsEmpty();

        await Assert
            .That(files.Values.Single(text => text.Contains("class Items")))
            .Contains("implements IReadOnlySet<T>");

        await Assert
            .That(files.Values.Single(text => text.Contains("class Box")))
            .Contains("U extends IReadOnlySet<T>");
    }
}
