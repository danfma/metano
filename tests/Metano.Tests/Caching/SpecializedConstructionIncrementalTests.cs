namespace Metano.Tests.Caching;

/// <summary>
/// An edit of a body alone that makes a class read its type argument reaches the files that
/// construct it: the incremental output is the clean one (#724).
/// </summary>
public class SpecializedConstructionIncrementalTests : IDisposable
{
    private const string Caller = """
        namespace App;

        public static class Use
        {
            public static object Make() => new Box<int>();
        }
        """;

    private readonly IncrementalBuild _incremental = new();
    private readonly IncrementalBuild _clean = new();

    public void Dispose()
    {
        _incremental.Dispose();
        _clean.Dispose();
    }

    [Test]
    public async Task BodyThatStartsReadingItsTypeParameter_UpdatesTheCaller()
    {
        var reading = Sources("value is T");

        var before = await _incremental.Run(Sources("value is null"));
        var after = await _incremental.Run(reading);
        var clean = await _clean.Run(reading);

        await Assert.That(before.CallerText).DoesNotContain("specializeClass");
        await Assert.That(after.CallerText).Contains("specializeClass(Box, [Int32Type])");
        await Assert.That(after.CallerText).IsEqualTo(clean.CallerText);
    }

    private static Sources Sources(string answer) =>
        new([
            new SourceFile(
                "Box.cs",
                $$"""
                using Metano.Annotations;

                [assembly: TranspileAssembly]

                namespace App;

                public class Box<T>
                {
                    public bool Holds(object value) => {{answer}};
                }
                """
            ),
            new SourceFile("use.cs", Caller),
        ]);
}
