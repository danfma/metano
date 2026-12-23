using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// #724 (spec 011 FR-024): a call that binds a reified type parameter passes its
/// descriptor whatever its C# form. Each program writes the calls next to their static
/// forms and its emitted code must print what .NET prints.
/// </summary>
public class ReducedCallDescriptorTests
{
    private const string Prelude = """
        using System;
        using System.Collections.Generic;
        using Metano.Annotations;

        [assembly: TranspileAssembly]

        namespace App;

        public sealed class Key<T>
        {
            public bool Is(object o) => o is T;
        }

        public sealed class Point { }

        """;

    [Test]
    public async Task ExtensionMethodCalledOnItsReceiver_PassesDescriptorsLikeItsStaticForm()
    {
        await AssertRunsAsDotnet(
            """
            public static class Ext
            {
                public static bool IsOf<T>(this object o) => o is T;
                public static bool IsInt<T>(this T v) => typeof(T) == typeof(int);
                public static string Zero<T>(this T v) => (v is T) + ":" + default(T);
                public static Key<T> ToKey<T>(this T v) => new Key<T>();
                public static Key<T?> ToNullableKey<T>(this T v) where T : struct => new Key<T?>();
                public static Key<Key<T>> Wrap<T>(this Key<T> key) => new Key<Key<T>>();
                public static bool Make<T>(this T v) where T : new() => new T() is T;
                public static bool Forward<T>(this T v) => v.IsInt();
                public static bool Optional<T>(this object o, int a = 1, params object[] rest) =>
                    o is T && a == 1;
            }

            public static class Use
            {
                private static bool Local(object o)
                {
                    bool Inner(object x) => x.IsOf<int>();
                    return Inner(o);
                }

                public static string Run()
                {
                    object five = 5;
                    string? none = null;
                    Func<object, bool> lambda = x => x.IsOf<int>();
                    Func<object, bool> group = Ext.IsOf<int>;

                    return $"is {five.IsOf<int>()} {Ext.IsOf<int>(five)}"
                        + $" typeof {5.IsInt()} {5.IsInt<int>()} {Ext.IsInt(5)}"
                        + $" default {5.Zero()} {Ext.Zero(5)}"
                        + $" key {5.ToKey().Is(five)} {Ext.ToKey(5).Is(five)}"
                        + $" nullableKey {5.ToNullableKey().Is(five)} {Ext.ToNullableKey(5).Is(five)}"
                        + $" chain {5.ToKey().Wrap().Is(5.ToKey())}"
                        + $" new {new Point().Make()} {Ext.Make(new Point())}"
                        + $" forward {5.Forward()} {Ext.Forward(5)}"
                        + $" optional {five.Optional<int>()} {five.Optional<int>(a: 1)} {five.Optional<int>(1, 2, 3)}"
                        + $" conditional {five?.IsOf<int>()} {none?.IsInt()}"
                        + $" lambda {lambda(five)} {group(five)} {Local(five)}";
                }
            }
            """
        );
    }

    [Test]
    public async Task ValueBuiltThroughReducedCall_AnswersRuntimeQuestionsLikeDotnet()
    {
        await AssertRunsAsDotnet(
            """
            public static class Ext
            {
                private static bool Probe<X>(object o) =>
                    o is X
                    && o switch { X _ => true, _ => false }
                    && typeof(X).IsInstanceOfType(o)
                    && typeof(X) == o.GetType();

                private static string Ask<X>(object made, object direct) =>
                    $"{made is X}{typeof(X) == made.GetType()}{made.Equals(direct)}{direct.Equals(made)}"
                    + $"{made.GetType() == direct.GetType()}{Probe<X>(made)}"
                    + $"{new HashSet<object> { made, direct }.Count}";

                public static string Bare<T>(this T v) => Ask<Key<T>>(new Key<T>(), new Key<T>());
                public static string OfList<T>(this T v) =>
                    Ask<Key<List<T>>>(new Key<List<T>>(), new Key<List<T>>());
                public static string OfKey<T>(this T v) =>
                    Ask<Key<Key<T>>>(new Key<Key<T>>(), new Key<Key<T>>());
                public static string OfDictionary<T>(this T v) =>
                    Ask<Key<Dictionary<string, T>>>(
                        new Key<Dictionary<string, T>>(),
                        new Key<Dictionary<string, T>>()
                    );
                public static string OfSet<T>(this T v) =>
                    Ask<Key<HashSet<T>>>(new Key<HashSet<T>>(), new Key<HashSet<T>>());
                public static string OfNullable<T>(this T v) where T : struct =>
                    Ask<Key<T?>>(new Key<T?>(), new Key<T?>());
                public static string OfNullableList<T>(this T v) where T : struct =>
                    Ask<Key<List<T?>>>(new Key<List<T?>>(), new Key<List<T?>>());
                public static string Tests<T>(this T v) where T : struct =>
                    $"{new Key<T?>().Is((int?)5)}{new Key<T>().Is(5)}";
            }

            public static class Use
            {
                public static string Run() =>
                    $"{5.Bare()} {5.OfList()} {5.OfKey()} {5.OfDictionary()} {5.OfSet()}"
                    + $" {5.OfNullable()} {5.OfNullableList()} {5.Tests()}";
            }
            """
        );
    }

    [Test]
    public async Task ExtensionBlockMember_PassesDescriptorsInEveryCallForm()
    {
        await AssertRunsAsDotnet(
            """
            public static class Ext
            {
                extension(object o)
                {
                    public bool Is<U>() => o is U;
                    public bool IsWhen<U>(int a = 1) => o is U && a == 1;
                    public static bool Accepts<U>(object x) => x is U;
                }

                public static string Forward<V>(this V v)
                {
                    object o = 5;
                    return $"{o.Is<V>()} {o.IsWhen<V>()} {object.Accepts<V>(o)}";
                }
            }

            public static class Use
            {
                public static string Run()
                {
                    object five = 5;

                    return $"{five.Is<int>()} {five.IsWhen<int>()} {object.Accepts<int>(five)}"
                        + $" {Ext.Is<int>(five)} {Ext.IsWhen<int>(five)} {Ext.Accepts<int>(five)}"
                        + $" {5.Forward()}";
                }
            }
            """
        );
    }

    [Test]
    public async Task CallWithoutInvocationSyntax_PassesDescriptorsAndReifiesItsCaller()
    {
        await AssertRunsAsDotnet(
            """
            public sealed class Bag : System.Collections.IEnumerable
            {
                public List<bool> Items = new();
                public System.Collections.IEnumerator GetEnumerator() => Items.GetEnumerator();
                public void Add<T>(T x) => Items.Add(typeof(T) == typeof(int));
            }

            public sealed class Holder
            {
                public Bag Bag { get; } = new();
            }

            [System.Runtime.CompilerServices.InterpolatedStringHandler]
            public ref struct Kinds
            {
                public string Text = "";
                public Kinds(int literalLength, int formattedCount) { }
                public void AppendLiteral(string s) => Text += s;
                public void AppendFormatted<T>(T x) => Text += (typeof(T) == typeof(int)).ToString();
            }

            public static class Use
            {
                private static Bag Make<V>(V v) => new Bag { v };

                private static string Take(Kinds handler) => handler.Text;

                private static string Format<V>(V v) => Take($"a{v}");

                public static string Run()
                {
                    var bag = new Bag { 1, "a" };
                    var holder = new Holder { Bag = { 2 } };

                    return $"{bag.Items[0]} {bag.Items[1]} {holder.Bag.Items[0]} {Make(3).Items[0]}"
                        + $" {Take($"{4}")} {Format(5)}";
                }
            }
            """
        );
    }

    [Test]
    [Arguments("public static class Caller { public static bool Run<T>(object o) => CALL; }")]
    [Arguments(
        "public sealed class Caller<T> { public static bool operator !(Caller<T> x) { object o = 1; return CALL; } }"
    )]
    [Arguments(
        "public interface ICaller { bool Run<T>(object o); } public sealed class Caller : ICaller { public bool Run<T>(object o) => CALL; }"
    )]
    public async Task CallerThatCannotCarryDescriptor_ReportsWhatTheStaticFormReports(string caller)
    {
        string[] Diagnose(string call) =>
            [
                .. TranspileHelper
                    .TranspileWithDiagnostics(
                        $$"""
                        using Metano.Annotations;

                        [assembly: TranspileAssembly]
                        [assembly: EmitPackage("acme")]

                        namespace App;

                        internal static class Ext
                        {
                            internal static bool IsOf<T>(this object o) => o is T;
                        }

                        {{caller.Replace("CALL", call)}}
                        """
                    )
                    .Diagnostics.Where(d => d.Code == DiagnosticCodes.UnreifiableTypeParameter)
                    .Select(d => d.Message),
            ];

        var reduced = Diagnose("o.IsOf<T>()");

        await Assert.That(reduced).IsNotEmpty();
        await Assert.That(reduced).IsEquivalentTo(Diagnose("Ext.IsOf<T>(o)"));
    }

    [Test]
    public async Task InternalGenericOfReferencedProject_ReceivesItsDescriptors()
    {
        const string consumer = """
            using System;
            using Lib;
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace App;

            public sealed class Point { }

            public sealed class Derived : Base
            {
                public bool Call(object o) => Both<int>(o) && this.Both<int>(o);
            }

            public static class Use
            {
                private static bool Forward<V>(object o) =>
                    o.IsExtension<V>() && Hidden.IsOf<V>(o) && Shelf<V>.Holds(o);

                public static string Run()
                {
                    object five = 5;
                    Func<object, bool> group = Hidden.IsOf<int>;

                    return $"{Hidden.IsOf<int>(five)} {five.IsExtension<int>()}"
                        + $" {Hidden.Optional<int>(five, 1, 2)} {Hidden.Plain(5)} {five.Block<int>()}"
                        + $" {Shelf<int>.Holds(five)} {new Base().Own<int>(five)}"
                        + $" {new Derived().Call(five)} {Forward<int>(five)} {group(five)}"
                        + $" {Hidden.IsOf<Point>(new Point())}";
                }
            }
            """;

        var library = TranspileHelper.Transpile(InternalGenericsLibrary);

        var (files, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            InternalGenericsLibrary,
            consumer
        );

        await Assert.That(diagnostics).IsEmpty();

        await Assert
            .That(
                await Support.BunTestRunner.Run(
                    files,
                    "import { Use } from './app/use.ts';\nconsole.log(Use.run());",
                    ("acme-lib", library)
                )
            )
            .IsEqualTo("True True True plain True True True True True True True");
    }

    [Test]
    public async Task InternalGenericOfReferencedAssemblyWithoutSources_ReportsMS0054()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithLibraryImageAndDiagnostics(
            InternalGenericsLibrary,
            """
            using Lib;
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace App;

            public static class Use
            {
                public static bool Run(object o) => o.IsExtension<int>();
            }
            """
        );

        var reported = diagnostics.Where(d => d.Code == DiagnosticCodes.UnreifiableTypeParameter);

        await Assert.That(reported.Count()).IsEqualTo(1);
        await Assert.That(reported.Single().Message).Contains("Hidden.IsExtension");
    }

    private const string InternalGenericsLibrary = """
        using System.Runtime.CompilerServices;
        using Metano.Annotations;

        [assembly: TranspileAssembly]
        [assembly: EmitPackage("acme-lib")]
        [assembly: InternalsVisibleTo("TestConsumer")]

        namespace Lib;

        public static class Hidden
        {
            internal static bool IsOf<T>(object o) => o is T;
            internal static bool IsExtension<T>(this object o) => o is T;
            internal static bool Optional<T>(object o, int a = 1, params object[] rest) =>
                o is T && a == 1;
            internal static string Plain<T>(T v) => "plain";

            extension(object o)
            {
                internal bool Block<U>() => o is U;
            }
        }

        public static class Shelf<T>
        {
            internal static bool Holds(object o) => o is T;
        }

        public class Base
        {
            protected internal bool Both<T>(object o) => o is T;
            internal bool Own<T>(object o) => o is T;
        }
        """;

    private static async Task AssertRunsAsDotnet(string program)
    {
        var source = Prelude + program;
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(source);

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        var emitted = await Support.BunTestRunner.Run(
            files,
            "import { Use } from './app/use.ts';\nconsole.log(Use.run());"
        );

        await Assert.That(emitted).IsEqualTo(RunDotnet(source));
    }

    private static string RunDotnet(string source)
    {
        using var image = new MemoryStream();
        var emitted = TranspileHelper.CompileLibrary(source).Emit(image);

        if (!emitted.Success)
            throw new InvalidOperationException(string.Join("\n", emitted.Diagnostics));

        var run = System
            .Reflection.Assembly.Load(image.ToArray())
            .GetType("App.Use")!
            .GetMethod("Run")!;

        return (string)run.Invoke(null, null)!;
    }
}
