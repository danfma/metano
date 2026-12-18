using Metano.Compiler.Diagnostics;
using Metano.Tests.Support;

namespace Metano.Tests;

/// <summary>
/// <c>Span&lt;T&gt;</c> and <c>ReadOnlySpan&lt;T&gt;</c> in every type position, and
/// the <c>params</c> spans (spec 011 FR-059, #730). A span is the value it views:
/// a writable span is the array under the runtime <c>Span&lt;T&gt;</c> interface, a
/// read-only one the array under <c>readonly T[]</c>, and a
/// <c>ReadOnlySpan&lt;char&gt;</c> the string. A shape that would make a span a copy
/// (a slice of an array, chars that are not a string viewed as a
/// <c>ReadOnlySpan&lt;char&gt;</c>) reports <c>MS0001</c>.
/// </summary>
public class SpanTypeTests
{
    private const string Host = """
        using System;
        using Metano.Annotations;

        [Transpile]
        public static class Spans
        {
        """;

    [Test]
    [Arguments("Span<int>", "Span<number>")]
    [Arguments("ReadOnlySpan<int>", "readonly number[]")]
    [Arguments("ReadOnlySpan<char>", "string")]
    [Arguments("Span<char>", "Span<string>")]
    [Arguments("ReadOnlySpan<string?>", "readonly (string | null)[]")]
    public async Task SpanType_MapsInEveryPosition(string csharp, string typescript)
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Members(
                $$"""
                    public static {{csharp}} Echo({{csharp}} value)
                    {
                        {{csharp}} local = value;

                        return local;
                    }
                """
            )
        );

        var output = files["spans.ts"];

        await Assert.That(UnsupportedFeatures(diagnostics)).IsEmpty();
        await Assert.That(output).Contains($"static echo(value: {typescript}): {typescript} {{");
    }

    [Test]
    public async Task WritableSpan_ImportsTheRuntimeInterfaceAsAType()
    {
        var files = TranspileHelper.Transpile(
            Members("public static int First(Span<int> xs) => xs[0];")
        );

        await Assert
            .That(files["spans.ts"])
            .Contains("import type { Span } from \"metano-runtime/system/collections\";");
    }

    [Test]
    public async Task ParamsSpan_IsOneParameterTheCallSiteBuilds()
    {
        var files = TranspileHelper.Transpile(
            Members(
                """
                    public static int Sum(params ReadOnlySpan<int> xs)
                    {
                        var s = 0;

                        foreach (var x in xs)
                            s += x;

                        return s;
                    }

                    public static int Fill(params Span<int> xs) => xs.Length;

                    public static string Text(params ReadOnlySpan<char> cs) => cs.ToString();

                    public static object Numbers(int[] array) =>
                        (Sum(1, 2, 3), Sum(array), Sum([4, 5]), Sum(), Fill(array), Fill(6));

                    public static object Texts(char c) => (Text('a', 'b'), Text("cd"), Text(c, 'e'), Text());
                """
            )
        );

        var output = files["spans.ts"];

        await Assert.That(output).Contains("static sum(xs: readonly number[]): number {");
        await Assert.That(output).Contains("static fill(xs: Span<number>): number {");
        await Assert.That(output).Contains("static text(cs: string): string {");

        await Assert
            .That(output)
            .Contains(
                "Spans.sum([1, 2, 3]), Spans.sum(array), Spans.sum([4, 5]), Spans.sum([]), "
                    + "Spans.fill(array), Spans.fill([6])"
            );

        await Assert
            .That(output)
            .Contains(
                "Spans.text(\"ab\"), Spans.text(\"cd\"), Spans.text(`${c}${\"e\"}`), Spans.text(\"\")"
            );
    }

    [Test]
    public async Task ParamsSpan_WithNamedArgumentsBuildsTheValue()
    {
        var files = TranspileHelper.Transpile(
            Members(
                """
                    public static int Sum(int first, params ReadOnlySpan<int> rest) =>
                        first + rest.Length;

                    public static int Calls(int[] xs) => Sum(first: 1, rest: xs) + Sum(rest: [2, 3], first: 1);

                    public static int Expanded() => Sum(first: 1, rest: 5) + Sum(rest: 6, first: 1) + Sum(first: 1, 2, 3) + Sum(first: 1);
                """
            )
        );

        var output = files["spans.ts"];

        await Assert.That(output).Contains("return (Spans.sum(1, xs) + Spans.sum(1, [2, 3])) | 0;");

        await Assert
            .That(output)
            .Contains(
                "return (Spans.sum(1, [5]) + Spans.sum(1, [6]) + Spans.sum(1, [2, 3]) + Spans.sum(1, [])) | 0;"
            );
    }

    /// <summary>
    /// The call shapes whose <c>params</c> elements Roslyn binds through a
    /// parenthesized or <c>unchecked</c> argument, that omit an optional parameter
    /// before the <c>params</c> one, or that name their arguments in a construction,
    /// a base initializer or a <c>: this(...)</c> chain.
    /// </summary>
    [Test]
    public async Task ParamsSpan_BuildsTheValueInEveryCallShape()
    {
        var files = TranspileHelper.Transpile(
            """
            using System;
            using Metano.Annotations;

            [Transpile]
            public class Box
            {
                public int N;

                public Box(string tag, params ReadOnlySpan<int> xs) => N = xs.Length;

                public Box(int a, int b) : this("t", a, b) { }
            }

            [Transpile]
            public class Derived : Box
            {
                public Derived() : base(tag: "d") { }
            }

            [Transpile]
            public static class Calls
            {
                public static int S(int a, params ReadOnlySpan<int> r) => a + r.Length;

                public static int Opt(int a, int b = 10, params ReadOnlySpan<int> r) => a + b + r.Length;

                public static object Run(int a, int b) =>
                    (S((a), b), S(unchecked(a + b)), Opt(1), new Box(tag: "y").N, new Box("z").N);
            }
            """
        );

        await Assert
            .That(files["calls.ts"])
            .Contains(
                "Calls.s(a, [b]), Calls.s((a + b) | 0, []), Calls.opt(1, undefined, []), "
                    + "Box.fromTagXs(\"y\", []).n, Box.fromTagXs(\"z\", []).n"
            );

        await Assert.That(files["box.ts"]).Contains("const __chain0Arg1 = [a, b];");
        await Assert.That(files["derived.ts"]).Contains("super(Box.byBoxTagXs, \"d\", []);");
    }

    /// <summary>
    /// C# views a <c>null</c> string or array as the empty span: a value the
    /// nullable flow state says may be <c>null</c> falls back to it.
    /// </summary>
    [Test]
    public async Task NullViewedValue_IsTheEmptySpan()
    {
        var files = TranspileHelper.Transpile(
            "#nullable enable\n"
                + Members(
                    """
                        public static string Run(bool c, string? s, int k)
                        {
                            ReadOnlySpan<char> r = c ? "x" : null;
                            ReadOnlySpan<char> q = s;
                            ReadOnlySpan<int> w = k switch { 0 => default, _ => new[] { 1 } };

                            return r.ToString() + q.ToString() + w.Length + s.AsSpan().Length;
                        }
                    """
                )
        );

        var output = files["spans.ts"];

        await Assert.That(output).Contains("const r = (c ? \"x\" : null) ?? \"\";");
        await Assert.That(output).Contains("const q = s ?? \"\";");
        await Assert.That(output).Contains("const w = (k === 0 ? null : [1]) ?? [] as number[];");
        await Assert.That(output).Contains("(s ?? \"\").length");
    }

    /// <summary>
    /// A collection initializer calls <c>Add</c> with the value the call site
    /// builds, as a call does.
    /// </summary>
    [Test]
    public async Task ParamsSpanAdd_BuildsTheValueInACollectionInitializer()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Host
                + """
                    public static Bag Make(int[] a) => new() { 1, { 2, 3 }, a };
                }

                [Transpile]
                public class Bag : System.Collections.IEnumerable
                {
                    public int Count { get; private set; }

                    public void Add(params ReadOnlySpan<int> xs) => Count += xs.Length;

                    public System.Collections.IEnumerator GetEnumerator() => throw new NotSupportedException();
                }
                """
        );

        await Assert.That(UnsupportedFeatures(diagnostics)).IsEmpty();
        await Assert.That(files["spans.ts"]).Contains(".add([1])");
        await Assert.That(files["spans.ts"]).Contains(".add([2, 3])");
        await Assert.That(files["spans.ts"]).Contains(".add(a)");
    }

    /// <summary>
    /// A BCL method keeps its <c>params</c> span elements one by one: its
    /// declarative mappings address them by position.
    /// </summary>
    [Test]
    public async Task BclParamsSpan_KeepsTheElements()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Members("public static string Join() => string.Join(\"-\", \"a\", \"b\");")
        );

        await Assert.That(UnsupportedFeatures(diagnostics)).IsEmpty();
        await Assert.That(files["spans.ts"]).Contains("return [\"a\", \"b\"].join(\"-\");");
    }

    /// <summary>
    /// <c>string.Concat</c> over <c>ReadOnlySpan&lt;char&gt;</c> operands joins the
    /// strings they are, and <c>string.Join</c> takes a span of values as the array
    /// it views.
    /// </summary>
    [Test]
    [Arguments("string.Concat(cs, ds)", "[cs, ds].join(\"\")")]
    [Arguments("string.Concat(cs, ds, \"x\")", "[cs, ds, \"x\"].join(\"\")")]
    [Arguments("string.Join(\",\", parts)", "parts.join(\",\")")]
    public async Task StringConcatAndJoin_TakeSpans(string expression, string expected)
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Members(
                "public static string Run(ReadOnlySpan<char> cs, ReadOnlySpan<char> ds, "
                    + $"ReadOnlySpan<string> parts) => {expression};"
            )
        );

        await Assert.That(UnsupportedFeatures(diagnostics)).IsEmpty();
        await Assert.That(files["spans.ts"]).Contains($"return {expected};");
    }

    /// <summary>
    /// A <c>[PlainObject]</c> construction holds the <c>params</c> span as the one
    /// value the call site builds, and an <c>[ObjectArgs]</c> call passes it as one
    /// property, the empty value included.
    /// </summary>
    [Test]
    public async Task ParamsSpan_IsOneValueOfAnObjectShapedCall()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System;
            using Metano.Annotations;

            [Transpile, PlainObject]
            public class Bag
            {
                public Bag(string tag, params ReadOnlySpan<int> xs)
                {
                    Tag = tag;
                    Xs = xs.ToArray();
                }

                public string Tag { get; }

                public int[] Xs { get; }
            }

            [Transpile]
            public static class Opts
            {
                [ObjectArgs]
                public static int Make(string tag, params ReadOnlySpan<int> xs) => xs.Length;
            }

            [Transpile]
            public static class Calls
            {
                public static Bag Full() => new Bag("a", 1, 2);

                public static Bag Bare() => new Bag("b");

                public static int Elements() => Opts.Make("t", 1, 2);

                public static int Omitted() => Opts.Make("u");

                public static int Named() => Opts.Make(tag: "u");

                public static int Null() => Opts.Make("u", null);
            }
            """
        );

        var output = files["calls.ts"];

        await Assert.That(UnsupportedFeatures(diagnostics)).IsEmpty();
        await Assert
            .That(output)
            .Contains(
                """
                  static full(): Bag {
                    return {
                      tag: "a",
                      xs: [1, 2],
                    };
                  }
                """
            );

        await Assert
            .That(output)
            .Contains(
                """
                  static elements(): number {
                    return Opts.make({
                      tag: "t",
                      xs: [1, 2],
                    });
                  }
                """
            );

        await Assert.That(output).Contains("return { tag: \"b\", xs: [] };");

        await Assert
            .That(output)
            .Contains(
                """
                  static named(): number {
                    return Opts.make({ tag: "u", xs: [] });
                  }
                """
            );

        await Assert
            .That(output)
            .Contains(
                """
                  static null(): number {
                    return Opts.make({ tag: "u", xs: [] as number[] });
                  }
                """
            );

        await Assert.That(output).DoesNotContain("}, [])");
    }

    /// <summary>
    /// A call that names its arguments and omits a <c>params</c> span gets the empty
    /// value through an extension helper and a null-conditional delegate invoke too.
    /// </summary>
    [Test]
    public async Task ParamsSpan_OmittedWithNamedArgumentsInHelpersAndDelegates()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System;
            using Metano.Annotations;

            [Transpile]
            public delegate int Summer(int first, params ReadOnlySpan<int> rest);

            [Transpile]
            public static class Ext
            {
                public static int Plus(this int a, int first, params ReadOnlySpan<int> rest) =>
                    a + first + rest.Length;
            }

            [Transpile]
            public static class Calls
            {
                public static object Run(Summer? d) => (3.Plus(first: 1), d?.Invoke(first: 1));
            }
            """
        );

        var output = files["calls.ts"];

        await Assert.That(UnsupportedFeatures(diagnostics)).IsEmpty();
        await Assert.That(output).Contains("plus(3, 1, [])");
        await Assert.That(output).Contains("d?.(1, [])");
    }

    /// <summary>
    /// A <c>MemoryExtensions</c> call on a string lowers as the string member it
    /// mirrors behind <c>?.</c>, and a parenthesized <c>char[]</c> receiver stays an
    /// array, not a char span over chars.
    /// </summary>
    [Test]
    [Arguments(
        "text?.StartsWith(cs, StringComparison.OrdinalIgnoreCase)",
        "text == null ? null : stringStartsWith(text, cs, StringComparison.OrdinalIgnoreCase)"
    )]
    [Arguments(
        "text?.Equals(cs, StringComparison.OrdinalIgnoreCase)",
        "text == null ? null : stringInstanceEquals(text, cs, StringComparison.OrdinalIgnoreCase)"
    )]
    [Arguments("(chars).Contains('a')", "arrayContains(chars, \"a\")")]
    [Arguments("chars?.Contains('a')", "chars == null ? null : arrayContains(chars, \"a\")")]
    public async Task StringAndArrayReceivers_KeepTheirLowering(string expression, string expected)
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Members(
                "public static object? Run(string? text, ReadOnlySpan<char> cs, char[]? chars) => "
                    + $"{expression};"
            )
        );

        await Assert.That(UnsupportedFeatures(diagnostics)).IsEmpty();
        await Assert.That(files["spans.ts"]).Contains($"return {expected};");
    }

    /// <summary>
    /// A conversion operator the toolchain declares builds the span its own body
    /// returns, so a cast through it is not reported as chars that are not a string.
    /// </summary>
    [Test]
    public async Task CastThroughToolchainOperator_IsNotReported()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System;
            using Metano.Annotations;

            [Transpile]
            public readonly struct Name
            {
                public readonly string Value;

                public Name(string value) => Value = value;

                public static explicit operator ReadOnlySpan<char>(Name name) => name.Value;
            }

            [Transpile]
            public static class Calls
            {
                public static int Length(Name name) => ((ReadOnlySpan<char>)name).Length;
            }
            """
        );

        await Assert.That(UnsupportedFeatures(diagnostics)).IsEmpty();
        await Assert.That(files["calls.ts"]).DoesNotContain("CharSpanOverChars");
        await Assert.That(files["calls.ts"]).Contains(".length;");
    }

    /// <summary>
    /// The static form of a <c>MemoryExtensions</c> call reports as before, and its
    /// parenthesized <c>char[]</c> operand is not also reported as a char span over
    /// chars.
    /// </summary>
    [Test]
    public async Task StaticFormOverParenthesizedChars_ReportsOnce()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Members(
                "public static bool Run(char[] chars) => MemoryExtensions.Contains((chars), 'a');"
            )
        );

        var report = UnsupportedFeatures(diagnostics).Single();

        await Assert.That(report.Message).StartsWith("The span method 'MemoryExtensions.Contains'");
    }

    /// <summary>
    /// A nullable <c>char[]</c> viewed as a <c>ReadOnlySpan&lt;char&gt;</c> reports and
    /// throws, with no empty-string fallback around the placeholder.
    /// </summary>
    [Test]
    public async Task NullableCharsAsCharSpan_ReportsWithoutFallback()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            "#nullable enable\n"
                + Members("public static void Run(char[]? cs) { ReadOnlySpan<char> r = cs; }")
        );

        await Assert.That(UnsupportedFeatures(diagnostics).Count()).IsEqualTo(1);

        await Assert
            .That(files["spans.ts"])
            .Contains(
                "const r = throwError(new Error(\"Unsupported expression: CharSpanOverChars\"));"
            );
    }

    [Test]
    [Arguments("xs.Length", "xs.length")]
    [Arguments("xs.IsEmpty", "xs.length === 0")]
    [Arguments("xs.ToArray()", "xs.slice()")]
    [Arguments("xs[1]", "xs[1]!")]
    [Arguments("array.AsSpan().Length", "array.length")]
    [Arguments("new Span<int>(array).Length", "array.length")]
    [Arguments("Span<int>.Empty.Length", "([] as number[]).length")]
    [Arguments("new Span<int>().Length", "([] as number[]).length")]
    [Arguments("default(Span<int>).Length", "([] as number[]).length")]
    public async Task SpanMember_LowersOnTheArray(string expression, string expected)
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Members($"public static object Read(Span<int> xs, int[] array) => {expression};")
        );

        await Assert.That(UnsupportedFeatures(diagnostics)).IsEmpty();
        await Assert.That(files["spans.ts"]).Contains($"return {expected};");
    }

    [Test]
    [Arguments("cs.Length", "cs.length")]
    [Arguments("cs[0]", "cs[0]!")]
    [Arguments("cs.IsEmpty", "cs.length === 0")]
    [Arguments("cs.ToString()", "cs")]
    [Arguments("cs.Slice(1)", "stringSubstring(cs, 1)")]
    [Arguments("cs.Slice(1, 2)", "stringSubstring(cs, 1, 2)")]
    [Arguments("cs[1..^1]", "cs.slice(1, cs.length - 1)")]
    [Arguments("cs.ToArray()", "stringToCharArray(cs)")]
    [Arguments("cs.SequenceEqual(\"ab\")", "(cs === \"ab\")")]
    [Arguments("cs.SequenceEqual(['a', 'b'])", "(cs === \"ab\")")]
    [Arguments("((ReadOnlySpan<char>)null).Length", "\"\".length")]
    [Arguments("cs.StartsWith(\"a\")", "cs.startsWith(\"a\")")]
    [Arguments(
        "cs.StartsWith(\"A\", StringComparison.OrdinalIgnoreCase)",
        "stringStartsWith(cs, \"A\", StringComparison.OrdinalIgnoreCase)"
    )]
    [Arguments(
        "cs.Equals(\"AB\", StringComparison.OrdinalIgnoreCase)",
        "stringInstanceEquals(cs, \"AB\", StringComparison.OrdinalIgnoreCase)"
    )]
    [Arguments("cs.IndexOf('b')", "arrayIndexOf(cs, \"b\")")]
    [Arguments("cs.Trim()", "cs.trim()")]
    [Arguments("cs.Trim('a')", "stringTrim(cs, \"a\")")]
    [Arguments("text.AsSpan()", "text")]
    [Arguments("text.AsSpan(1, 2)", "stringSubstring(text, 1, 2)")]
    [Arguments("new string(cs)", "cs")]
    [Arguments("ReadOnlySpan<char>.Empty", "\"\"")]
    [Arguments("default(ReadOnlySpan<char>)", "\"\"")]
    [Arguments("text.AsSpan(length: 1, start: 2)", "stringSubstring(text, 2, 1)")]
    [Arguments("cs.Slice(length: 1, start: 2)", "stringSubstring(cs, 2, 1)")]
    [Arguments(
        "cs.StartsWith(comparisonType: StringComparison.OrdinalIgnoreCase, value: \"x\")",
        "stringStartsWith(cs, \"x\", StringComparison.OrdinalIgnoreCase)"
    )]
    public async Task CharSpan_LowersAsTheString(string expression, string expected)
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Members(
                $"public static void Read(ReadOnlySpan<char> cs, string text) {{ var r = {expression}; }}"
            )
        );

        await Assert.That(UnsupportedFeatures(diagnostics)).IsEmpty();
        await Assert.That(files["spans.ts"]).Contains($"const r = {expected};");
    }

    [Test]
    public async Task WritableCharSpan_ToStringJoinsTheChars()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Members("public static string Text(Span<char> cs) => cs.ToString();")
        );

        await Assert.That(UnsupportedFeatures(diagnostics)).IsEmpty();
        await Assert.That(files["spans.ts"]).Contains("return cs.join(\"\");");
    }

    [Test]
    [Arguments(
        "Span<int> s = stackalloc int[n];",
        "const s = new Array<number>(arrayLength(n)).fill(0);"
    )]
    [Arguments("Span<int> s = stackalloc int[] { 1, 2 };", "const s = [1, 2] as number[];")]
    [Arguments("Span<bool> s = stackalloc[] { true };", "const s = [true] as boolean[];")]
    [Arguments("ReadOnlySpan<int> s = [1, 2];", "const s = [1, 2];")]
    [Arguments("ReadOnlySpan<char> s = ['a', 'b'];", "const s = \"ab\";")]
    [Arguments("ReadOnlySpan<char> s = ['a', .. \"bc\"];", "const s = \"abc\";")]
    [Arguments("ReadOnlySpan<char> s = n > 0 ? \"a\" : ['b'];", "const s = n > 0 ? \"a\" : \"b\";")]
    [Arguments("Span<int> s = default;", "const s = [] as number[];")]
    [Arguments(
        "ReadOnlySpan<int> s = n > 0 ? stackalloc int[n] : default;",
        "const s = n > 0 ? new Array<number>(arrayLength(n)).fill(0) : [] as number[];"
    )]
    [Arguments("Span<int> s = [1]; foreach (ref readonly var x in s) { }", "for (const x of s)")]
    public async Task SpanBuffer_IsAFreshArray(string statement, string expected)
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Members($"public static void Make(int n) {{ {statement} }}")
        );

        await Assert.That(UnsupportedFeatures(diagnostics)).IsEmpty();
        await Assert.That(files["spans.ts"]).Contains(expected);
    }

    /// <summary>
    /// The shapes whose span would be a copy, or has no counterpart on the
    /// viewed value, report <c>MS0001</c> and throw at run time.
    /// </summary>
    [Test]
    [Arguments(
        "ReadOnlySpan<int> s = array; var t = s.Slice(1);",
        "'System.ReadOnlySpan<int>.Slice'",
        "UnsupportedSpan"
    )]
    [Arguments("Span<int> s = array; s.Clear();", "'System.Span<int>.Clear'", "UnsupportedSpan")]
    [Arguments(
        "Span<int> s = array; s.CopyTo(array);",
        "'System.Span<int>.CopyTo'",
        "UnsupportedSpan"
    )]
    [Arguments(
        "Span<int> s = array; var t = s.ToString();",
        "'System.Span<int>.ToString'",
        "UnsupportedSpan"
    )]
    [Arguments("var s = array.AsSpan(1);", "'System.MemoryExtensions.AsSpan'", "UnsupportedSpan")]
    [Arguments(
        "var s = new Span<int>(array, 1, 2);",
        "'new Span<int>(array, 1, 2)'",
        "UnsupportedSpan"
    )]
    [Arguments(
        "ReadOnlySpan<char> s = chars;",
        "'chars' views chars that are not a string",
        "CharSpanOverChars"
    )]
    [Arguments(
        "Span<char> w = chars; ReadOnlySpan<char> s = w;",
        "'w' views chars",
        "CharSpanOverChars"
    )]
    [Arguments(
        "var s = (ReadOnlySpan<char>)chars;",
        "'(ReadOnlySpan<char>)chars' views chars",
        "CharSpanOverChars"
    )]
    [Arguments(
        "ReadOnlySpan<char> s = stackalloc char[2];",
        "'stackalloc char[2]' views chars",
        "CharSpanOverChars"
    )]
    [Arguments(
        "var s = new ReadOnlySpan<char>(chars);",
        "'new ReadOnlySpan<char>(chars)'",
        "UnsupportedSpan"
    )]
    [Arguments(
        "var same = text.AsSpan() == text.AsSpan();",
        "'text.AsSpan() == text.AsSpan()'",
        "UnsupportedSpan"
    )]
    [Arguments(
        "Span<int> s = array; var empty = s == default;",
        "'s == default'",
        "UnsupportedSpan"
    )]
    [Arguments(
        "var found = text.AsSpan().StartsWith(chars);",
        "'MemoryExtensions.StartsWith'",
        "UnloweredSpanCall"
    )]
    [Arguments(
        "Span<int> s = array; foreach (ref var x in s) x++;",
        "'foreach (ref var x in …)'",
        "RefForEach"
    )]
    [Arguments(
        "Span<int> s = array; foreach (scoped ref var x in s) x++;",
        "'foreach (ref var x in …)'",
        "RefForEach"
    )]
    [Arguments(
        "var s = new ArraySegment<int>(array, 1, 1).AsSpan();",
        "'System.MemoryExtensions.AsSpan'",
        "UnsupportedSpan"
    )]
    public async Task CopyingShape_Reports(string statement, string message, string kind)
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Members(
                $"public static void Run(int[] array, char[] chars, string text) {{ {statement} }}"
            )
        );

        var report = UnsupportedFeatures(diagnostics).Single();

        await Assert.That(report.Severity).IsEqualTo(MetanoDiagnosticSeverity.Warning);
        await Assert.That(report.Message).Contains(message);
        await Assert
            .That(files["spans.ts"])
            .Contains($"throwError(new Error(\"Unsupported expression: {kind}\"))");
    }

    /// <summary>
    /// The generated module type-checks under <c>tsgo --strict</c> and runs:
    /// the spans see and make the writes to the array they view.
    /// </summary>
    [Test]
    public async Task Spans_TypeCheckAndShareTheArray()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Members(
                """
                    public static int Sum(params ReadOnlySpan<int> xs)
                    {
                        var s = 0;

                        foreach (var x in xs)
                            s += x;

                        return s;
                    }

                    public static void Write(params Span<int> xs)
                    {
                        for (var i = 0; i < xs.Length; i++)
                            xs[i] *= 10;
                    }

                    public static void Order(Span<int> xs) => xs.Sort();

                    public static string Run()
                    {
                        var array = new[] { 1, 2, 3 };
                        Span<int> view = array;

                        view[0] = 7;
                        Write(array);
                        array[2] = 5;

                        ReadOnlySpan<char> text = "  hello  ";
                        var trimmed = text.Trim();
                        Span<int> buffer = stackalloc int[2];

                        buffer.Fill(4);
                        Order(array);

                        return Sum(view) + "|" + Sum(1, 2) + "|" + Sum() + "|" + view[2] + "|"
                            + trimmed.Slice(1, 3).ToString() + "|" + trimmed.Length + "|"
                            + trimmed.SequenceEqual("hello") + "|" + Sum(buffer);
                    }
                """
            )
        );

        await Assert.That(UnsupportedFeatures(diagnostics)).IsEmpty();
        await AssertTypeChecks(files);

        var output = await BunTestRunner.Run(
            files,
            """
            import { Spans } from "./spans";

            console.log(Spans.run());
            """
        );

        await Assert.That(output).IsEqualTo("95|3|0|70|ell|5|True|8");
    }

    [Test]
    public async Task SpanTypes_MapInDart()
    {
        var (files, diagnostics) = TranspileHelper.TranspileDart(
            Members(
                """
                    public static int Sum(params ReadOnlySpan<int> xs) => xs.Length;

                    public static string Text(ReadOnlySpan<char> cs, Span<int> ys) => cs.ToString();

                    public static int Calls(int[] array) => Sum(1, 2) + Sum(array);

                    public static void Fill(Span<int> ys) => ys.Fill(1);

                    public static int Omitted() => Sum2(first: 1);

                    public static bool Empty(Span<int> ys) => ys.IsEmpty;

                    public static int[] Copy(Span<int> ys) => ys.ToArray();

                    public static string Rest(ReadOnlySpan<char> cs) => cs.Slice(1).ToString();

                    public static int Sum2(int first, params Span<int> rest) => first + rest.Length;
                """
            )
        );

        var output = files["spans.dart"];

        await Assert.That(output).Contains("static int sum(List<int> xs) => xs.length;");
        await Assert.That(output).Contains("static String text(String cs, List<int> ys) => cs;");
        await Assert.That(output).Contains("Spans.sum([1, 2]) + Spans.sum(array)");
        await Assert.That(output).Contains("Spans.sum2(1, [])");

        await Assert.That(output).Contains("static bool empty(List<int> ys) => ys.isEmpty;");
        await Assert.That(output).Contains("static List<int> copy(List<int> ys) => ys.toList();");

        var reports = UnsupportedFeatures(diagnostics).Select(report => report.Message).ToList();

        await Assert.That(reports.Count).IsEqualTo(2);

        await Assert
            .That(reports)
            .Contains(message =>
                message.StartsWith(
                    "'System.Span<int>.Fill' has no counterpart on the value the span views"
                )
            );

        await Assert
            .That(reports)
            .Contains(message =>
                message.StartsWith(
                    "'System.ReadOnlySpan<char>.Slice' has no counterpart on the value the span views"
                )
            );
    }

    private static async Task AssertTypeChecks(IReadOnlyDictionary<string, string> files)
    {
        var check = await StrictTypeCheck.Run(new Dictionary<string, string>(), files);

        await Assert.That(check.Output).IsEmpty();
        await Assert.That(check.ExitCode).IsEqualTo(0);
    }

    private static string Members(string members) =>
        Host
        + members
        + """

            }
            """;

    private static IEnumerable<MetanoDiagnostic> UnsupportedFeatures(
        IEnumerable<MetanoDiagnostic> diagnostics
    ) => diagnostics.Where(diagnostic => diagnostic.Code == DiagnosticCodes.UnsupportedFeature);
}
