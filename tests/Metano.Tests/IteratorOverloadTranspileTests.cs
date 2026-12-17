using Metano.Tests.Support;

namespace Metano.Tests;

/// <summary>
/// Iterator methods keep the TypeScript generator marker on every emitted
/// function that holds their body (#808). Each program type-checks under
/// <c>tsgo --strict</c> and runs under Bun.
/// </summary>
public class IteratorOverloadTranspileTests
{
    [Test]
    public async Task StaticOverloads_EmitGeneratorFastPaths()
    {
        var files = Transpile(
            """
            public static class Iter
            {
                public static IEnumerable<int> Map(Func<int, int> f, int n)
                {
                    for (var i = 0; i < n; i++)
                        yield return f(i);
                }

                public static IEnumerable<string> Map(Func<int, string> f, int n)
                {
                    for (var i = 0; i < n; i++)
                        yield return f(i);
                }
            }

            public static class Demo
            {
                public static string Run() =>
                    string.Join(",", Iter.Map((int i) => i * 2, 3))
                    + "|"
                    + string.Join(",", Iter.Map((int i) => "s" + i, 2));
            }
            """
        );

        await Assert.That(files["iter.ts"]).Contains("static *mapFuncOfInt32Int32Int32(");
        await Assert.That(files["iter.ts"]).Contains("static *mapFuncOfInt32StringInt32(");

        await AssertRuns(
            files,
            """
            import { Demo } from "./demo.ts";
            import { Iter } from "./iter.ts";

            console.log(Demo.run());
            console.log([...Iter.map((i: number) => i + 1, 2)].join());
            """,
            "0,2,4|s0,s1\n1,2"
        );
    }

    [Test]
    public async Task InstanceOverloads_EmitGeneratorFastPaths()
    {
        var files = Transpile(
            """
            public class Walker
            {
                public IEnumerable<int> Walk(int n) { yield return n; }

                public IEnumerable<string> Walk(string s) { yield return s; }
            }

            public static class Demo
            {
                public static string Run() =>
                    string.Join(",", new Walker().Walk(1))
                    + string.Join(",", new Walker().Walk("a"));
            }
            """
        );

        await Assert.That(files["walker.ts"]).Contains("*walkN(n: number)");
        await Assert.That(files["walker.ts"]).Contains("*walkS(s: string)");

        await AssertRuns(
            files,
            """
            import { Demo } from "./demo.ts";
            import { Walker } from "./walker.ts";

            console.log(Demo.run());
            console.log([...new Walker().walk("w"), ...new Walker().walk(2)].join());
            """,
            "1a\nw,2"
        );
    }

    [Test]
    public async Task YieldBreakOverload_IsTranspiledBesideAVoidOne()
    {
        var files = Transpile(
            """
            public class Taker
            {
                public int Total;

                public IEnumerable<int> Take(int n)
                {
                    if (n < 0)
                        yield break;

                    yield return n;
                }

                public void Take(string s) { Total += s.Length; }
            }

            public static class Demo
            {
                public static string Run()
                {
                    var taker = new Taker();
                    taker.Take("abc");

                    return string.Join(",", taker.Take(2))
                        + ";" + string.Join(",", taker.Take(-1))
                        + ";" + taker.Total;
                }
            }
            """
        );

        await Assert.That(files["taker.ts"]).Contains("*takeN(n: number)");
        await Assert.That(files["taker.ts"]).DoesNotContain("*takeS(");

        await AssertRuns(
            files,
            """
            import { Demo } from "./demo.ts";

            console.log(Demo.run());
            """,
            "2;;3"
        );
    }

    [Test]
    public async Task StaticAndInstanceOverloads_KeepTheGeneratorMarker()
    {
        var files = Transpile(
            """
            public class Getter
            {
                public IEnumerable<int> Get(int n) { yield return n; }

                public static IEnumerable<string> Get(string s) { yield return s; }
            }

            public static class Demo
            {
                public static string Run() =>
                    string.Join(",", new Getter().Get(3)) + string.Join(",", Getter.Get("g"));
            }
            """
        );

        await AssertRuns(
            files,
            """
            import { Demo } from "./demo.ts";
            import { Getter } from "./getter.ts";

            console.log(Demo.run());
            console.log([...new Getter().get(8), ...Getter.get("z")].join());
            """,
            "3g\n8,z"
        );
    }

    [Test]
    public async Task ParamsAndDefaultedOverloads_KeepTheGeneratorMarker()
    {
        var files = Transpile(
            """
            public class Source
            {
                public IEnumerable<int> All(params int[] values)
                {
                    foreach (var value in values)
                        yield return value;
                }

                public IEnumerable<int> All(string label, int count = 2)
                {
                    yield return label.Length * count;
                }
            }

            public static class Demo
            {
                public static string Run() =>
                    string.Join(",", new Source().All(4, 5))
                    + ";" + string.Join(",", new Source().All("ab"));
            }
            """
        );

        await AssertRuns(
            files,
            """
            import { Demo } from "./demo.ts";
            import { Source } from "./source.ts";

            console.log(Demo.run());
            console.log([...new Source().all(1, 2), ...new Source().all("abc", 3)].join());
            """,
            "4,5;4\n1,2,9"
        );
    }

    [Test]
    public async Task OverriddenOverloads_KeepTheGeneratorMarker()
    {
        var files = Transpile(
            """
            public abstract class Shape
            {
                public abstract IEnumerable<int> Sides(int n);

                public virtual IEnumerable<int> Sides(string s) { yield return s.Length; }
            }

            public class Square : Shape
            {
                public override IEnumerable<int> Sides(int n) { yield return 4 * n; }

                public override IEnumerable<int> Sides(string s)
                {
                    foreach (var side in base.Sides(s))
                        yield return side * 10;
                }
            }

            public static class Demo
            {
                public static string Run()
                {
                    Shape shape = new Square();

                    return string.Join(",", shape.Sides(2))
                        + ";" + string.Join(",", shape.Sides("xy"));
                }
            }
            """
        );

        await Assert.That(files["square.ts"]).Contains("override *sidesS(s: string)");

        await AssertRuns(
            files,
            """
            import { Demo } from "./demo.ts";
            import { Square } from "./square.ts";

            console.log(Demo.run());
            console.log([...new Square().sides(3), ...new Square().sides("q")].join());
            """,
            "8;20\n12,10"
        );
    }

    [Test]
    public async Task ModuleFunctionOverloads_KeepTheGeneratorMarker()
    {
        var files = Transpile(
            """
            [NoContainer]
            public static class Spans
            {
                public static IEnumerable<int> Span(int n)
                {
                    if (n < 0)
                        yield break;

                    yield return n;
                }

                public static IEnumerable<string> Span(string s) { yield return s; }
            }

            public static class Demo
            {
                public static string Run() =>
                    string.Join(",", Spans.Span(1))
                    + ";" + string.Join(",", Spans.Span(-1))
                    + ";" + string.Join(",", Spans.Span("s"));
            }
            """
        );

        await Assert.That(files["spans.ts"]).Contains("export function* spanN(");
        await Assert.That(files["spans.ts"]).Contains("export function* spanS(");

        await AssertRuns(
            files,
            """
            import { Demo } from "./demo.ts";
            import { span } from "./spans.ts";

            console.log(Demo.run());
            console.log([...span(5), ...span("x")].join());
            """,
            "1;;s\n5,x"
        );
    }

    [Test]
    public async Task ExtensionMethodOverloads_KeepTheGeneratorMarker()
    {
        var files = Transpile(
            """
            public static class Repeats
            {
                public static IEnumerable<int> Repeat(this int n) { yield return n; yield return n; }

                public static IEnumerable<string> Repeat(this string s) { yield return s; }
            }

            public static class Demo
            {
                public static string Run() =>
                    string.Join(",", 2.Repeat()) + ";" + string.Join(",", "r".Repeat());
            }
            """
        );

        await Assert.That(files["repeats.ts"]).Contains("export function* repeatN(");
        await Assert.That(files["repeats.ts"]).Contains("export function* repeatS(");

        await AssertRuns(
            files,
            """
            import { Demo } from "./demo.ts";
            import { repeat } from "./repeats.ts";

            console.log(Demo.run());
            console.log([...repeat(3), ...repeat("y")].join());
            """,
            "2,2;r\n3,3,y"
        );
    }

    [Test]
    public async Task BrandedStaticIterators_KeepTheGeneratorMarker()
    {
        var files = Transpile(
            """
            [Branded]
            public readonly record struct Count(int Value)
            {
                public static IEnumerable<int> Upto(int n)
                {
                    for (var i = 0; i < n; i++)
                        yield return i;
                }

                public static IEnumerable<int> Range(int n) { yield return n; }

                public static IEnumerable<string> Range(string s) { yield return s; }
            }

            public static class Demo
            {
                public static string Run() =>
                    string.Join(",", Count.Upto(3))
                    + ";" + string.Join(",", Count.Range(4))
                    + ";" + string.Join(",", Count.Range("c"));
            }
            """
        );

        await Assert.That(files["count.ts"]).Contains("function* Count$upto(");
        await Assert.That(files["count.ts"]).Contains("function* Count$rangeN(");

        await AssertRuns(
            files,
            """
            import { Count } from "./count.ts";
            import { Demo } from "./demo.ts";

            console.log(Demo.run());
            console.log([...Count.range(1), ...Count.range("d")].join());
            """,
            "0,1,2;4;c\n1,d"
        );
    }

    [Test]
    public async Task PlainObjectIteratorMethod_KeepsTheGeneratorMarker()
    {
        var files = Transpile(
            """
            [PlainObject]
            public record Parcel(int Size)
            {
                public IEnumerable<int> Items() { yield return Size; }
            }

            public static class Demo
            {
                public static string Run() => string.Join(",", new Parcel(6).Items());
            }
            """
        );

        await Assert.That(files["parcel.ts"]).Contains("export function* items(");

        await AssertRuns(
            files,
            """
            import { Demo } from "./demo.ts";

            console.log(Demo.run());
            """,
            "6"
        );
    }

    [Test]
    public async Task OperatorIterators_KeepTheGeneratorMarker()
    {
        var files = Transpile(
            """
            public class Vec
            {
                public int V = 5;

                public static IEnumerable<int> operator +(Vec a, int b) { yield return a.V + b; }

                public static IEnumerable<int> operator -(Vec a, int b) { yield return a.V - b; }

                public static IEnumerable<string> operator -(Vec a, string b) { yield return b; }
            }

            public static class Demo
            {
                public static string Run()
                {
                    var vec = new Vec();

                    return string.Join(",", vec + 1)
                        + ";" + string.Join(",", vec - 1)
                        + ";" + string.Join(",", vec - "v");
                }
            }
            """
        );

        await Assert.That(files["vec.ts"]).Contains("static *__add(");
        await Assert.That(files["vec.ts"]).Contains("static *__subtractVecInt32(");

        await AssertRuns(
            files,
            """
            import { Demo } from "./demo.ts";
            import { Vec } from "./vec.ts";

            console.log(Demo.run());
            console.log([...new Vec().$add(2), ...new Vec().$subtract("w")].join());
            """,
            "6;4;v\n7,w"
        );
    }

    [Test]
    public async Task ExtensionOperatorIterators_KeepTheGeneratorMarker()
    {
        var files = Transpile(
            """
            public class ExtVec
            {
                public int X = 5;
            }

            public static class ExtVecOps
            {
                extension(ExtVec)
                {
                    [Name("plusCount")]
                    public static IEnumerable<int> operator +(ExtVec a, int b) { yield return a.X + b; }

                    [Name("plusFlag")]
                    public static IEnumerable<string> operator +(ExtVec a, bool b) { yield return b ? "on" : "off"; }

                    public static IEnumerable<int> operator -(ExtVec a) { yield return -a.X; }
                }
            }

            public static class Demo
            {
                public static string Run()
                {
                    var vec = new ExtVec();

                    return string.Join(",", vec + 1)
                        + ";" + string.Join(",", vec + true)
                        + ";" + string.Join(",", -vec);
                }
            }
            """
        );

        await Assert.That(files["ext-vec-ops.ts"]).Contains("export function* __plusCount");
        await Assert.That(files["ext-vec-ops.ts"]).Contains("export function* __plusFlag");
        await Assert.That(files["ext-vec-ops.ts"]).Contains("export function* __negate");

        await AssertRuns(
            files,
            """
            import { Demo } from "./demo.ts";

            console.log(Demo.run());
            """,
            "6;on;-5"
        );
    }

    [Test]
    public async Task ConstructedRootDispatcher_DelegatesToGeneratorMembers()
    {
        var files = Transpile(
            """
            public interface IConv<T>
            {
                IEnumerable<T> Conv(T x);

                IEnumerable<T> Conv(T x, int times);
            }

            public class Converter : IConv<int>, IConv<string>
            {
                private readonly int _bump = 1;

                public virtual IEnumerable<int> Conv(int x)
                {
                    if (x < 0)
                        yield break;

                    yield return x + _bump;
                }

                public IEnumerable<int> Conv(int x, int times = 2)
                {
                    for (var i = 0; i < times; i++)
                        yield return x;
                }

                public IEnumerable<string> Conv(string x) { yield return x; }

                public IEnumerable<string> Conv(string x, int times) => new[] { x };
            }

            public class Louder : Converter
            {
                public override IEnumerable<int> Conv(int x)
                {
                    foreach (var value in base.Conv(x))
                        yield return value * 10;
                }
            }

            public static class Demo
            {
                public static string Run()
                {
                    IConv<int> numbers = new Louder();
                    IConv<string> texts = new Louder();

                    return string.Join(",", numbers.Conv(1))
                        + ";" + string.Join(",", numbers.Conv(-1))
                        + ";" + string.Join(",", numbers.Conv(3, 2))
                        + ";" + string.Join(",", texts.Conv("t"))
                        + ";" + string.Join(",", texts.Conv("u", 1));
                }
            }
            """
        );

        await TranspileHelper.AssertGolden(
            "iterator-constructed-root-dispatcher.ts",
            files["converter.ts"]
        );

        await AssertRuns(
            files,
            """
            import { Converter } from "./converter.ts";
            import { Demo } from "./demo.ts";

            console.log(Demo.run());

            const converter = new Converter();
            console.log([...converter.convX(4), ...converter.convXTimes(9, 3), ...converter.convX("z")].join());
            """,
            "20;;3,3;t;u\n5,9,9,9,z"
        );
    }

    [Test]
    public async Task IteratorGetterChain_DelegatesToOneGeneratorMemberPerClass()
    {
        var files = Transpile(
            """
            public class Box
            {
                public int Seed = 3;

                public virtual IEnumerable<int> Items
                {
                    get
                    {
                        yield return Seed;

                        if (Seed > 0)
                            yield break;

                        yield return 0;
                    }
                }
            }

            public class Doubled : Box
            {
                public override IEnumerable<int> Items
                {
                    get
                    {
                        foreach (var item in base.Items)
                            yield return item * 2;
                    }
                }
            }

            public class Shifted : Doubled
            {
                public override IEnumerable<int> Items
                {
                    get
                    {
                        foreach (var item in base.Items)
                            yield return item + 1;
                    }
                }
            }

            public static class Demo
            {
                public static string Run()
                {
                    Box box = new Shifted();

                    return string.Join(",", box.Items);
                }
            }
            """
        );

        await TranspileHelper.AssertGolden("iterator-getter-override.ts", files["doubled.ts"]);

        await AssertRuns(
            files,
            """
            import { Box } from "./box.ts";
            import { Demo } from "./demo.ts";

            console.log(Demo.run());
            console.log([...new Box().items].join());
            """,
            "7\n3"
        );
    }

    [Test]
    public async Task StaticIteratorGetter_IsReadThroughADerivedClass()
    {
        var files = Transpile(
            """
            public class Counter
            {
                public static IEnumerable<int> Ones { get { yield return 1; } }
            }

            public class Tally : Counter { }

            public static class Demo
            {
                public static string Run() => string.Join(",", Tally.Ones);
            }
            """
        );

        await Assert.That(files["counter.ts"]).Contains("private static *ones$iterator1_0()");

        await AssertRuns(
            files,
            """
            import { Demo } from "./demo.ts";
            import { Tally } from "./tally.ts";

            console.log(Demo.run());
            console.log([...Tally.ones].join());
            """,
            "1\n1"
        );
    }

    [Test]
    public async Task ExtensionIteratorGetter_EmitsAGeneratorFunction()
    {
        var files = Transpile(
            """
            public static class Numbers
            {
                extension(int n)
                {
                    public IEnumerable<int> Copies { get { yield return n; yield return n; } }
                }
            }

            public static class Demo
            {
                public static string Run() => string.Join(",", 7.Copies);
            }
            """
        );

        await Assert.That(files["numbers.ts"]).Contains("export function* copies");

        await AssertRuns(
            files,
            """
            import { Demo } from "./demo.ts";

            console.log(Demo.run());
            """,
            "7,7"
        );
    }

    private static Dictionary<string, string> Transpile(string source) =>
        TranspileHelper.Transpile(
            """
            using System;
            using System.Collections.Generic;
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            """ + source
        );

    private static async Task AssertRuns(
        IReadOnlyDictionary<string, string> files,
        string driver,
        string expected
    )
    {
        var check = await StrictTypeCheck.Run(new Dictionary<string, string>(), files);
        await Assert.That(check.Output).IsEmpty();
        await Assert.That(check.ExitCode).IsEqualTo(0);

        var output = await BunTestRunner.Run(files, driver);
        await Assert.That(output).IsEqualTo(expected);
    }
}
