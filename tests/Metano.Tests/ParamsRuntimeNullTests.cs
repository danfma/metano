using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// A <c>params</c> array that may be null at run time (#756): on TypeScript, whose rest
/// parameter cannot hold null, it spreads through <c>?? []</c> unless the value is
/// provably non-null; Dart keeps the value, since its list parameter holds null as C# does.
/// </summary>
public class ParamsRuntimeNullTests
{
    private const string Callees = """
        #nullable enable
        namespace App;

        public delegate int Counter(string label, params string[]? xs);

        [Transpile]
        public class Box
        {
            public Box(string label, params string[]? xs) { }

            public int Count(string label, params string[]? xs) => xs?.Length ?? -1;

            public static int Total(string label, params string[]? xs) => xs?.Length ?? -1;
        }

        [Transpile]
        public static class BoxExtensions
        {
            public static int Tally(this Box box, params string[]? xs) => xs?.Length ?? -1;
        }

        [Transpile]
        [method: ObjectArgs]
        public record Tags(string Name, params string[]? Items);

        """;

    private static string Caller(string members) =>
        TranspileHelper.Transpile(
            Callees
                + $$"""
                [Transpile]
                public sealed class Caller
                {
                    {{members}}
                }
                """
        )["app/caller.ts"];

    [Test]
    [Arguments("box.Count(\"a\", arr)", "box.count(\"a\", ...arr ?? [])")]
    [Arguments("Box.Total(\"a\", arr)", "Box.total(\"a\", ...arr ?? [])")]
    [Arguments("box.Tally(arr)", "tally(box, ...arr ?? [])")]
    [Arguments("new Box(\"a\", arr).GetHashCode()", "new Box(\"a\", ...arr ?? [])")]
    [Arguments("counter(\"a\", arr)", "counter(\"a\", ...arr ?? [])")]
    [Arguments("box.Count(\"a\", xs: arr)", "box.count(\"a\", ...arr ?? [])")]
    public async Task NullableArray_SpreadsThroughAnEmptyFallback(string call, string expected)
    {
        var output = Caller($"public int Run(Box box, Counter counter, string[]? arr) => {call};");

        await Assert.That(output).Contains(expected);
    }

    [Test]
    public async Task BaseInitializer_NullableArray_SpreadsThroughAnEmptyFallback()
    {
        var result = TranspileHelper.Transpile(
            Callees
                + """
                [Transpile]
                public class Derived : Box
                {
                    public Derived(string[]? ys) : base("d", ys) { }
                }
                """
        );

        await Assert.That(result["app/derived.ts"]).Contains("super(\"d\", ...ys ?? []);");
    }

    [Test]
    [Arguments("string[] arr", "Box.Total(\"a\", arr)", "...arr")]
    [Arguments("params string[]? arr", "Box.Total(\"a\", arr)", "...arr")]
    [Arguments("string[]? arr", "Box.Total(\"a\", new[] { \"x\", \"y\" })", "\"x\", \"y\"")]
    [Arguments("string[]? arr", "Box.Total(\"a\", Make())", "...Caller.make()")]
    [Arguments("string[]? arr", "Box.Total(\"a\", Field)", "...this.field")]
    [Arguments("string[]? arr", "Box.Total(\"a\", arr ?? Field)", "...arr ?? this.field")]
    [Arguments(
        "string[]? arr",
        "Box.Total(\"a\", arr is null ? Field : Make())",
        "...arr == null ? this.field : Caller.make()"
    )]
    public async Task ProvablyNonNullArray_SpreadsAsItIs(
        string parameter,
        string call,
        string expected
    )
    {
        var output = Caller(
            $$"""
            private string[] Field = [];

            private static string[] Make() => [];

            public int Run({{parameter}}) => {{call}};
            """
        );

        await Assert.That(output).Contains($"Box.total(\"a\", {expected})");
        await Assert.That(output).DoesNotContain("?? []");
    }

    [Test]
    [Arguments("var local = new[] { \"a\" }; Fill(ref local);")]
    [Arguments("var local = new[] { \"a\" }; Take(out local);")]
    [Arguments("var local = new[] { \"a\" }; (local, _) = (arr, 0);")]
    [Arguments("var local = new[] { \"a\" }; Action clear = () => local = arr;")]
    [Arguments("string[]? local = new[] { \"a\" };")]
    [Arguments("var local = flag ? new[] { \"a\" } : arr;")]
    [Arguments("var local = arr!;")]
    [Arguments("var local = new[] { \"a\" }; local = local;")]
    [Arguments("var local = new[] { \"a\" }; var other = local; local = other;")]
    [Arguments(
        "var local = new[] { \"a\" }; var next = new[] { \"b\" }; if (flag) { var tmp = local; local = next; next = tmp; }"
    )]
    [Arguments("var local = new[] { \"a\" }; local = default!;")]
    [Arguments("var local = new[] { \"a\" }; local = (string[])(object?)arr!;")]
    [Arguments(
        "var local = new[] { \"a\" }; local = flag switch { true => new[] { \"b\" }, _ => default! };"
    )]
    public async Task UnprovedWrite_KeepsTheFallback(string statements)
    {
        var output = Caller(
            $$"""
            private static void Fill(ref string[]? xs) => xs = null;

            private static void Take(out string[]? xs) => xs = null;

            public int Run(string[]? arr, bool flag)
            {
                {{statements}}

                return Box.Total("a", local);
            }
            """
        );

        await Assert.That(output).Contains("Box.total(\"a\", ...local ?? [])");
    }

    [Test]
    public async Task InlineSubstitutedParams_IsNotProved()
    {
        var output = Caller(
            """
            [Inline(InlineMode.Substitute)]
            private static int Forward(params string[]? xs) => Box.Total("i", xs);

            public int Run(string[]? arr) => Forward(arr);
            """
        );

        await Assert.That(output).Contains("Box.total(\"i\", ...arr ?? [])");
    }

    [Test]
    public async Task ClassLevelInlineSubstitutedParams_IsNotProved()
    {
        var output = TranspileHelper.Transpile(
            Callees
                + """
                [Transpile]
                [Inline(InlineMode.Substitute)]
                public static class Forwarding
                {
                    public static int Forward(params string[]? xs) => Box.Total("i", xs);
                }

                [Transpile]
                public sealed class Caller
                {
                    public int Run(string[]? arr) => Forwarding.Forward(arr);
                }
                """
        )["app/caller.ts"];

        await Assert.That(output).Contains("Box.total(\"i\", ...arr ?? [])");
    }

    [Test]
    public async Task ForgivenNullableArray_IsAnAssertionNotAProof()
    {
        var output = Caller("public int Run(string[]? arr) => Box.Total(\"a\", arr!);");

        await Assert.That(output).Contains("Box.total(\"a\", ...arr ?? [])");
    }

    [Test]
    [Arguments("Wrap w", "Box.Total(\"a\", w)", "...w ?? []")]
    [Arguments(
        "Func<string[], int> f",
        "((Func<string[], int>)((params string[]? ys) => Box.Total(\"l\", ys)))([])",
        "...ys ?? []"
    )]
    public async Task NullableConversionAndLambdaParams_KeepTheFallback(
        string parameter,
        string call,
        string expected
    )
    {
        var output = Caller(
            $$"""
            public struct Wrap
            {
                public static implicit operator string[]?(Wrap w) => null;
            }

            public int Run({{parameter}}) => {{call}};
            """
        );

        await Assert.That(output).Contains(expected);
    }

    [Test]
    public async Task ThisChain_NormalizesTheArrayItBindsToTheTargetsParams()
    {
        var (result, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Callees
                + """
                [Transpile]
                public class Chained
                {
                    public int N;

                    public Chained(string label, params string[]? xs)
                    {
                        N = Box.Total(label, xs);
                    }

                    public Chained(int n, string[]? ys) : this("n", ys) { }

                    public Chained(bool b) : this("b", null) { }
                }
                """
        );

        var output = result["app/chained.ts"];

        await Assert.That(output).Contains("const __chain0Arg1 = ys ?? [];");
        await Assert.That(output).Contains("const __chain0Arg1 = [] as string[];");
        await Assert.That(output).Contains("Box.total(label, ...xs)");

        await Assert.That(HasNullParamsArrayWarning(diagnostics)).IsTrue();
    }

    [Test]
    public async Task PartialPrimaryConstructorParams_WrittenInAnotherFile_IsNotProved()
    {
        var result = TranspileHelper.TranspileSources(
            Callees
                + """
                [Transpile]
                public partial class Split(params string[]? xs)
                {
                    public int Count() => Box.Total("s", xs);
                }
                """,
            """
            #nullable enable
            namespace App;

            public partial class Split
            {
                public void Clear() => xs = null;

                public int Again() => Box.Total("t", xs);
            }
            """
        );

        var output = result["app/split.ts"];

        await Assert.That(output).Contains("Box.total(\"s\", ...this._xs ?? [])");
        await Assert.That(output).Contains("Box.total(\"t\", ...this._xs ?? [])");
    }

    [Test]
    public async Task VarLocal_ProvedByItsInitializerUnlessWrittenAgain()
    {
        var output = Caller(
            """
            public int Run(string[]? arr)
            {
                var kept = new[] { "a" };
                var copied = kept;
                var reassigned = new[] { "b" };
                reassigned = arr;

                return Box.Total("k", kept) + Box.Total("c", copied) + Box.Total("r", reassigned);
            }
            """
        );

        await Assert.That(output).Contains("Box.total(\"k\", ...kept)");
        await Assert.That(output).Contains("Box.total(\"c\", ...copied)");
        await Assert.That(output).Contains("Box.total(\"r\", ...reassigned ?? [])");
    }

    [Test]
    public async Task ParamsParameter_WrittenInTheBody_IsNotProved()
    {
        var output = Caller(
            """
            public int Run(string[]? arr, params string[]? xs)
            {
                xs = arr;

                return Box.Total("x", xs);
            }
            """
        );

        await Assert.That(output).Contains("Box.total(\"x\", ...xs ?? [])");
    }

    [Test]
    public async Task NullableObliviousArray_IsNotProved()
    {
        var output = TranspileHelper.Transpile(
            """
            namespace App;

            [Transpile]
            public sealed class Caller
            {
                public int Count(params string[] xs) => xs.Length;

                public int Run(string[] arr) => Count(arr);
            }
            """
        )["app/caller.ts"];

        await Assert.That(output).Contains("this.count(...arr ?? [])");
    }

    [Test]
    public async Task ObjectArgsCreate_NullableArray_PassesAnEmptyFallback()
    {
        var output = Caller(
            """
            public Tags Some(string[]? arr) => new Tags("a", arr);

            public Tags Sure(string[] arr) => new Tags("b", arr);
            """
        );

        await Assert.That(output).Contains("Tags.create({ name: \"a\", items: arr ?? [] })");
        await Assert.That(output).Contains("Tags.create({ name: \"b\", items: arr })");
    }

    [Test]
    public async Task ObjectArgsSurfaces_TypeTheParamsPropertyAsTheyReadIt()
    {
        var result = TranspileHelper.Transpile(
            Callees
                + """
                [Transpile]
                public sealed class Caller
                {
                    [ObjectArgs]
                    public static int Run(string name, params string[]? items) => items?.Length ?? -1;
                }
                """
        );

        await Assert
            .That(result["app/tags.ts"])
            .Contains("args: { name: string; items?: string[] }");

        await Assert
            .That(result["app/caller.ts"])
            .Contains("args: { name: string; items?: string[] | null }");
    }

    [Test]
    public async Task ArrayBoundToAProperty_KeepsTheNullableArray()
    {
        var (result, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Callees
                + """
                [Transpile, PlainObject]
                public record Dto(string Title, params string[]? Tags);

                [Transpile]
                public sealed class Caller
                {
                    [ObjectArgs]
                    public static int Run(string name, params string[]? items) => items?.Length ?? -1;

                    public Dto Some(string[]? tags) => new Dto("t", tags);

                    public Dto None() => new Dto("t", null);

                    public int Call(string[]? arr) => Run("a", arr);
                }
                """
        );

        var output = result["app/caller.ts"];

        await Assert.That(output).Contains("{ title: \"t\", tags: tags }");
        await Assert.That(output).Contains("{ title: \"t\", tags: null }");
        await Assert.That(output).Contains("Caller.run({ name: \"a\", items: arr })");
        await Assert.That(output).DoesNotContain("?? []");
        await Assert.That(diagnostics.Any(d => d.Message.Contains("params parameter"))).IsFalse();
    }

    [Test]
    public async Task ObjectArgsParamsCollection_KeepsTheValue()
    {
        var output = Caller(
            """
            [ObjectArgs]
            public static int Run(string name, params System.Collections.Generic.List<string>? items) =>
                items?.Count ?? -1;

            public int Call(System.Collections.Generic.List<string>? list) => Run("a", list);
            """
        );

        await Assert.That(output).Contains("Caller.run({ name: \"a\", items: list })");
        await Assert.That(output).DoesNotContain("?? []");
    }

    [Test]
    public async Task ObjectArgsCreate_ConstantNull_OmitsThePropertyAndReportsMS0001()
    {
        var (result, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Callees
                + """
                [Transpile]
                public sealed class Caller
                {
                    public Tags Make() => new Tags("a", null);
                }
                """
        );

        await Assert.That(result["app/caller.ts"]).Contains("Tags.create({ name: \"a\" })");

        await Assert.That(HasNullParamsArrayWarning(diagnostics)).IsTrue();
    }

    [Test]
    public async Task EmitTemplate_KeepsTheArrayAsItIs()
    {
        var output = Caller(
            """
            [Emit("$0.joined($1)")]
            public static string Join(string sep, params string[]? xs) => "";

            public string Run(string[]? arr) => Join(",", arr);
            """
        );

        await Assert.That(output).Contains("\",\".joined(arr)");
    }

    [Test]
    public async Task BclCallee_KeepsTheArrayAsItIs()
    {
        var output = Caller("public string Run(string[]? arr) => string.Join(\",\", arr);");

        await Assert.That(output).Contains("arr.join(\",\")");
        await Assert.That(output).DoesNotContain("?? []");
    }

    [Test]
    public async Task DartTarget_KeepsTheNullableArray()
    {
        var (files, diagnostics) = DartTranspileHelper.Transpile(
            """
            #nullable enable
            [Transpile]
            public sealed class Logger
            {
                public int Count(string label, params string[]? items) => items?.Length ?? -1;

                public int Demo(string[]? arr) => Count("a", arr);
            }
            """
        );

        await Assert.That(files["logger.dart"]).Contains("this.count('a', arr)");

        await Assert
            .That(diagnostics.Any(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsFalse();
    }

    [Test]
    public async Task EmittedFallbacks_TypeCheckStrictly()
    {
        var files = TranspileHelper.Transpile(
            Callees
                + """
                [Transpile]
                public sealed class Caller
                {
                    private static System.Threading.Tasks.Task<string[]?> Load() =>
                        System.Threading.Tasks.Task.FromResult<string[]?>(null);

                    public int Forgiven(string[]? arr) => Box.Total("a", arr!);

                    public int Local(string[]? arr)
                    {
                        var local = arr;

                        return Box.Total("b", local);
                    }

                    public int Ternary(string[]? arr, bool flag) => Box.Total("c", flag ? arr : null);

                    public int Binary(string[]? arr, string[]? other) => Box.Total("d", arr ?? other);

                    public int Assigned(string[]? arr)
                    {
                        string[]? target;

                        return Box.Total("e", target = arr);
                    }

                    public async System.Threading.Tasks.Task<int> Awaited() =>
                        Box.Total("f", await Load());

                    public Tags Created(string[]? arr) => new Tags("g", arr);
                }

                [Transpile]
                public class Chained
                {
                    public int N;

                    public Chained(string label, params string[]? xs)
                    {
                        xs![0] = label;
                        N = xs.Length;
                    }

                    public Chained() : this("n", null) { }
                }
                """
        );

        var (exitCode, output) = await Support.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    [Test]
    public async Task Fallback_EvaluatesTheArrayOnce()
    {
        var output = Caller(
            """
            private static int _calls;

            private static string[]? Next()
            {
                _calls++;

                return null;
            }

            public int Run() => Box.Total("a", Next());
            """
        );

        await Assert.That(output).Contains("Box.total(\"a\", ...Caller.next() ?? [])");
        await Assert.That(output.Split("Caller.next()").Length - 1).IsEqualTo(1);
    }

    [Test]
    [Arguments(
        "struct",
        "var local = new[] { \"a\" }; local = w; return Box.Total(\"a\", local);",
        "...local ?? []"
    )]
    [Arguments("struct", "var v = new Wrap(); return Box.Total(\"a\", v);", "...v ?? []")]
    [Arguments("class", "var v = new Wrap(); return Box.Total(\"a\", v);", "...v ?? []")]
    [Arguments(
        "struct",
        "var v = new Wrap(); var local = new[] { \"a\" }; local = v; return Box.Total(\"a\", local);",
        "...local ?? []"
    )]
    [Arguments(
        "class",
        "var v = new Wrap(); var local = new[] { \"a\" }; local = v; return Box.Total(\"a\", local);",
        "...local ?? []"
    )]
    [Arguments(
        "class",
        "return Box.Total(\"a\", flag ? w : new[] { \"a\" });",
        "...(flag ? w : [\"a\"]) ?? []"
    )]
    [Arguments(
        "class",
        "return Box.Total(\"a\", flag switch { true => w, _ => new[] { \"a\" } });",
        "...(flag === true ? w : [\"a\"]) ?? []"
    )]
    [Arguments("class", "return Box.Total(\"a\", w ?? new[] { \"a\" });", "...w ?? [\"a\"] ?? []")]
    public async Task ConversionToANullableArray_KeepsTheFallback(
        string kind,
        string body,
        string expected
    )
    {
        var output = Caller(WrapSource(kind, "string[]?", body));

        await Assert.That(output).Contains($"Box.total(\"a\", {expected})");
    }

    [Test]
    [Arguments("struct")]
    [Arguments("class")]
    public async Task ConversionToANonNullableArray_IsProved(string kind)
    {
        var output = Caller(
            WrapSource(kind, "string[]", "var v = new Wrap(); return Box.Total(\"a\", v);")
        );

        await Assert.That(output).Contains("Box.total(\"a\", ...v)");
        await Assert.That(output).DoesNotContain("?? []");
    }

    private static string WrapSource(string kind, string result, string body) =>
        $$"""
            public {{kind}} Wrap
            {
                public static implicit operator {{result}}(Wrap w) => [];
            }

            public int Run(Wrap w, bool flag)
            {
                {{body}}
            }
            """;

    [Test]
    [Arguments("Box.Total(\"a\", Maybe!)", "...this.maybe ?? []")]
    [Arguments("Box.Total(\"a\", Get()!)", "...Caller.get() ?? []")]
    [Arguments("Box.Total(\"a\", field!)", "...this.field ?? []")]
    [Arguments("Box.Total(\"a\", Getter!)", "...this.getter ?? []")]
    [Arguments("Take(null)", "...xs ?? []")]
    [Arguments("TakeAllowed(null)", "...xs ?? []")]
    public async Task MaybeNullDeclaration_IsNotProved(string call, string expected)
    {
        var output = Caller(
            $$"""
            [System.Diagnostics.CodeAnalysis.MaybeNull]
            public string[] Maybe { get; set; } = [];

            [System.Diagnostics.CodeAnalysis.MaybeNull]
            private string[] field = [];

            [return: System.Diagnostics.CodeAnalysis.MaybeNull]
            private static string[] Get() => null!;

            public string[] Getter
            {
                [return: System.Diagnostics.CodeAnalysis.MaybeNull]
                get;
                set;
            } = [];

            private static int Take([System.Diagnostics.CodeAnalysis.MaybeNull] string[] xs) =>
                Box.Total("a", xs);

            private static int TakeAllowed([System.Diagnostics.CodeAnalysis.AllowNull] string[] xs) =>
                Box.Total("a", xs);

            public int Run() => {{call}};
            """
        );

        await Assert.That(output).Contains(expected);
    }

    [Test]
    public async Task CalleesProvidedElsewhere_KeepTheArrayAsItIs()
    {
        var (result, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            #nullable enable
            using Metano.Annotations.TypeScript;

            namespace App;

            [Import("Lib", from: "lib")]
            public static class Lib
            {
                public static int Count(params string[]? xs) => 0;
            }

            [External]
            public static class Host
            {
                public static int Count(params string[]? xs) => 0;
            }

            [Transpile]
            public sealed class Caller
            {
                public int Run(string[]? arr) => Lib.Count(arr) + Host.Count(arr);

                public int Constant() => Lib.Count(null) + Host.Count(null);
            }
            """
        );

        var output = result["app/caller.ts"];

        await Assert.That(output).Contains("return (Lib.count(...arr) + Host.count(...arr)) | 0;");
        await Assert.That(output).Contains("return (Lib.count() + Host.count()) | 0;");
        await Assert.That(output).DoesNotContain("?? []");
        await Assert.That(diagnostics.Any(IsNullParamsArrayWarning)).IsFalse();
    }

    [Test]
    public async Task IgnoredCallee_KeepsTheArrayAsItIs()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Callees
                + """
                public static class Hidden
                {
                    [Ignore]
                    public static int Count(params string[]? xs) => 0;
                }

                [Transpile]
                public sealed class Caller
                {
                    public int Constant() => Hidden.Count(null);
                }
                """
        );

        await Assert.That(diagnostics.Any(IsNullParamsArrayWarning)).IsFalse();
    }

    [Test]
    public async Task CollectionInitializerAdd_NullableArray_SpreadsThroughAnEmptyFallback()
    {
        var output = TranspileHelper.Transpile(
            """
            #nullable enable
            using System.Collections;
            using System.Collections.Generic;

            [Transpile]
            public class Bag : IEnumerable<string>
            {
                public void Add(params string[]? xs) { }

                public IEnumerator<string> GetEnumerator() => new List<string>().GetEnumerator();

                IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

                public static Bag Make(string[]? arr) => new Bag { arr };
            }
            """
        )["bag.ts"];

        await Assert.That(output).Contains(".add(...arr ?? [])");
    }

    [Test]
    public async Task DispatchedExtensionCall_ConstantNull_ReportsOnce()
    {
        var (result, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Callees
                + """
                [Transpile]
                public static class Tallies
                {
                    public static int Tally(this Box box, int pad, params string[]? xs) => pad;

                    public static int Tally(this Box box, string label, params string[]? xs) => 0;
                }

                [Transpile]
                public sealed class Caller
                {
                    public int Run(Box box) => box.Tally(1, null);
                }
                """
        );

        await Assert.That(result["app/caller.ts"]).Contains("return tallyPadXs(box, 1);");

        await Assert.That(diagnostics.Count(IsNullParamsArrayWarning)).IsEqualTo(1);
    }

    private static bool HasNullParamsArrayWarning(IEnumerable<MetanoDiagnostic> diagnostics) =>
        diagnostics.Any(IsNullParamsArrayWarning);

    private static bool IsNullParamsArrayWarning(MetanoDiagnostic diagnostic)
    {
        if (diagnostic.Severity != MetanoDiagnosticSeverity.Warning)
            return false;

        if (diagnostic.Code != DiagnosticCodes.UnsupportedFeature)
            return false;

        return diagnostic.Message.Contains("params parameter") && diagnostic.Location is not null;
    }
}
