using Metano.Tests.TreeShaking;

namespace Metano.Tests;

/// <summary>FR-064: constructor inference must not erase unused class arguments (#838).</summary>
public class ConstructorTypeArgumentInferenceTests
{
    [Test]
    public async Task MissingParameter_RequiresExplicitTypeArguments()
    {
        var files = TranspileHelper.Transpile(
            """
            [Transpile]
            public class Tagged<T>
            {
                public Tagged(int tag, int count) { }
                public T Echo(T value) => value;
            }
            [Transpile]
            public class Pair<T, U>
            {
                public Pair(T value, int count) { }
                public U Echo(U value) => value;
            }
            [Transpile]
            public static class Creation
            {
                public static Tagged<int> Explicit() { var value = new Tagged<int>(1, 1); return value; }
                public static Tagged<string> TargetTyped() => new(1, 1);
                public static Pair<int, string> Partial() => new Pair<int, string>(1, 2);
            }
            """
        );

        await Assert.That(files["creation.ts"]).Contains("new Tagged<number>(1, 1)");
        await Assert.That(files["creation.ts"]).Contains("new Tagged<string>(1, 1)");
        await Assert.That(files["creation.ts"]).Contains("new Pair<number, string>(1, 2)");

        var (exitCode, output) = await StrictTypeCheck.Run(new Dictionary<string, string>(), files);

        await Assert.That(exitCode).IsEqualTo(0).Because(output);
    }

    [Test]
    public async Task NestedParameterOccurrences_KeepInference()
    {
        var files = TranspileHelper.Transpile(
            """
            [Transpile]
            public class Box<T>
            {
                public Box(T[] values, System.Func<T, T> transform) { }
                public T Echo(T value) => value;
            }
            [Transpile]
            public static class Creation
            {
                public static Box<int> Make() => new Box<int>(new[] { 1 }, x => x + 1);
            }
            """
        );

        await Assert
            .That(files["creation.ts"])
            .Contains("new Box([1], (x: number) => (x + 1) | 0)");

        await Assert.That(files["creation.ts"]).DoesNotContain("new Box<number>");

        var (exitCode, output) = await StrictTypeCheck.Run(new Dictionary<string, string>(), files);

        await Assert.That(exitCode).IsEqualTo(0).Because(output);
    }
}
