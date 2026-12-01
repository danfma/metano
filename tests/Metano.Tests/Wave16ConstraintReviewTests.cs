using Metano.Tests.TreeShaking;

namespace Metano.Tests;

/// <summary>Retained reproductions of Group B review findings 1–3 (#842).</summary>
public class Wave16ConstraintReviewTests
{
    [Test]
    [Arguments("class")]
    [Arguments("class?")]
    [Arguments("notnull")]
    public async Task Finding1_ClassDescriptorForwarding_RespectsBounds(string constraint)
    {
        var files = TranspileHelper.Transpile(
            $$"""
            [Transpile]
            public class Slots<T> where T : {{constraint}}
            {
                public Slots() { }
                public string Kind() => typeof(T).Name;
            }
            [Transpile]
            public static class Probes
            {
                public static string Name() => typeof(Slots<string>).Name;
            }
            """
        );

        var (exitCode, output) = await StrictTypeCheck.Run(new Dictionary<string, string>(), files);

        await Assert.That(exitCode).IsEqualTo(0).Because(output);
    }

    [Test]
    public async Task Finding1_StructDefaultForwarding_RespectsBounds()
    {
        var files = TranspileHelper.Transpile(
            """
            [Transpile]
            public struct Cell<T> where T : notnull
            {
                public string Kind() => typeof(T).Name;
            }
            [Transpile]
            public static class Probes
            {
                public static string Name() => typeof(Cell<int>).Name;
            }
            """
        );

        var (exitCode, output) = await StrictTypeCheck.Run(new Dictionary<string, string>(), files);

        await Assert.That(exitCode).IsEqualTo(0).Because(output);
    }

    [Test]
    public async Task Finding2_ClosedFamilyDescriptor_PreservesFixedCases()
    {
        var files = TranspileHelper.Transpile(
            """
            [Transpile]
            public closed record Tree<T> where T : notnull;
            [Transpile]
            public sealed record Leaf<T>(T Value) : Tree<T> where T : notnull;
            [Transpile]
            public sealed record IntLeaf(int Value) : Tree<int>;
            [Transpile]
            public static class Probes
            {
                public static string Name() => typeof(Tree<int>).Name + typeof(IntLeaf).Name;
            }
            """ + ClosedFamilyUnionTests.ClosedPolyfill
        );

        var (exitCode, output) = await StrictTypeCheck.Run(new Dictionary<string, string>(), files);

        await Assert.That(exitCode).IsEqualTo(0).Because(output);
        await Assert.That(files["tree.ts"]).Contains("ClassType<Tree$Base<any>>");
    }

    [Test]
    [Arguments("class, IEntity")]
    [Arguments("IEntity")]
    public async Task Finding2_DescriptorConstraint_UsesTargetNameAndOrigin(string constraint)
    {
        var files = TranspileHelper.Transpile(
            $$"""
            [Transpile, Name(TargetLanguage.TypeScript, "JsEntity")]
            public interface IEntity { int Id { get; } }
            [Transpile]
            public class Impl : IEntity { public int Id => 7; }
            [Transpile]
            public class Box<T> where T : {{constraint}}
            {
                public Box() { }
                public string Kind() => typeof(T).Name;
            }
            [Transpile]
            public static class Probes
            {
                public static string Name() => typeof(Box<Impl>).Name;
            }
            """
        );

        var (exitCode, output) = await StrictTypeCheck.Run(new Dictionary<string, string>(), files);

        await Assert.That(exitCode).IsEqualTo(0).Because(output);
        await Assert.That(files["box.ts"]).Contains("ClassType<Box<JsEntity>>");
    }

    [Test]
    public async Task Finding3_NullableDependentConstraint_ExcludesUndefined()
    {
        var files = TranspileHelper.Transpile(
            """
            [Transpile]
            public static class Probes
            {
                public static object? Take(object? value) => value;
                public static object? Pass<T, U>(T value) where T : class?, U => Take(value);
            }
            """
        );

        var (exitCode, output) = await StrictTypeCheck.Run(new Dictionary<string, string>(), files);

        await Assert.That(exitCode).IsEqualTo(0).Because(output);
        await Assert.That(files["probes.ts"]).Contains("T extends U & ({} | null)");
    }
}
