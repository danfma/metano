namespace Metano.Tests;

/// <summary>
/// The runtime type descriptor of a class with a constrained type parameter
/// erases that parameter to its single constraint type (a <c>new()</c> or
/// <c>struct</c> constraint adds no type), or to <c>any</c> when several
/// constraint types exist, so strict TypeScript accepts the descriptor's type
/// argument (#853).
/// </summary>
public class ConstrainedDescriptorArgumentTests
{
    [Test]
    [Arguments("IShape", "Square", "ClassType<Holder<IShape>>")]
    [Arguments("IShape, IComparable<T>", "Square", "ClassType<Holder<any>>")]
    [Arguments("IShape, new()", "Square", "ClassType<Holder<IShape>>")]
    [Arguments("class, IShape", "Square", "ClassType<Holder<IShape>>")]
    [Arguments("Square", "Square", "ClassType<Holder<Square>>")]
    [Arguments("struct, IShape", "Dot", "ClassType<Holder<IShape>>")]
    public async Task ConstrainedParameter_ErasesToAnAcceptedArgument(
        string constraint,
        string argument,
        string descriptorType
    )
    {
        var files = TranspileHelper.Transpile(
            $$"""
            [Transpile]
            public interface IShape { double Area(); }

            [Transpile]
            public class Square : IShape, IComparable<Square>
            {
                public double Area() => 4;

                public int CompareTo(Square? other) => 0;
            }

            [Transpile]
            public struct Dot : IShape
            {
                public double Area() => 0;
            }

            [Transpile]
            public class Holder<T> where T : {{constraint}}
            {
                public string Kind() => typeof(T).Name;
            }

            [Transpile]
            public static class Probes
            {
                public static string Name() => typeof(Holder<{{argument}}>).Name;

                public static bool Is(object o) => o is Holder<{{argument}}>;
            }
            """
        );

        var (exitCode, output) = await Support.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        var holder = files["holder.ts"];

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
        await Assert.That(holder).Contains(descriptorType);
        await Assert.That(holder).DoesNotContain("Holder<unknown>");
    }
}
