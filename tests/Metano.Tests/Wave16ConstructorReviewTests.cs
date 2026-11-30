using Metano.Tests.TreeShaking;

namespace Metano.Tests;

/// <summary>Retained reproduction of Group B review finding 5 (#838).</summary>
public class Wave16ConstructorReviewTests
{
    [Test]
    public async Task A2_NestedTypeInGenericMethod_ReifiesContainingParameter()
    {
        var files = TranspileHelper.Transpile(
            """
            [Transpile]
            public class Outer<T>
            {
                [Transpile] public class Inner { public int Value => 7; }
            }
            [Transpile]
            public static class Probes
            {
                public static string Nested<T>()
                {
                    var value = new Outer<T>.Inner();
                    return typeof(Outer<T>.Inner).Name + "|" + value.Value;
                }
                public static string Run() => Nested<int>() + "|" + Nested<string>();
            }
            """
        );

        var (exitCode, output) = await StrictTypeCheck.Run(new Dictionary<string, string>(), files);

        await Assert.That(exitCode).IsEqualTo(0).Because(output);
        await Assert.That(files["probes.ts"]).Contains("RuntimeType<T>");
        await Assert.That(files["probes.ts"]).Contains("new Outer.Inner<T>()");
        await Assert.That(files["probes.ts"]).Contains("Outer.Inner.$runtimeType.name");
        await Assert.That(files["probes.ts"]).Contains("Probes.nested<number>(Int32Type)");
        await Assert.That(files["probes.ts"]).Contains("Probes.nested<string>(StringType)");
    }

    [Test]
    public async Task Finding5_ContainingTypeParameterOccurrence_KeepsConstructorInference()
    {
        var files = TranspileHelper.Transpile(
            """
            [Transpile]
            public class Outer<T> { [Transpile] public class Inner { public int Value => 7; } }
            [Transpile]
            public class Box<T>
            {
                public Box(Outer<T>.Inner value) { }
            }
            [Transpile]
            public static class Probes
            {
                public static Box<int> Make(Outer<int>.Inner value) => new Box<int>(value);
            }
            """
        );

        var (exitCode, output) = await StrictTypeCheck.Run(new Dictionary<string, string>(), files);

        await Assert.That(exitCode).IsEqualTo(0).Because(output);
        await Assert.That(files["probes.ts"]).Contains("new Box(value)");
    }
}
