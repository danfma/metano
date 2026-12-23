using Metano.Tests.Support;

namespace Metano.Tests;

/// <summary>
/// Generic classes keep their type arguments on the prototype of a specialization (#724):
/// every construction passes them, whichever way it is written. The expected values are
/// the C# ones; <c>tests/Conformance/probes/SpecializationProbes.cs</c> holds the same
/// shapes against .NET under Bun and Node.
/// </summary>
public class SpecializationBehaviorTests
{
    [Test]
    public async Task DerivedClassesWithOverloadsAndParams_PassTheirBaseTypeArguments()
    {
        var output = await Run(
            """
            public class Box<T>
            {
                public bool Is(object o) => o is T;
            }

            public class Over<T> : Box<T>
            {
                public Over(int x) { }
                public Over(string s) { }
            }

            public class DerivedOver : Over<int>
            {
                public DerivedOver(int x) : base(x) { }
                public DerivedOver(string s) : base(s) { }
            }

            public class Named<T> : Box<T>
            {
                public int Count;
                public Named(params int[] items) => Count = items.Length;
            }

            public class ParamsDerived : Named<int>
            {
                public ParamsDerived() : base(1, 2, 3) { }
            }

            public class VirtualBase
            {
                public string Seen;
                public VirtualBase() => Seen = Describe();
                public virtual string Describe() => "base";
            }

            public class VirtualDerived<T> : VirtualBase
            {
                public override string Describe() => typeof(T).Name;
            }

            public static class Probe
            {
                public static string Run() =>
                    $"{new DerivedOver(1).Is(1)}|{new DerivedOver("q").Is("q")}"
                    + $"|{new ParamsDerived().Count}|{new ParamsDerived().Is(1)}"
                    + $"|{new VirtualDerived<string>().Seen}";
            }
            """
        );

        await Assert.That(output).IsEqualTo("True|False|3|True|String");
    }

    /// <summary>
    /// A field or auto-property without an initializer, whose struct type carries type
    /// arguments, starts at the specialized zero value.
    /// </summary>
    [Test]
    public async Task FieldsWithoutAnInitializer_StartAtTheSpecializedZeroValue()
    {
        var output = await Run(
            """
            public struct Cell<T>
            {
                public int Size;
                public string Name() => typeof(T).Name;
            }

            public struct Holding
            {
                public Cell<int> Inner;
            }

            public struct HoldingWithCtor
            {
                public Cell<int> Inner;
                public int Number;
                public HoldingWithCtor(int number) => Number = number;
            }

            public class Fields
            {
                public Cell<double> Field;
                public Cell<string> Property { get; set; }
                public Holding Nested;
            }

            public class Generic<T>
            {
                public Cell<T> Field;
                public bool Is(object o) => o is T;
            }

            public static class Probe
            {
                public static string Run()
                {
                    var fields = new Fields();

                    return $"{fields.Field.Name()}|{fields.Property.Name()}"
                        + $"|{fields.Nested.Inner.Name()}|{new Holding().Inner.Name()}"
                        + $"|{new HoldingWithCtor(1).Inner.Name()}|{new Generic<int>().Field.Name()}";
                }
            }
            """
        );

        await Assert.That(output).IsEqualTo("Double|String|Int32|Int32|Int32|Int32");
    }

    /// <summary>
    /// The parameterless branch of a struct with several constructors zeroes its fields
    /// with their type arguments too.
    /// </summary>
    [Test]
    public async Task TheImplicitConstructorOfADispatchedStruct_PassesTheTypeArguments()
    {
        var output = await Run(
            """
            public struct Cell<T>
            {
                public int Size;
                public string Name() => typeof(T).Name;
            }

            public struct Holder
            {
                public Cell<int> Inner;
                public int Number;
                public Holder(int number) => Number = number;
                public Holder(string text) => Number = text.Length;
            }

            public struct Generic<T>
            {
                public Cell<T> Inner;
                public int Number;
                public Generic(int number) => Number = number;
                public Generic(string text) => Number = text.Length;
                public bool Is(object o) => o is T;
            }

            public static class Probe
            {
                public static string Run() =>
                    $"{new Holder().Inner.Name()}|{new Generic<string>().Inner.Name()}";
            }
            """
        );

        await Assert.That(output).IsEqualTo("Int32|String");
    }

    /// <summary>
    /// A consumer compiled with <c>noImplicitOverride</c> accepts a class whose base
    /// already states what it gives its own base.
    /// </summary>
    [Test]
    public async Task BaseTypeArgumentsOfADeeperDerivedClass_AreMarkedOverride()
    {
        var files = TranspileHelper.Transpile(
            """
            [assembly: TranspileAssembly]

            public class Box<T>
            {
                public bool Is(object o) => o is T;
            }

            public class Numbers<T> : Box<int>
            {
                public bool Second(object o) => o is T;
            }

            public class Leaf : Numbers<string> { }
            """
        );

        await Assert.That(files["numbers.ts"]).Contains("static $baseTypeArguments()");
        await Assert.That(files["leaf.ts"]).Contains("static override $baseTypeArguments()");
    }

    [Test]
    public async Task AGenericInterpolatedStringHandler_IsBuiltWithItsTypeArguments()
    {
        var output = await Run(
            """
            [System.Runtime.CompilerServices.InterpolatedStringHandler]
            public class Handler<T>
            {
                public string Text = "";
                public Handler(int literalLength, int formattedCount) { }
                public void AppendLiteral(string value) => Text += value;
                public void AppendFormatted(int value) => Text += value;
                public string Describe() => Text + " " + typeof(T).Name;
            }

            public static class Probe
            {
                static string Describe(Handler<int> handler) => handler.Describe();

                public static string Run() => Describe($"a{1}");
            }
            """
        );

        await Assert.That(output).IsEqualTo("a1 Int32");
    }

    /// <summary>
    /// The zero value of <c>Wrap&lt;int&gt;</c> reads <c>T</c>'s default and holds type
    /// arguments only two structs down: built by <c>new</c>, <c>Value</c> would be unset.
    /// </summary>
    [Test]
    public async Task ZeroValueHoldingTypeArgumentsTwoStructsDown_IsBuiltWithItsOwn()
    {
        var output = await Run(
            """
            public struct Tested<T>
            {
                public bool Accepts(object o) => o is T;
            }

            public struct Middle<T>
            {
                public Tested<T> Inner;
            }

            public struct Outer
            {
                public Middle<int> Nested;
            }

            public struct Wrap<T>
            {
                public T Value;
                public Outer Fixed;
            }

            public class Holder
            {
                public Wrap<int> Wrapped;
            }

            public static class Probe
            {
                public static string Run()
                {
                    var holder = new Holder();

                    return $"{holder.Wrapped.Value}|{holder.Wrapped.Fixed.Nested.Inner.Accepts(1)}";
                }
            }
            """
        );

        await Assert.That(output).IsEqualTo("0|True");
    }

    /// <summary>
    /// <c>$baseTypeArguments</c> is static, so it declares the class type parameters that the
    /// closed types it states name.
    /// </summary>
    [Test]
    public async Task BaseTypeArgumentsNamingTheClassParameters_TypeCheck()
    {
        var files = TranspileHelper.Transpile(
            """
            [assembly: TranspileAssembly]

            public class Box<T>
            {
                public bool Is(object o) => o is T;
            }

            public struct Cell<T> { public T Value; }
            public record Pair<TFirst, TSecond>(TFirst First, TSecond Second);
            public interface IThing<T> { }
            public class Thing<T> : IThing<T> { }
            public class OfStruct<T> : Box<Cell<T>> { }
            public class OfRecord<T> : Box<Pair<T, int>> { }
            public class OfInterface<T> : Box<IThing<T>> { }
            public class OfClass<T> : Box<Thing<T>> { }
            public class OfConstrained<TItem, TOwner> : Box<Thing<TItem>>
                where TItem : IThing<TOwner> { }
            """
        );

        var (exitCode, output) = await StrictTypeCheck.Run(files);

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    private static async Task<string> Run(string source)
    {
        var files = TranspileHelper.Transpile(
            "using Metano.Annotations;\n[assembly: TranspileAssembly]\n" + source
        );

        return await BunTestRunner.Run(
            files,
            "import { Probe } from './probe.ts';\nconsole.log(Probe.run());"
        );
    }
}
