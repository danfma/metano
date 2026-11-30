using Metano.Tests.TreeShaking;

namespace Metano.Tests;

/// <summary>Spec FR-064: generic bounds preserve the declared nullability (#842).</summary>
public class GenericNullabilityConstraintTests
{
    [Test]
    public async Task KindConstraints_EmitStrictAssignableBounds()
    {
        var files = TranspileHelper.Transpile(
            """
            [Transpile]
            public static class Constraints
            {
                public static void Take(object value) { }
                public static void Pass<T>(T value) where T : class => Take(value);
                public static void NonNull<T>(T value) where T : notnull => Take(value);
                public static T Nullable<T>(T value) where T : class? => value;
                public static T Free<T>(T value) => value;
            }
            [Transpile]
            public interface IContainer<T> where T : class? { T Value { get; } }
            [Transpile]
            public class Box<T> where T : class { public T Echo(T value) => value; }
            [Transpile]
            public delegate T Transform<T>(T value) where T : notnull;
            """
        );

        await Assert.That(files["constraints.ts"]).Contains("pass<T extends {}>");
        await Assert.That(files["constraints.ts"]).Contains("nonNull<T extends {}>");
        await Assert.That(files["constraints.ts"]).Contains("nullable<T extends {} | null>");
        await Assert.That(files["constraints.ts"]).Contains("free<T>");
        await Assert.That(files["i-container.ts"]).Contains("IContainer<T extends {} | null>");
        await Assert.That(files["box.ts"]).Contains("Box<T extends {}>");
        await Assert.That(files["transform.ts"]).Contains("Transform<T extends {}>");

        var (exitCode, output) = await StrictTypeCheck.Run(new Dictionary<string, string>(), files);

        await Assert.That(exitCode).IsEqualTo(0).Because(output);
    }

    [Test]
    public async Task NamedConstraint_AlreadyExcludesNull()
    {
        var files = TranspileHelper.Transpile(
            """
            [Transpile]
            public class Entity { public int Id { get; set; } }
            [Transpile]
            public interface IEntity { int Id { get; } }
            [Transpile]
            public static class Constraints
            {
                public static T Named<T>(T value) where T : Entity => value;
                public static T Combined<T>(T value) where T : class, IEntity => value;
                public static T NullableCombined<T>(T value) where T : class?, IEntity => value;
                public static T ParameterBound<T, U>(T value) where T : class, U => value;
            }
            """
        );

        await Assert.That(files["constraints.ts"]).Contains("named<T extends Entity>");
        await Assert.That(files["constraints.ts"]).Contains("combined<T extends IEntity>");
        await Assert.That(files["constraints.ts"]).Contains("nullableCombined<T extends IEntity>");
        await Assert.That(files["constraints.ts"]).Contains("parameterBound<T extends U & {}, U>");

        var (exitCode, output) = await StrictTypeCheck.Run(new Dictionary<string, string>(), files);

        await Assert.That(exitCode).IsEqualTo(0).Because(output);
    }
}
