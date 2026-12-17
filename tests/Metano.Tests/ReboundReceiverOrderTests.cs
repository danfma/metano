using System.Text.RegularExpressions;

namespace Metano.Tests;

/// <summary>
/// A call whose named arguments are bound ahead of it (spec 013 FR-017,
/// NFR-004) still reads its receiver, or delegate callee, before them when one
/// of those arguments can assign the variable it is read from (#598). The
/// expected values are the ones the same program prints on .NET.
/// </summary>
public class ReboundReceiverOrderTests
{
    private const string Source = """
        [Transpile, EmitInFile("probes")]
        public class Clock
        {
            public int P => 1;
        }

        [Transpile, EmitInFile("probes")]
        public interface IKeyed
        {
            int Key { get; }

            int Single(int f, int d);
        }

        [Transpile, EmitInFile("probes")]
        public class Engine : IKeyed
        {
            public int Id;

            public Engine(int id) => Id = id;

            public int Key => Id;

            public int Apply(int f, int d) => Id * 100 + f * 10 + d;

            public int Apply(string mode) => mode.Length;

            public int Single(int f, int d) => Id * 100 + f * 10 + d;
        }

        [Transpile, EmitInFile("probes")]
        public struct Gauge : IKeyed
        {
            public int Id;

            public Gauge(int id) => Id = id;

            public int Key => Id;

            public int Single(int f, int d) => Id * 100 + f * 10 + d;
        }

        [Transpile, EmitInFile("probes")]
        public class Holder
        {
            public Engine? Engine { get; set; }
        }

        [Transpile, EmitInFile("probes")]
        public class PrimaryReceiver(Engine target, Engine other)
        {
            private static System.Func<int>? swap;

            private readonly int installed = Install(() =>
            {
                target = other;

                return 1;
            });

            public readonly int Result = target.Single(d: swap!(), f: new Clock().P);

            private static int Install(System.Func<int> assignment)
            {
                swap = assignment;

                return 0;
            }
        }

        [Transpile, EmitInFile("probes")]
        public static class EngineExtensions
        {
            public static int Extended(this Engine engine, int f, int d) => engine.Single(f, d);

            public static int Read(this Gauge gauge, int f, int d) => gauge.Single(f, d);
        }

        [Transpile, EmitInFile("probes")]
        public static class Calls
        {
            public static int Overloaded()
            {
                var clock = new Clock();
                var target = new Engine(0);
                var other = new Engine(21);

                return target.Apply(d: (target = other).Id, f: clock.P);
            }

            public static int Single()
            {
                var clock = new Clock();
                var target = new Engine(0);
                var other = new Engine(21);

                return target.Single(d: (target = other).Id, f: clock.P);
            }

            public static int Parameter(Engine target, Engine other) =>
                target.Single(d: (target = other).Id, f: new Clock().P);

            public static int Delegate()
            {
                var clock = new Clock();
                System.Func<int, int, int> run = (a, b) => 100 + a * 10 + b;
                System.Func<int, int, int> other = (a, b) => 200 + a * 10 + b;

                return run(arg2: (run = other)(0, 0), arg1: clock.P);
            }

            public static int? Conditional()
            {
                var clock = new Clock();
                Engine? target = new Engine(0);
                var other = new Engine(21);

                return target?.Apply(d: (target = other).Id, f: clock.P);
            }

            public static int? ConditionalSingle()
            {
                var clock = new Clock();
                Engine? target = new Engine(0);
                var other = new Engine(21);

                return target?.Single(d: (target = other).Id, f: clock.P);
            }

            public static int? ConditionalMember()
            {
                var clock = new Clock();
                var holder = new Holder { Engine = new Engine(0) };

                return holder.Engine?.Single(d: (holder.Engine = new Engine(21)).Id, f: clock.P);
            }

            public static int ConditionalStatement()
            {
                var clock = new Clock();
                var seen = new System.Collections.Generic.List<int>();
                var target = new System.Collections.Generic.List<int>();
                var other = new System.Collections.Generic.List<int>();

                target?.Insert(item: (target = other).Count + 7, index: clock.P - 1);

                return target!.Count * 10 + seen.Count;
            }

            public static int Closure()
            {
                var clock = new Clock();
                var target = new Engine(0);
                var other = new Engine(21);
                System.Func<int> swap = () =>
                {
                    target = other;

                    return 1;
                };

                return target.Single(d: swap(), f: clock.P);
            }

            public static int LocalFunction()
            {
                var clock = new Clock();
                var target = new Engine(0);
                var other = new Engine(21);

                return target.Single(d: Swap(), f: clock.P);

                int Swap()
                {
                    target = other;

                    return 1;
                }
            }

            public static int OutArgument()
            {
                var clock = new Clock();
                var target = new Engine(0);

                return target.Single(d: Replace(out target), f: clock.P);
            }

            public static int Replace(out Engine target)
            {
                target = new Engine(21);

                return 1;
            }

            public static int Nested()
            {
                var clock = new Clock();
                var target = new Engine(0);
                var other = new Engine(21);

                return target.Single(d: target.Single(d: (target = other).Id, f: clock.P), f: clock.P);
            }

            public static int InsideACall()
            {
                var clock = new Clock();
                var target = new Engine(0);
                var other = new Engine(21);

                return target.Single(d: KeyOf(target = other), f: clock.P);
            }

            public static int KeyOf(Engine engine) => engine.Id;

            public static int Library()
            {
                var clock = new Clock();
                var target = new System.Collections.Generic.List<int> { 1 };
                var first = target;
                var other = new System.Collections.Generic.List<int> { 1, 2, 3 };

                target.Insert(item: (target = other).Count, index: clock.P - 1);

                return first.Count * 100 + other.Count;
            }

            public static int OutVariable()
            {
                var clock = new Clock();
                var target = new Engine(0);

                return target.Single(d: Swap(out var zero) + zero, f: clock.P);

                int Swap(out int value)
                {
                    target = new Engine(21);
                    value = 0;

                    return 1;
                }
            }

            public static int DelegateOutVariable()
            {
                var clock = new Clock();
                System.Func<int, int, int> run = (a, b) => 100 + a * 10 + b;

                return run(arg2: Swap(out var zero) + zero, arg1: clock.P);

                int Swap(out int value)
                {
                    run = (a, b) => 200 + a * 10 + b;
                    value = 0;

                    return 200;
                }
            }

            public static int Extension()
            {
                var clock = new Clock();
                var target = new Engine(0);
                var other = new Engine(21);

                return target.Extended(d: (target = other).Id, f: clock.P);
            }

            public static int? ConditionalExtension()
            {
                var clock = new Clock();
                Engine? target = new Engine(0);
                var other = new Engine(21);

                return target?.Extended(d: (target = other).Id, f: clock.P);
            }

            public static int? NullableValue()
            {
                var clock = new Clock();
                Gauge? target = new Gauge(0);
                Gauge? other = new Gauge(21);

                return target?.Single(d: (target = other)!.Value.Id, f: clock.P);
            }

            public static int Lambda()
            {
                System.Func<Engine, Engine, int> run = (target, other) =>
                    target.Single(d: (target = other).Id, f: new Clock().P);

                return run(new Engine(0), new Engine(21));
            }

            public static int Primary() =>
                new PrimaryReceiver(new Engine(0), new Engine(21)).Result;

            public static int? ConditionalPositional()
            {
                Engine? target = new Engine(0);
                var other = new Engine(21);

                return target?.Extended((target = other).Id, 1);
            }

            public static int ValuePositional()
            {
                var target = new Gauge(0);
                var other = new Gauge(21);

                return target.Single((target = other).Id, 1);
            }

            public static int ValueOut()
            {
                var target = new Gauge(0);

                return target.Single(ReplaceGauge(out target), 1);
            }

            public static int ReplaceGauge(out Gauge target)
            {
                target = new Gauge(21);

                return 1;
            }

            public static int ValueClosure()
            {
                var target = new Gauge(0);
                System.Func<int> swap = () =>
                {
                    target = new Gauge(21);

                    return 1;
                };

                return target.Single(swap(), 1);
            }

            public static int ValueExtension()
            {
                var clock = new Clock();
                var target = new Gauge(0);
                var other = new Gauge(21);

                return target.Read(d: (target = other).Id, f: clock.P);
            }

            public static int ValueExtensionPositional()
            {
                var target = new Gauge(0);
                var other = new Gauge(21);

                return target.Read((target = other).Id, 1);
            }

            public static int ValueCast()
            {
                var target = new Gauge(0);
                var other = new Gauge(21);

                return ((Gauge)target).Single((target = other).Id, 1);
            }

            public static int BoxedValue()
            {
                var target = new Gauge(0);
                var other = new Gauge(21);

                return ((IKeyed)target).Single((target = other).Id, 1);
            }

            public static int NumericCast()
            {
                var number = 1;

                return ((long)number).CompareTo(number = 5);
            }

            public static int Generic() => GenericCall(new Engine(0), new Engine(21));

            public static int GenericCall<T>(T target, T other)
                where T : IKeyed => target.Single(d: (target = other).Key, f: new Clock().P);

            public static int Value()
            {
                var clock = new Clock();
                var target = new Gauge(0);
                var other = new Gauge(21);

                return target.Single(d: (target = other).Id, f: clock.P);
            }

            public static int GenericValue() => GenericValueCall(new Gauge(0), new Gauge(21));

            public static int GenericValueCall<T>(T target, T other)
                where T : struct, IKeyed => target.Single(d: (target = other).Key, f: new Clock().P);

            public static int Untouched()
            {
                var clock = new Clock();
                var target = new Engine(3);

                return target.Single(d: clock.P, f: clock.P);
            }
        }
        """;

    [Test]
    [Arguments("overloaded()", "31")]
    [Arguments("single()", "31")]
    [Arguments("parameter(new Engine(0), new Engine(21))", "31")]
    [Arguments("delegate()", "310")]
    [Arguments("conditional()", "31")]
    [Arguments("conditionalSingle()", "31")]
    [Arguments("conditionalMember()", "31")]
    [Arguments("conditionalStatement()", "0")] // the list read before is left, not the new one
    [Arguments("closure()", "11")]
    [Arguments("localFunction()", "11")]
    [Arguments("outArgument()", "11")]
    [Arguments("nested()", "41")] // both calls on the old target
    [Arguments("insideACall()", "31")]
    [Arguments("library()", "203")] // the insert reaches the first list
    [Arguments("generic()", "31")]
    [Arguments("value()", "2131")] // a struct is passed by reference: Id 21
    [Arguments("genericValue()", "2131")] // so is a `where T : struct`
    [Arguments("untouched()", "311")]
    [Arguments("outVariable()", "11")]
    [Arguments("delegateOutVariable()", "310")]
    [Arguments("extension()", "31")]
    [Arguments("conditionalExtension()", "31")]
    [Arguments("nullableValue()", "31")]
    [Arguments("lambda()", "31")]
    [Arguments("primary()", "11")]
    [Arguments("valueCast()", "211")] // a cast value is a copy
    [Arguments("boxedValue()", "211")]
    [Arguments("numericCast()", "-1")]
    [Arguments("conditionalPositional()", "211")]
    [Arguments("valuePositional()", "2311")] // by reference in a positional call too
    [Arguments("valueOut()", "2111")]
    [Arguments("valueClosure()", "2111")]
    [Arguments("valueExtension()", "31")] // an extension receiver is copied
    [Arguments("valueExtensionPositional()", "211")]
    public async Task ReboundReceiver_ReturnsTheCSharpValue(string call, string expected)
    {
        var probes = TranspileHelper.Transpile(Source)["probes.ts"];

        var driver = $$"""
            import { Calls, Engine } from "./probes.ts";

            console.log(String(Calls.{{call}}));
            """;

        await Assert.That(await Support.BunTestRunner.Run(probes, driver)).IsEqualTo(expected);
    }

    // These calls read the receiver after the arguments, as C# does: a value
    // passed by reference, or a variable nothing assigns. It never binds as
    // $recv.
    [Test]
    [Arguments("value", "target.single($arg0, $arg1)")]
    [Arguments("valuePositional", "target.single($arg0, $arg1)")]
    [Arguments("genericValueCall", "target.single($arg0, $arg1)")]
    [Arguments("untouched", "target.single($arg0, $arg1)")]
    public async Task ReceiverReadAfterTheArguments_NeverBindsAsRecv(string method, string call)
    {
        var probes = TranspileHelper.Transpile(Source)["probes.ts"];
        var body = MethodBody(probes, method);

        await Assert.That(body).Contains(call);
        await Assert.That(body).DoesNotContain("$recv");
        await Assert.That(body).DoesNotContain("$receiver");
    }

    [Test]
    public async Task Output_TypeChecksUnderStrict()
    {
        var files = TranspileHelper.Transpile(Source);

        var (exitCode, output) = await Support.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    // Dart reads these receivers at another point than C# and says so.
    [Test]
    [Arguments("Gauge t = new(), o = new(); return t.Single((t = o).Id, 1);", 1)]
    [Arguments("Engine t = new(), o = new(); return t.Single((t = o).Id, 1);", 0)]
    [Arguments(
        "Func<int, int, int> t = (f, d) => f, o = t; return t(arg2: (t = o)(0, 0), arg1: Next());",
        1
    )]
    [Arguments("Func<int, int, int> t = (f, d) => f; return t(arg2: Next(), arg1: Next());", 0)]
    public async Task Dart_ReportsAReceiverItReadsAtAnotherPoint(string body, int reports)
    {
        var (_, diagnostics) = DartTranspileHelper.Transpile(
            $$"""
            [Transpile]
            public struct Gauge
            {
                public int Id;

                public int Single(int f, int d) => f + d;
            }

            [Transpile]
            public class Engine
            {
                public int Id;

                public int Single(int f, int d) => f + d;
            }

            [Transpile]
            public class Calls
            {
                public static int Next() => 1;

                public int Run()
                {
                    {{body}}
                }
            }
            """
        );

        var lost = diagnostics.Where(diagnostic =>
            diagnostic.Message.Contains("at another point than C# does")
        );

        await Assert.That(lost.Count()).IsEqualTo(reports);
    }

    private static string MethodBody(string module, string method)
    {
        var declaration = Regex.Match(module, $@"(?m)^  static {method}\b");

        if (!declaration.Success)
            throw new InvalidOperationException($"No static method '{method}' in the module.");

        var next = module.IndexOf("\n  static ", declaration.Index + 1, StringComparison.Ordinal);

        return next < 0 ? module[declaration.Index..] : module[declaration.Index..next];
    }
}
