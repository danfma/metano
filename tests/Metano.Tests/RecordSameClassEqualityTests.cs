namespace Metano.Tests;

/// <summary>
/// A synthesized <c>equals</c> tests the exact class with <c>isSameClass</c> where the
/// record, or a record deriving from it, carries type arguments (#724).
/// </summary>
public class RecordSameClassEqualityTests
{
    private const string PrototypeTest =
        "Object.getPrototypeOf(other) === Object.getPrototypeOf(this)";

    [Test]
    public async Task ReifiedRecord_AndItsDerivedOnes_CompareTheExactClass()
    {
        var files = TranspileHelper.Transpile(
            """
            [assembly: TranspileAssembly]

            public record Tag<T>(int Id)
            {
                public bool Accepts(object value) => value is T;
            }

            public sealed record NamedTag<T>(int Id) : Tag<T>(Id);

            public static class Probe
            {
                public static string Run()
                {
                    var tag = new Tag<int>(1);
                    Tag<int> named = new NamedTag<int>(1);

                    return $"{tag.Equals(new Tag<int>(1))}|{tag.Equals(new Tag<int>(2))}|"
                        + $"{tag.Equals(named)}|{named.Equals(tag)}|"
                        + $"{named.Equals(new NamedTag<int>(1))}|{tag.Equals(null)}";
                }
            }
            """
        );

        await Assert.That(files["tag.ts"]).Contains("isSameClass(this, other) && this.id");
        await Assert.That(files["tag.ts"]).DoesNotContain(PrototypeTest);

        var output = await Support.BunTestRunner.Run(
            files,
            "import { Probe } from './probe.ts';\nconsole.log(Probe.run());"
        );

        await Assert.That(output).IsEqualTo("True|False|False|False|True|False");
    }

    [Test]
    public async Task RootOfAReifiedRecord_ComparesTheExactClass()
    {
        var files = TranspileHelper.Transpile(
            """
            [assembly: TranspileAssembly]

            public record Shape(int Id);

            public sealed record Typed<T>(int Id) : Shape(Id)
            {
                public bool Accepts(object value) => value is T;
            }
            """
        );

        await Assert.That(files["shape.ts"]).Contains("isSameClass(this, other) && this.id");
    }

    [Test]
    public async Task RecordWithoutTypeArguments_KeepsThePrototypeTest()
    {
        var files = TranspileHelper.Transpile(
            """
            [assembly: TranspileAssembly]

            public record Box<T>(T Value);

            public record Plain(int Id);
            """
        );

        await Assert.That(files["box.ts"]).Contains(PrototypeTest);
        await Assert.That(files["plain.ts"]).Contains(PrototypeTest);
        await Assert.That(files["plain.ts"]).DoesNotContain("isSameClass");
    }

    [Test]
    public async Task OverloadedEquals_OfAReifiedRecord_DispatchesByTheExactClass()
    {
        var files = TranspileHelper.Transpile(
            """
            [assembly: TranspileAssembly]

            public sealed record Tag<T>(int Id)
            {
                public bool Accepts(object value) => value is T;

                public bool Equals(int id) => Id == id;
            }

            public static class Probe
            {
                public static string Run()
                {
                    var tag = new Tag<int>(1);

                    return $"{tag.Equals(new Tag<int>(1))}|{tag.Equals(1)}|{tag.Equals(2)}";
                }
            }
            """
        );

        await Assert.That(files["tag.ts"]).Contains("isSameClass(this, args[0])");
        await Assert.That(files["tag.ts"]).DoesNotContain("Object.getPrototypeOf");

        var output = await Support.BunTestRunner.Run(
            files,
            "import { Probe } from './probe.ts';\nconsole.log(Probe.run());"
        );

        await Assert.That(output).IsEqualTo("True|True|False");
    }

    // .NET answers False. The arguments live in the instance slot, which isSameClass does
    // not read; keeping them on the prototype flips this to False.
    [Test]
    public async Task RecordsClosedOverDifferentArguments_StillCompareEqual()
    {
        var (files, _) = TranspileHelper.TranspileWithDiagnostics(
            """
            [assembly: TranspileAssembly]

            public record Tag<T>(int Id)
            {
                public bool Holds(object value) => value is T;
            }

            public static class Probe
            {
                public static string Run() =>
                    $"{new Tag<int>(1).Equals((object)new Tag<string>(1))}";
            }
            """
        );

        var output = await Support.BunTestRunner.Run(
            files,
            "import { Probe } from './probe.ts';\nconsole.log(Probe.run());"
        );

        await Assert.That(output).IsEqualTo("True");
    }
}
