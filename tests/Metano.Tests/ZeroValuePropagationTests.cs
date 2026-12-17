using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// A method that cannot take hidden parameters takes no descriptor for a zero value
/// (#851), so it gives its callers nothing to pass on (#912). A caller keeps its
/// hidden parameter only for a runtime question, or for a zero value reached through a
/// method that does take the descriptor.
/// </summary>
public class ZeroValuePropagationTests
{
    private const string ClosedMethodFragment = "cannot take hidden type-argument descriptors";

    private const string Package = """
        [assembly: TranspileAssembly]
        [assembly: EmitPackage("lib")]

        public struct Prop<T>
        {
            private T _value;

            public T Value => _value;
        }

        """;

    [Test]
    public async Task CallerOfAClosedMethod_TakesNoHiddenParameter()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Package
                + """
                public static class Make
                {
                    internal static Prop<U> Inner<U>()
                        where U : struct => default;

                    public static Prop<U> Outer<U>()
                        where U : struct => Inner<U>();

                    internal static Prop<U> Caller<U>()
                        where U : struct => Outer<U>();

                    public static int Run() => Caller<int>().Value;
                }
                """
        );

        var make = files["make.ts"];

        await Assert.That(make).Contains("static inner<U>(U$type: RuntimeType<U>): Prop<U> {");
        await Assert.That(make).Contains("static outer<U>(): Prop<U> {");
        await Assert.That(make).Contains("Make.inner<U>(unsupportedType(\"tp:U\"))");
        await Assert.That(make).Contains("static caller<U>(): Prop<U> {");
        await Assert.That(make).Contains("return Make.outer<U>();");
        await Assert.That(make).Contains("Make.caller<number>().value");

        await Assert
            .That(ClosedMethodMessages(diagnostics))
            .IsEquivalentTo([CannotTake("Make.Outer")]);

        await AssertTypeChecks(files);
    }

    [Test]
    public async Task CallersThroughChainsGroupsAndLambdas_TakeNoHiddenParameter()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            "using System;\n"
                + Package
                + """
                public static class Make
                {
                    internal static Prop<U> Inner<U>()
                        where U : struct => default;

                    public static Prop<U> Outer<U>()
                        where U : struct => Inner<U>();

                    internal static Prop<U> Caller1<U>()
                        where U : struct => Outer<U>();

                    internal static Prop<U> Caller2<U>()
                        where U : struct => Caller1<U>();

                    public static Prop<U> Seeded<U>(U seed)
                        where U : struct => Inner<U>();

                    internal static Func<U, Prop<U>> Group<U>()
                        where U : struct
                    {
                        Func<U, Prop<U>> group = Seeded;

                        return group;
                    }

                    internal static Prop<U> Nested<U>()
                        where U : struct
                    {
                        Prop<U> Local() => Outer<U>();

                        Func<Prop<U>> lambda = () => Local();

                        return lambda();
                    }
                }
                """
        );

        var make = files["make.ts"];

        await Assert.That(make).Contains("static caller1<U>(): Prop<U> {");
        await Assert.That(make).Contains("static caller2<U>(): Prop<U> {");
        await Assert.That(make).Contains("static group<U>(): (arg: U) => Prop<U> {");
        await Assert.That(make).Contains("static nested<U>(): Prop<U> {");

        await Assert
            .That(ClosedMethodMessages(diagnostics))
            .IsEquivalentTo([CannotTake("Make.Outer"), CannotTake("Make.Seeded")]);

        await AssertTypeChecks(files);
    }

    [Test]
    public async Task CallersWithARuntimeQuestionOrAnOpenZeroValue_KeepTheHiddenParameter()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Package
                + """
                public static class Make
                {
                    internal static Prop<U> Inner<U>()
                        where U : struct => default;

                    public static Prop<U> Outer<U>()
                        where U : struct => Inner<U>();

                    internal static string Asks<U>(object o)
                        where U : struct
                    {
                        Outer<U>();

                        return o is U ? "yes" : "no";
                    }

                    internal static Prop<U> Defaults<U>()
                        where U : struct
                    {
                        Outer<U>();

                        return default;
                    }

                    internal static Prop<U> CallsOpen<U>()
                        where U : struct
                    {
                        Outer<U>();

                        return Inner<U>();
                    }

                    internal static Prop<U> Forwards<U>()
                        where U : struct => CallsOpen<U>();

                    internal static int Mixed<A, B>()
                        where A : struct
                        where B : struct
                    {
                        Outer<A>();
                        Inner<B>();

                        return 0;
                    }

                    public static string Run() =>
                        $"{Asks<int>(1)}|{Defaults<int>().Value}|{Forwards<int>().Value}";
                }
                """
        );

        var make = files["make.ts"];

        await Assert.That(make).Contains("static asks<U>(o: Object, U$type: RuntimeType<U>)");
        await Assert.That(make).Contains("static defaults<U>(U$type: RuntimeType<U>): Prop<U> {");
        await Assert.That(make).Contains("static callsOpen<U>(U$type: RuntimeType<U>): Prop<U> {");
        await Assert.That(make).Contains("static forwards<U>(U$type: RuntimeType<U>): Prop<U> {");
        await Assert.That(make).Contains("Make.forwards<number>(Int32Type)");
        await Assert.That(make).Contains("static mixed<A, B>(B$type: RuntimeType<B>): number {");

        await Assert
            .That(ClosedMethodMessages(diagnostics))
            .IsEquivalentTo([CannotTake("Make.Outer")]);

        await AssertTypeChecks(files);

        var driver = """
            import { Make } from './make.ts';

            console.log(Make.run());
            """;

        await Assert.That(await Support.BunTestRunner.Run(files, driver)).IsEqualTo("yes|0|0");
    }

    /// <summary>
    /// A call through an interface or a virtual member whose group holds an exported
    /// member is closed as a direct call to an exported method is.
    /// </summary>
    [Test]
    public async Task CallersOfAClosedInterfaceOrVirtualGroup_TakeNoHiddenParameter()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Package
                + """
                public interface IZero
                {
                    Prop<U> Zero<U>()
                        where U : struct;
                }

                public class Base
                {
                    public virtual Prop<U> Make<U>()
                        where U : struct => Zeros.Inner<U>();
                }

                [Transpile]
                internal sealed class Implementation : IZero
                {
                    public Prop<U> Zero<U>()
                        where U : struct => Zeros.Inner<U>();
                }

                [Transpile]
                internal sealed class Derived : Base
                {
                    public override Prop<U> Make<U>()
                        where U : struct => Zeros.Inner<U>();
                }

                public static class Zeros
                {
                    internal static Prop<U> Inner<U>()
                        where U : struct => default;

                    internal static Prop<U> ThroughInterface<U>(IZero source)
                        where U : struct => source.Zero<U>();

                    internal static Prop<U> ThroughBase<U>(Base source)
                        where U : struct => source.Make<U>();

                    internal static Prop<U> ThroughOverride<U>(Derived source)
                        where U : struct => source.Make<U>();
                }
                """
        );

        var zeros = files["zeros.ts"];

        await Assert.That(zeros).Contains("static throughInterface<U>(source: IZero): Prop<U> {");

        await Assert.That(zeros).Contains("static throughBase<U>(source: Base): Prop<U> {");
        await Assert.That(zeros).Contains("static throughOverride<U>(source: Derived): Prop<U> {");

        await Assert.That(Errors(diagnostics)).IsEmpty();

        await AssertTypeChecks(files);
    }

    /// <summary>
    /// An unreifiable method, here a <c>[Queryable]</c> one, passes nothing on either.
    /// No package is declared, so no export closes the method.
    /// </summary>
    [Test]
    public async Task CallerOfAnUnreifiableMethod_TakesNoHiddenParameter()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System;

            [assembly: TranspileAssembly]

            public struct Prop<T>
            {
                private T _value;

                public T Value => _value;
            }

            public static class Make
            {
                internal static Prop<U> Inner<U>()
                    where U : struct => default;

                public static Prop<U> Query<U>([Queryable] Func<int, bool> predicate)
                    where U : struct => Inner<U>();

                public static Prop<U> Caller<U>()
                    where U : struct => Query<U>(x => x > 0);
            }
            """
        );

        await Assert.That(files["make.ts"]).Contains("static caller<U>(): Prop<U> {");

        await Assert.That(Errors(diagnostics)).IsEmpty();
    }

    /// <summary>
    /// A zero value reached through a closed method does not reify the generic class
    /// the caller belongs to.
    /// </summary>
    [Test]
    public async Task GenericClassCallingAClosedMethod_TakesNoTypeArgumentSlot()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Package
                + """
                public static class Make
                {
                    internal static Prop<U> Inner<U>()
                        where U : struct => default;

                    public static Prop<U> Outer<U>()
                        where U : struct => Inner<U>();
                }

                [Transpile]
                internal sealed class Holder<T>
                    where T : struct
                {
                    public Prop<T> Get() => Make.Outer<T>();
                }
                """
        );

        var holder = files["holder.ts"];

        await Assert.That(holder).Contains("get(): Prop<T> {");
        await Assert.That(holder).Contains("return Make.outer<T>();");
        await Assert.That(holder).DoesNotContain("$typeArgs");
        await Assert.That(Errors(diagnostics)).IsEmpty();

        await AssertTypeChecks(files);
    }

    /// <summary>
    /// A self-typed static (FR-113) that only constructs its self type stays self-typed
    /// when it also calls a closed method with it: the call takes no descriptor to
    /// forward.
    /// </summary>
    [Test]
    public async Task SelfTypedStaticCallingAClosedMethod_StaysSelfTyped()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Package
                + """
                public static class Make
                {
                    internal static Prop<U> Inner<U>() => default;

                    public static Prop<U> Outer<U>() => Inner<U>();
                }

                public class Node<TSelf>
                    where TSelf : Node<TSelf>, new()
                {
                    public static TSelf Create()
                    {
                        Make.Outer<TSelf>();

                        return new TSelf();
                    }
                }
                """
        );

        await Assert.That(Errors(diagnostics)).IsEmpty();

        await Assert.That(files["node.ts"]).Contains("Make.outer<TSelf>();");

        await AssertTypeChecks(files);
    }

    /// <summary>
    /// A closed method's zero value over another type parameter of the class does not
    /// add it to a self-typed static, which needs the self parameter alone.
    /// </summary>
    [Test]
    public async Task SelfTypedStaticCallingAClosedStaticOfItsClass_StaysSelfTyped()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Package
                + """
                public class Node<TSelf, U>
                    where TSelf : Node<TSelf, U>, new()
                {
                    private static Prop<U> Helper() => default;

                    public static Prop<U> Other() => Helper();

                    public static TSelf Create()
                    {
                        Other();

                        return new TSelf();
                    }
                }
                """
        );

        await Assert.That(Errors(diagnostics)).IsEmpty();
        await Assert.That(files["node.ts"]).Contains("static create<TSelf");
        await Assert.That(files["node.ts"]).Contains("return new this()");

        await AssertTypeChecks(files);
    }

    /// <summary>
    /// Neither a closed instance method nor a derived class chain carries the zero
    /// value on to a type-argument slot.
    /// </summary>
    [Test]
    public async Task ClassesReachingAClosedMethod_TakeNoTypeArgumentSlotThroughInstancesOrBases()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Package
                + """
                public class Source
                {
                    internal static Prop<U> Inner<U>() => default;

                    public Prop<U> Get<U>() => Inner<U>();
                }

                [Transpile]
                internal sealed class Box<T>
                {
                    private readonly Source _source = new();

                    public Prop<T> Read() => _source.Get<T>();
                }

                [Transpile]
                internal class Holder<T>
                {
                    private readonly Source _source = new();

                    public Prop<T> Read() => _source.Get<T>();
                }

                [Transpile]
                internal sealed class Derived<V> : Holder<V>;

                public static class Uses
                {
                    public static int Run() => new Derived<int>().Read().Value;
                }
                """
        );

        await Assert.That(files["box.ts"]).DoesNotContain("$typeArgs");
        await Assert.That(files["box.ts"]).Contains("read(): Prop<T> {");
        await Assert.That(files["holder.ts"]).DoesNotContain("$typeArgs");
        await Assert.That(files["derived.ts"]).DoesNotContain("$typeArgs");
        await Assert.That(files["uses.ts"]).Contains("new Derived<number>()");
        await Assert.That(Errors(diagnostics)).IsEmpty();

        await AssertTypeChecks(files);
    }

    private static string CannotTake(string method) =>
        $"'{method}' {ClosedMethodFragment}, so the zero values it "
        + "reaches leave the fields typed by those arguments null.";

    private static IEnumerable<string> ClosedMethodMessages(
        IReadOnlyList<MetanoDiagnostic> diagnostics
    ) =>
        diagnostics.Select(d => d.Message).Where(message => message.Contains(ClosedMethodFragment));

    private static IEnumerable<MetanoDiagnostic> Errors(
        IReadOnlyList<MetanoDiagnostic> diagnostics
    ) => diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error);

    private static async Task AssertTypeChecks(IReadOnlyDictionary<string, string> files)
    {
        var (exitCode, output) = await Support.StrictTypeCheck.Run(
            new Dictionary<string, string>(),
            files
        );

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }
}
