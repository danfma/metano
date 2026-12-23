namespace Metano.Tests.Caching;

/// <summary>
/// An edit of a derived class that changes what its instances carry reaches the files that
/// construct it, although those did not change (#724).
/// </summary>
public class DerivedClassIncrementalTests : IDisposable
{
    private const string Family = """
        using Metano.Annotations;

        [assembly: TranspileAssembly]

        namespace App;

        public class Base<T>
        {
            public bool Holds(object value) => value is T;
        }

        public class Plain<T> { }

        """;

    private const string Caller = """
        namespace App;

        public static class Use
        {
            public static object Make() => new Derived<int>();
        }
        """;

    private readonly IncrementalBuild _build = new();

    public void Dispose() => _build.Dispose();

    [Test]
    public async Task DerivedClassThatStartsReadingItsTypeParameter_UpdatesTheCaller()
    {
        var before = await _build.Run(Sources("public class Derived<T> : Plain<T> { }"));

        var after = await _build.Run(
            Sources(
                "public class Derived<T> : Plain<T> { public bool Is(object value) => value is T; }"
            )
        );

        await Assert.That(before.CallerText).DoesNotContain("Int32Type");

        await Assert
            .That(after.CallerText)
            .Contains("new (specializeClass(Derived, [Int32Type]))<number>()");
    }

    [Test]
    public async Task DerivedClassThatChangesItsBase_UpdatesTheCaller()
    {
        var before = await _build.Run(Sources("public class Derived<T> : Base<T> { }"));
        var after = await _build.Run(Sources("public class Derived<T> : Plain<T> { }"));

        await Assert
            .That(before.CallerText)
            .Contains("new (specializeClass(Derived, [Int32Type]))<number>()");

        await Assert.That(after.CallerText).DoesNotContain("Int32Type");
    }

    private static Sources Sources(string derived) =>
        new([new SourceFile("Family.cs", Family + derived), new SourceFile("use.cs", Caller)]);
}
