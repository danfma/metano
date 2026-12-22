using System.Diagnostics;
using System.Text.RegularExpressions;
using Metano.Compiler.Diagnostics;
using Metano.Compiler.TypeScript;
using Metano.Compiler.TypeScript.Transformation;
using Microsoft.CodeAnalysis.CSharp;

namespace Metano.Tests;

/// <summary>
/// #961 (spec 013 FR-032): a fast path of another package is imported under its own
/// name, and under a <c>$pkg</c> alias where the generated file already spells that
/// name for something else — an import, a local, a parameter, or the text of a
/// template. Each case runs the output and compares it with what .NET prints. A cached
/// consumer follows the names its producer claims, and matches a clean build.
/// </summary>
public class CrossPackageFastPathBindingTests
{
    private const string Producer = """
        using Metano.Annotations;

        [assembly: TranspileAssembly]
        [assembly: EmitPackage("pkg-a")]

        namespace PkgA;

        [NoContainer]
        public static class Extras
        {
            public static int Twice(int x) => x * 2;

            public static int Twice(string s) => s.Length * 2;
        }

        public static class IntExtensions
        {
            public static int Pad(this int self, int v) => self + v;

            public static int Pad(this int self, string s) => self + s.Length;
        }
        """;

    /// <summary>A producer whose own <c>twiceX</c> renames the fast path to <c>twiceX$</c>.</summary>
    private const string RenamedFastPathProducer = """
        using Metano.Annotations;

        [assembly: TranspileAssembly]
        [assembly: EmitPackage("pkg-a")]

        namespace PkgA;

        [NoContainer]
        public static class Extras
        {
            public static int TwiceX(int v) => v + 1000;

            public static int Twice(int x) => x * 2;

            public static int Twice(string s) => s.Length * 2;
        }
        """;

    /// <summary>A producer whose fast paths take the names of JavaScript globals.</summary>
    private const string GlobalNamedProducer = """
        using Metano.Annotations;

        [assembly: TranspileAssembly]
        [assembly: EmitPackage("pkg-a")]

        namespace PkgA;

        [NoContainer]
        public static class Extras
        {
            public static int Parse(int @int) => @int * 2;

            public static int Parse(string @float) => 99;

            public static int Encode(int uRI) => uRI * 2;

            public static int Encode(string s) => 7;

            public static int Local(int storage) => storage * 2;

            public static int Local(string s) => 7;

            public static int Set(int timeout) => timeout * 2;

            public static int Set(string name) => 7;

            public static int Inner(int width) => width * 2;

            public static int Inner(string s) => 7;
        }
        """;

    private const string CallingUse =
        "public static class Use { public static int Run() => Extras.Twice(21); }";

    private static readonly IReadOnlyDictionary<string, string> ExtLib = new Dictionary<
        string,
        string
    >
    {
        ["index.ts"] = """
            export function twiceX(x: number): number { return x + 2000; }

            export class padV { readonly value = 7; }
            """,
    };

    [Test]
    [Arguments("""[Import("twiceX", "ext-lib")]""", "public static int TwiceX(int x)", true)]
    [Arguments("""[Import("twiceX", "ext-lib")]""", "public static int TwiceX(int x)", false)]
    [Arguments(
        """[Emit("twiceX($0)"), Import("twiceX", "ext-lib")]""",
        "public static int Shifted(int x)",
        true
    )]
    public async Task ImportOfAnotherReferencedAssembly_KeepsItsModule(
        string annotation,
        string signature,
        bool declaresPackage
    )
    {
        var bindings = $$"""
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            {{(declaresPackage ? "[assembly: EmitPackage(\"pkg-b\")]" : "")}}

            namespace PkgB;

            [NoContainer]
            public static class ExtFacade
            {
                {{annotation}}
                {{signature}} => throw new System.NotSupportedException();
            }
            """;

        var facade = signature.Contains("TwiceX") ? "TwiceX" : "Shifted";

        var files = Transpile(
            Consumer(
                $$"""
                public static class Use
                {
                    public static string Run() => PkgB.ExtFacade.{{facade}}(1) + ":" + Extras.Twice(21);
                }
                """
            ),
            Producer,
            bindings
        );

        await Assert.That(files["app/use.ts"]).Contains("import { twiceX } from \"ext-lib\";");
        await Assert.That(files["app/use.ts"]).Contains("twiceX$pkg(21)");
        await Assert.That(await Run(files, Producer)).IsEqualTo("2001:42");
    }

    [Test]
    [Arguments("local", "var twiceX = Extras.Twice(21); return twiceX;")]
    [Arguments(
        "lambda parameter",
        "Func<Func<int, int>, int> f = twiceX => Extras.Twice(twiceX(1)); return f(x => 21);"
    )]
    [Arguments(
        "pattern variable",
        "object o = 21; return o is int twiceX ? Extras.Twice(twiceX) : 0;"
    )]
    [Arguments(
        "foreach variable",
        "var r = 0; foreach (var twiceX in new[] { 21 }) r += Extras.Twice(twiceX); return r;"
    )]
    [Arguments("local of an extension call", "var padV = 20.Pad(22); return padV;")]
    [Arguments(
        "local function",
        "int TwiceX(int v) { return Extras.Twice(v); } return TwiceX(21);"
    )]
    [Arguments(
        "local function parameter",
        "int Go(Func<int, int> twiceX) { return Extras.Twice(twiceX(1)); } return Go(x => 21);"
    )]
    public async Task BindingOfTheCallingBody_NeverTakesTheCall(string binding, string body)
    {
        var files = Transpile(
            Consumer($$"""public static class Use { public static int Run() { {{body}} } }"""),
            Producer
        );

        await Assert.That(await Run(files, Producer)).IsEqualTo("42").Because(binding);
    }

    [Test]
    [Arguments(
        "public static int Go(Func<int, int> twiceX) => Extras.Twice(twiceX(1));",
        "x => 21"
    )]
    [Arguments("public static int Go(int padV) => padV.Pad(21);", "21")]
    [Arguments("[ObjectArgs] public static int Go(int twiceX) => Extras.Twice(twiceX);", "21")]
    public async Task ParameterOfTheCallingMethod_NeverTakesTheCall(string method, string argument)
    {
        var files = Transpile(
            Consumer(
                $$"""
                public static class Use
                {
                    {{method}}

                    public static int Run() => Go({{argument}});
                }
                """
            ),
            Producer
        );

        await Assert.That(await Run(files, Producer)).IsEqualTo("42");
    }

    [Test]
    [Arguments(
        "public static class Blocks { extension(int twiceX) { public int Go() => Extras.Twice(twiceX); } }",
        "21.Go()"
    )]
    [Arguments(
        "public static class Blocks { extension(int q) { public int Go(int twiceX) => Extras.Twice(twiceX); } }",
        "1.Go(21)"
    )]
    [Arguments(
        "public class Box { public int V = 21; public static int operator +(Box twiceX, int o) => Extras.Twice(twiceX.V); }",
        "new Box() + 1"
    )]
    [Arguments(
        "public class Box { public int V; public Box(Func<int, int> twiceX) { V = Extras.Twice(twiceX(1)); } }",
        "new Box(x => 21).V"
    )]
    public async Task ParameterOfAnotherCallable_NeverTakesTheCall(string type, string call)
    {
        var files = Transpile(
            Consumer(
                $$"""
                {{type}}

                public static class Use
                {
                    public static int Run() => {{call}};
                }
                """
            ),
            Producer
        );

        await Assert.That(await Run(files, Producer)).IsEqualTo("42");
    }

    [Test]
    public async Task ParameterRenamedLikeARenamedFastPath_NeverTakesTheCall()
    {
        var files = Transpile(
            Consumer(
                """
                public static class Use
                {
                    public static int Go(Func<int, int> twiceX) => Extras.Twice(twiceX(1));

                    public static int Run() => Go(x => 21);
                }
                """
            ),
            RenamedFastPathProducer
        );

        await Assert.That(await Run(files, RenamedFastPathProducer)).IsEqualTo("42");
    }

    [Test]
    public async Task BindingOfAnotherFile_LeavesTheFastPathAlone()
    {
        var files = Transpile(
            Consumer(
                """
                public static class Other
                {
                    public static int Echo(int twiceX) => twiceX;
                }

                public static class Use
                {
                    public static int Run() => Extras.Twice(Other.Echo(21));
                }
                """
            ),
            Producer
        );

        await Assert.That(files["app/use.ts"]).Contains("twiceX(Other.echo(21))");
        await Assert.That(await Run(files, Producer)).IsEqualTo("42");
    }

    /// <summary>
    /// A body inlined from another file brings its bindings into the calling file, and
    /// only the lowered module shows the name they were renamed to.
    /// </summary>
    [Test]
    [Arguments(
        "[Inline] public static int Go(int q) => Ap(twiceX => Extras.Twice(twiceX(q)));",
        "Helpers.Go(1)"
    )]
    [Arguments(
        "[Inline] public static int Go => Ap(twiceX => Extras.Twice(twiceX(1)));",
        "Helpers.Go"
    )]
    public async Task BindingOfAnInlinedBody_NeverTakesTheCall(string member, string call)
    {
        var files = Transpile(
            Consumer(
                $$"""
                public static class Helpers
                {
                    {{member}}

                    public static int Ap(Func<Func<int, int>, int> f) => f(x => 21);
                }

                public static class Use
                {
                    public static int Run() => {{call}};
                }
                """
            ),
            RenamedFastPathProducer
        );

        await Assert.That(files["app/use.ts"]).Contains("twiceX$$pkg(");
        await Assert.That(await Run(files, RenamedFastPathProducer)).IsEqualTo("42");
    }

    [Test]
    [Arguments("xs.Select(Shortcuts.Go).First()")]
    [Arguments("xs.Select(padV => padV.Pad(21)).First()")]
    public async Task ParameterOfAnExtensionDelegate_NeverTakesTheCall(string call)
    {
        var files = Transpile(
            Consumer(
                $$"""
                public static class Shortcuts
                {
                    [Inline]
                    public static int Go(this int padV) => padV.Pad(21);
                }

                public static class Use
                {
                    public static int Run()
                    {
                        var xs = new[] { 21 };

                        return {{call}};
                    }
                }
                """
            ),
            Producer
        );

        await Assert.That(files["app/use.ts"]).Contains("padV$pkg(padV, 21)");
        await Assert.That(await Run(files, Producer)).IsEqualTo("42");
    }

    /// <summary>
    /// The text of a template or of <c>Js.Code</c> reads a global the fast path is named
    /// after; <c>$pkg</c> keeps the global readable.
    /// </summary>
    [Test]
    [Arguments(
        """
            [assembly: MapMethod(typeof(PkgB.Numbers), "Parse", JsTemplate = "parseInt($0)")]
            """,
        "PkgB.Numbers.Parse(\"59\")",
        "59:2"
    )]
    [Arguments(
        """
            [assembly: MapProperty(typeof(PkgB.Numbers), "Answer", JsTemplate = "parseInt('59')")]
            """,
        "PkgB.Numbers.Answer",
        "59:2"
    )]
    public async Task MappingTemplateOfAnotherAssembly_KeepsTheGlobalItSpells(
        string mapping,
        string read,
        string expected
    )
    {
        var bindings = $$"""
            using Metano.Annotations;

            {{mapping.Trim()}}
            [assembly: TranspileAssembly]
            [assembly: EmitPackage("pkg-b")]

            namespace PkgB;

            public static class Numbers
            {
                public static int Parse(string text) => int.Parse(text);

                public static int Answer => 59;
            }
            """;

        await AssertPrints(
            $$"""{{read}} + ":" + Extras.Parse(1)""",
            expected,
            GlobalNamedProducer,
            bindings
        );
    }

    [Test]
    [Arguments("[Emit(\"parseInt($0)\")]", "Number(\"21\")", "Parse(1)", "21:2")]
    [Arguments(
        "[Emit(\"[...parseInt($0).toString()].length\")]",
        "Number(\"21\")",
        "Parse(1)",
        "2:2"
    )]
    [Arguments("[Emit(\"[...encodeURI($0)].length\")]", "Number(\" \")", "Encode(1)", "3:2")]
    public async Task EmitTemplate_KeepsTheGlobalItSpells(
        string annotation,
        string read,
        string call,
        string expected
    )
    {
        var facade = $$"""
            public static class Raw
            {
                {{annotation}}
                public static int Number(string text) => throw new NotSupportedException();
            }
            """;

        await AssertPrints(
            $$"""Raw.{{read}} + ":" + Extras.{{call}}""",
            expected,
            GlobalNamedProducer,
            consumerTypes: facade
        );
    }

    [Test]
    public async Task InlineJsCode_KeepsTheGlobalItSpells() =>
        await AssertPrints(
            """Metano.Interop.Js.Code<int>("parseInt('59')") + ":" + Extras.Parse(1)""",
            "59:2",
            GlobalNamedProducer
        );

    /// <summary>
    /// An ambient (<c>[External]</c>) class is a name the runtime provides, which no
    /// declaration or import of the consumer lists.
    /// </summary>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task AmbientClassOfAnotherAssembly_KeepsTheGlobalItNames(bool declaresPackage)
    {
        var bindings = $$"""
            using Metano.Annotations;
            using Metano.Annotations.TypeScript;

            {{(declaresPackage ? "[assembly: TranspileAssembly, EmitPackage(\"pkg-b\")]" : "")}}

            namespace PkgB;

            [External, Name("localStorage")]
            public static class Storage
            {
                [Name("getItem")]
                public static string Get(string key) => throw new System.NotSupportedException();
            }
            """;

        await AssertPrints(
            """PkgB.Storage.Get("k") + ":" + Extras.Local(1)""",
            "stored k:2",
            GlobalNamedProducer,
            bindings
        );
    }

    /// <summary>
    /// A containerless ambient class spells its members as bare globals, whether the
    /// consumer declares it or an assembly that transpiles nothing does.
    /// </summary>
    [Test]
    [Arguments("double ParseFloat(string s)", "ParseFloat(\"2.5\")", "Parse(\"x\")", "2.5:99")]
    [Arguments("int ParseInt(string s)", "ParseInt(\"59\")", "Parse(1)", "59:2")]
    [Arguments("[Name(\"parseInt\")] int Number(string s)", "Number(\"59\")", "Parse(1)", "59:2")]
    [Arguments("int SetTimeout(Action run, int ms)", "SetTimeout(() => { }, 30)", "Set(1)", "30:2")]
    [Arguments("int InnerWidth", "InnerWidth", "Inner(1)", "640:2")]
    [Arguments("[Name(\"innerWidth\")] int Width", "Width", "Inner(1)", "640:2")]
    public async Task AmbientMember_KeepsTheGlobalItNames(
        string member,
        string read,
        string call,
        string expected
    )
    {
        var signature = Regex.Replace(member, @"^(\[.*\] )?", "$1public static ");

        var globals = $$"""
            [Metano.Annotations.TypeScript.External, NoContainer]
            public static class Globals
            {
                {{signature}} => throw new NotSupportedException();
            }
            """;

        var bindings = $$"""
            using System;
            using Metano.Annotations;

            namespace PkgB;

            {{globals}}
            """;

        await AssertPrints(
            $$"""PkgB.Globals.{{read}} + ":" + Extras.{{call}}""",
            expected,
            GlobalNamedProducer,
            bindings
        );

        await AssertPrints(
            $$"""Globals.{{read}} + ":" + Extras.{{call}}""",
            expected,
            GlobalNamedProducer,
            consumerTypes: globals
        );
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task ImportedType_KeepsItsModule(bool declaredByTheConsumer)
    {
        const string facade = """
            [Import("padV", "ext-lib"), Name("padV")]
            public class Pad
            {
                [Name("value")]
                public int Value => throw new NotSupportedException();
            }
            """;

        const string bindings = $$"""
            using System;
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("pkg-b")]

            namespace PkgB;

            {{facade}}
            """;

        var type = declaredByTheConsumer ? "Pad" : "PkgB.Pad";

        await AssertPrints(
            $$"""new {{type}}().Value + ":" + 21.Pad(21)""",
            "7:42",
            Producer,
            declaredByTheConsumer ? null : bindings,
            declaredByTheConsumer ? facade : ""
        );
    }

    /// <summary>
    /// A user character that marks a deferred name in the printer's text (U+E000 to
    /// U+E002) stays data: the package call and the runtime helper after it resolve.
    /// </summary>
    [Test]
    [Arguments("\\uE000")]
    [Arguments("\\uE001")]
    [Arguments("\\uE002")]
    public async Task MarkerCharacterOfALiteral_NeverStartsADeferredName(string marker)
    {
        var files = Transpile(
            Consumer(
                $$"""
                public static class Use
                {
                    public static string Run()
                    {
                        const string s = "{{marker}}";
                        const char c = '{{marker}}';
                        var n = 1;
                        var interpolated = $"{n}{{marker}}{n}";
                        var number = 1.5;

                        return s.Length + ":" + (s[0] == c) + ":" + (int)interpolated[1] + ":"
                            + Extras.Twice(21) + ":" + number.ToString("F2");
                    }
                }
                """
            ),
            Producer
        );

        var code = Convert.ToInt32(marker[2..], 16);

        await Assert.That(await Run(files, Producer)).IsEqualTo($"1:True:{code}:42:1.50");
    }

    /// <summary>The same characters inside the opaque text of a template.</summary>
    [Test]
    [Arguments("Raw.Length()")]
    [Arguments("Metano.Interop.Js.Code<int>(\"'\\uE000'.length\")")]
    public async Task MarkerCharacterOfATemplate_NeverStartsADeferredName(string read)
    {
        var files = Transpile(
            Consumer(
                $$"""
                public static class Raw
                {
                    [Emit("'\uE000'.length")]
                    public static int Length() => throw new NotSupportedException();
                }

                public static class Use
                {
                    public static string Run() => {{read}} + ":" + Extras.Twice(21);
                }
                """
            ),
            Producer
        );

        await Assert.That(await Run(files, Producer)).IsEqualTo("1:42");
    }

    /// <summary>
    /// Text copied verbatim keeps the exact value of the same characters: an escape
    /// would change <c>String.raw</c> and a regular expression's source. Node evaluates
    /// the emitted expression, since Bun's own transpiler escapes a non-ASCII
    /// character there.
    /// </summary>
    [Test]
    [Arguments("Emit", "\\uE000")]
    [Arguments("Emit", "\\uE001")]
    [Arguments("Emit", "\\uE002")]
    [Arguments("Code", "\\uE000")]
    [Arguments("Code", "\\uE001")]
    [Arguments("Code", "\\uE002")]
    public async Task MarkerCharacterOfVerbatimText_KeepsItsValue(string form, string marker)
    {
        var raw = $"String.raw`{marker}`.length + /{marker}/.source.length";
        var read = form == "Emit" ? "Raw.Length()" : $"Metano.Interop.Js.Code<int>(\"{raw}\")";

        var files = Transpile(
            Consumer(
                $$"""
                public static class Raw
                {
                    [Emit("{{raw}}")]
                    public static int Length() => throw new NotSupportedException();
                }

                public static class Use
                {
                    public static string Run()
                    {
                        var number = 1.5;

                        return {{read}} + ":" + Extras.Twice(21) + ":" + number.ToString("F2");
                    }
                }
                """
            ),
            Producer
        );

        var character = (char)Convert.ToInt32(marker[2..], 16);
        var emitted = $"String.raw`{character}`.length + /{character}/.source.length";

        await Assert.That(files["app/use.ts"]).Contains(emitted);
        await Assert.That(await EvaluateWithNode(emitted)).IsEqualTo("2");
        await Assert.That(await Run(files, Producer)).EndsWith(":42:1.50");
    }

    /// <summary>
    /// JSX text and attributes have no backslash escapes, so the same characters print
    /// there as themselves.
    /// </summary>
    [Test]
    [Arguments("\\uE000")]
    [Arguments("\\uE001")]
    [Arguments("\\uE002")]
    public async Task MarkerCharacterOfJsx_NeverStartsADeferredName(string marker)
    {
        var files = TranspileHelper.TranspileJsxWithLibrary(
            Producer,
            Consumer(
                $$"""
                public sealed record Panel : Metano.TypeScript.SolidJs.JsxComponent
                {
                    public double Number { get; init; } = 1.5;

                    public override Metano.TypeScript.SolidJs.JsxElement Render() =>
                        new Metano.TypeScript.SolidJs.Web.Html.Div
                        {
                            ClassName = "a{{marker}}",
                            Children =
                            [
                                Text("b{{marker}}"),
                                Text(Extras.Twice(21)),
                                Text(Number.ToString("F2")),
                            ],
                        };
                }
                """
            )
        );

        const string driver = """
            import { Panel } from './app/panel.tsx';

            const { class: name, children } = (Panel as any)({ number: 1.5 }).props;
            const text = children.map((child: unknown) => String(child).trim()).join(':');

            console.log(name.charCodeAt(1) + ':' + text.charCodeAt(1) + text.slice(2));
            """;

        // Bun compiles JSX to calls of this module; an element is its props here.
        var jsxRuntime = new Dictionary<string, string>
        {
            ["jsx-dev-runtime.ts"] =
                "export const jsxDEV = (tag: unknown, props: unknown) => ({ tag, props });\n",
        };

        var actual = await Support.BunTestRunner.Run(
            files,
            driver,
            ("pkg-a", TranspileHelper.Transpile(Producer)),
            ("react", jsxRuntime)
        );

        var code = Convert.ToInt32(marker[2..], 16);

        await Assert.That(files["app/panel.tsx"]).Contains($"\"a{(char)code}\"");
        await Assert.That(files["app/panel.tsx"]).Contains($">b{(char)code}");
        await Assert.That(actual).IsEqualTo($"{code}:{code}:42:1.50");
    }

    /// <summary>
    /// A runtime helper's call prints deferred, so only its import line shows the module
    /// binds the name the fast path also has.
    /// </summary>
    [Test]
    [Arguments("int int32", "(o is int)", "True", "isInt32")]
    [Arguments("int @double", "number.ToString(\"F2\")", "1.50", "formatDouble")]
    public async Task RuntimeHelperOfTheSameName_KeepsItsModule(
        string parameter,
        string read,
        string expected,
        string helper
    )
    {
        var method = helper.StartsWith("is", StringComparison.Ordinal) ? "Is" : "Format";

        var producer = $$"""
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("pkg-a")]

            namespace PkgA;

            [NoContainer]
            public static class Extras
            {
                public static int {{method}}({{parameter}}) => 2;

                public static int {{method}}(string s) => 7;
            }
            """;

        var files = Transpile(
            Consumer(
                $$"""
                public static class Use
                {
                    public static string Run()
                    {
                        object o = 1;
                        var number = 1.5;

                        return {{read}} + ":" + Extras.{{method}}(1) + ":" + (o != null);
                    }
                }
                """
            ),
            producer
        );

        await Assert
            .That(files["app/use.ts"])
            .Contains($"import {{ {helper} as {helper}$pkg }} from \"pkg-a/pkg-a\";");

        await Assert.That(await Run(files, producer)).IsEqualTo($"{expected}:2:True");
    }

    [Test]
    public async Task TypeGuardOfAnotherPackage_KeepsItsModule()
    {
        const string producer = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("pkg-a")]

            namespace PkgA;

            [NoContainer]
            public static class Extras
            {
                public static int Is(int foo) => foo * 2;

                public static int Is(string s) => 7;
            }
            """;

        const string guarded = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("pkg-b")]

            namespace PkgB;

            [PlainObject, GenerateGuard]
            public record Foo(int Id);
            """;

        var files = Transpile(
            Consumer(
                """
                public static class Use
                {
                    public static bool IsFoo(object o) => o is PkgB.Foo;

                    public static string Run() =>
                        IsFoo(new PkgB.Foo(1)) + ":" + IsFoo("text") + ":" + Extras.Is(1);
                }
                """
            ),
            producer,
            guarded
        );

        await Assert
            .That(files["app/use.ts"])
            .Contains("import { isFoo as isFoo$pkg } from \"pkg-a/pkg-a\";");

        await Assert.That(await Run(files, producer, guarded)).IsEqualTo("True:False:2");
    }

    /// <summary>One file that calls the same fast path of two packages binds each apart.</summary>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task SameFastPathOfTwoPackages_BindsEachUnderItsOwnName(bool firstPackageFirst)
    {
        const string other = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("pkg-b")]

            namespace PkgB;

            [NoContainer]
            public static class Extras
            {
                public static int Twice(int x) => x * 3;

                public static int Twice(string s) => s.Length * 3;
            }
            """;

        var consumer = Consumer(
            """
            public static class Use
            {
                public static string Run()
                {
                    Func<int, int> other = PkgB.Extras.Twice;

                    return PkgB.Extras.Twice(21) + ":" + PkgA.Extras.Twice(21) + ":" + other(1);
                }
            }
            """
        );

        var files = firstPackageFirst
            ? Transpile(consumer, Producer, other)
            : Transpile(consumer, other, Producer);

        await Assert.That(files["app/use.ts"]).Contains("import { twiceX } from \"pkg-a/pkg-a\";");

        await Assert
            .That(files["app/use.ts"])
            .Contains("import { twiceX as twiceX$pkg } from \"pkg-b/pkg-b\";");

        await Assert.That(await Run(files, Producer, other)).IsEqualTo("63:42:3");
    }

    /// <summary>
    /// The alias must be free too: a consumer may spell <c>twiceX$pkg</c> itself.
    /// </summary>
    [Test]
    public async Task AliasTheFileAlreadySpells_TakesTheNextOne()
    {
        var files = Transpile(
            Consumer(
                """
                public static class Use
                {
                    [Emit("(twiceX => twiceX)($0)")]
                    private static int Same(int x) => throw new NotSupportedException();

                    [Name("twiceX$pkg")]
                    private static int Own(int x) => Extras.Twice(Same(x)) + 1;

                    public static int Run() => Own(21);
                }
                """
            ),
            Producer
        );

        await Assert.That(files["app/use.ts"]).Contains("twiceX as twiceX$pkg2");
        await Assert.That(await Run(files, Producer)).IsEqualTo("43");
    }

    /// <summary>
    /// A consumer's cached group is transformed again when its producer renames the
    /// parameter a fast path is named after: the group's closure covers the
    /// consumer's own types, so the key folds in the referenced fast paths.
    /// </summary>
    [Test]
    [Arguments("int count", "string s", "twiceCount(21)")]
    [Arguments("int s", "string x", "twiceS(21)")]
    public async Task GroupCache_FollowsTheFastPathsOfTheProducer(
        string first,
        string second,
        string expected
    )
    {
        var cacheDir = Directory.CreateTempSubdirectory("metano-961-").FullName;

        try
        {
            TransformWithCache(cacheDir, CachedProducer("int x", "string s"));

            await Assert
                .That(TransformWithCache(cacheDir, CachedProducer(first, second)))
                .Contains(expected);
        }
        finally
        {
            Directory.Delete(cacheDir, recursive: true);
        }
    }

    /// <summary>
    /// The name a fast path binds follows the calling file alone, so a facade another
    /// file gains or loses never changes it: an incremental build, which leaves the
    /// calling file cached, matches a clean one.
    /// </summary>
    [Test]
    [Arguments(false, true)]
    [Arguments(true, false)]
    public async Task GroupCache_MatchesACleanBuild_WhenAnotherFileChangesItsFacades(
        bool facadeBefore,
        bool facadeAfter
    )
    {
        var incrementalDir = Directory.CreateTempSubdirectory("metano-961-").FullName;
        var cleanDir = Directory.CreateTempSubdirectory("metano-961-").FullName;

        try
        {
            TransformWithCache(incrementalDir, Producer, FacadeBesideUse(facadeBefore));

            var incremental = TransformWithCache(
                incrementalDir,
                Producer,
                FacadeBesideUse(facadeAfter)
            );

            var clean = TransformWithCache(cleanDir, Producer, FacadeBesideUse(facadeAfter));

            await Assert.That(incremental).IsEqualTo(clean);
            await Assert.That(clean).Contains("import { twiceX } from \"pkg-a/pkg-a\";");
        }
        finally
        {
            Directory.Delete(incrementalDir, recursive: true);
            Directory.Delete(cleanDir, recursive: true);
        }
    }

    private static string FacadeBesideUse(bool declaresFacade) =>
        $$"""
            [NoContainer]
            public static class Facade
            {
                {{(declaresFacade ? "[Import(\"twiceX\", \"ext-lib\")]" : "")}}
                public static int {{(declaresFacade ? "TwiceX" : "Plain")}}(int x) =>
                    throw new NotSupportedException();
            }

            {{CallingUse}}
            """;

    /// <summary>
    /// Transpiles <c>Use.Run() => <paramref name="expression"/></c>, runs it and asserts
    /// <paramref name="expected"/>, what .NET prints. The fast paths of
    /// <paramref name="producer"/> are imported under an alias.
    /// </summary>
    private static async Task AssertPrints(
        string expression,
        string expected,
        string producer,
        string? bindings = null,
        string consumerTypes = ""
    )
    {
        var files = Transpile(
            Consumer(
                $$"""
                {{consumerTypes}}

                public static class Use
                {
                    public static string Run() => {{expression}};
                }
                """
            ),
            bindings is null ? [producer] : [producer, bindings]
        );

        await Assert.That(files["app/use.ts"]).Contains("$pkg } from \"pkg-a/pkg-a\";");
        await Assert.That(await Run(files, producer)).IsEqualTo(expected);
    }

    private static async Task<string> EvaluateWithNode(string expression)
    {
        var start = new ProcessStartInfo("node", ["--print", expression])
        {
            RedirectStandardOutput = true,
        };

        using var process = Process.Start(start)
            ?? throw new InvalidOperationException("node did not start");

        var output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();

        return process.ExitCode == 0
            ? output.Trim()
            : throw new InvalidOperationException($"node exited with code {process.ExitCode}");
    }

    private static string CachedProducer(string first, string second) =>
        $$"""
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("pkg-a")]

            namespace PkgA;

            [NoContainer]
            public static class Extras
            {
                public static int Twice({{first}}) => 1;

                public static int Twice({{second}}) => 2;
            }
            """;

    private static string Consumer(string types) =>
        $$"""
            using System;
            using System.Linq;
            using Metano.Annotations;
            using PkgA;

            [assembly: TranspileAssembly]

            namespace App;

            {{types}}
            """;

    private static CSharpCompilation CompileConsumer(string consumer, params string[] libraries) =>
        TranspileHelper.CompileConsumer(
            consumer,
            libraries
                .Select((source, index) => TranspileHelper.CompileLibrary(source, $"Lib{index}"))
                .ToArray()
        );

    private static Dictionary<string, string> Transpile(string consumer, params string[] libraries)
    {
        var compilation = CompileConsumer(consumer, libraries);
        var (ir, transformer) = TranspileHelper.NewTransformerWithIr(compilation);
        var printer = new Printer(moduleSpecifiers: transformer.ModuleSpecifiers);

        var files = transformer
            .TransformAll()
            .ToDictionary(file => file.FileName, file => printer.Print(file));

        var errors = ir
            .Diagnostics.Concat(transformer.Diagnostics)
            .Where(diagnostic => diagnostic.Severity == MetanoDiagnosticSeverity.Error)
            .ToList();

        return errors.Count == 0
            ? files
            : throw new InvalidOperationException(string.Join("\n", errors));
    }

    /// <summary>
    /// Runs <c>Use.Run()</c> against the packages <paramref name="producers"/> emit
    /// (<c>pkg-a</c>, then <c>pkg-b</c>) and <c>ext-lib</c>.
    /// </summary>
    private static Task<string> Run(
        IReadOnlyDictionary<string, string> files,
        params string[] producers
    )
    {
        const string driver = """
            import { Use } from './app/use.ts';

            Object.defineProperty(globalThis, 'localStorage', {
              configurable: true,
              value: { getItem: (key: string) => 'stored ' + key },
            });

            Object.assign(globalThis, { innerWidth: 640, setTimeout: (_: unknown, ms: number) => ms });

            console.log(String(Use.run()));
            """;

        var packages = producers
            .Zip(["pkg-a", "pkg-b"], (source, name) => (name, TranspileHelper.Transpile(source)))
            .Select(package => (package.name, (IReadOnlyDictionary<string, string>)package.Item2));

        return Support.BunTestRunner.Run(files, driver, [.. packages, ("ext-lib", ExtLib)]);
    }

    /// <summary>
    /// Transforms a consumer of <paramref name="producer"/> with the per-group cache in
    /// <paramref name="cacheDir"/>, writes the files there the way the host would, and
    /// returns <c>app/use.ts</c> as written.
    /// </summary>
    private static string TransformWithCache(
        string cacheDir,
        string producer,
        string consumerTypes = CallingUse
    )
    {
        var compilation = CompileConsumer(Consumer(consumerTypes), producer);

        var (ir, _) = TranspileHelper.NewTransformerWithIr(compilation);
        var printer = new Printer();

        var transformer = new TypeTransformer(ir, compilation)
        {
            CacheOutputDir = cacheDir,
            CacheConfigurationFingerprint = "fp",
        };

        foreach (var file in transformer.TransformAll())
        {
            var path = Path.Combine(cacheDir, file.FileName);

            var content = transformer.CachedFileContents.TryGetValue(file.FileName, out var cached)
                ? cached
                : printer.Print(file);

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
        }

        return File.ReadAllText(Path.Combine(cacheDir, "app", "use.ts"));
    }
}
