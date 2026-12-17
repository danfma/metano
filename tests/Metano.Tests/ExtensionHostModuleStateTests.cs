using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// Static fields and auto-properties of an extension container, a static class
/// TypeScript emits as a module of functions (FR-032), become module variables
/// the same way a containerless class's do: the module declares and exports
/// them, and other files import and read them as bare identifiers. Whatever a
/// module cannot keep reports MS0001, as for a containerless class (#859).
/// </summary>
public class ExtensionHostModuleStateTests
{
    private const string Host = """
        [Transpile]
        public static class Host
        {
            public const int Base = 3;
            public static readonly string Label = "h";
            public static int Hits = 7;
            public static int Step { get; set; } = 2;

            public static int Twice(this int x) => x * 2;

            public static void Hit() => Hits += Step;
        }
        """;

    private const string Reader = """

        [Transpile]
        public class Reader
        {
            public static int Read() =>
                Host.Hits + Host.Step + Host.Base + 1.Twice() + Host.Label.Length;
        }
        """;

    private const string Counter = """
        [Transpile]
        public sealed class Counter(int value)
        {
            public int Value { get; } = value;
        }

        """;

    /// <summary>
    /// The statics of an extension host whose members are declared in a C# 14
    /// <c>extension(Counter c)</c> block (#805).
    /// </summary>
    private const string BlockHost =
        Counter
        + """
            [Transpile]
            public static class CounterExtensions
            {
                private static int _calls;
                private static readonly int _seed = Compute();
                private const int Step = 10;
                private static int Last { get; set; }
                public static int Hits = 7;
                public static readonly string Label = "h";
                public const int Max = 9;

                private static int Compute() => 100;

                extension(Counter c)
                {
                    public int Bump() => ++_calls + c.Value;

                    public int Seeded => _seed + _calls;

                    public int Tracked
                    {
                        get => Last + _calls;
                        set
                        {
                            _calls += Step;
                            Last = value;
                        }
                    }

                    public static int Total => _calls;

                    public static void Reset() => _calls = 0;

                    public static Counter operator +(Counter a, Counter b)
                    {
                        _calls++;

                        return new Counter(a.Value + b.Value);
                    }
                }
            }

            [Transpile]
            public static class Use
            {
                public static string Run()
                {
                    var a = new Counter(1);
                    var seeded = a.Seeded;
                    var bumped = a.Bump();
                    a.Tracked = 5;
                    var tracked = a.Tracked;
                    var sum = (a + a).Value;
                    var total = Counter.Total;
                    Counter.Reset();
                    var after = Counter.Total;

                    return $"{seeded}:{bumped}:{tracked}:{sum}:{total}:{after}:{a.Bump()}";
                }
            }
            """;

    private const string UseDriver = """
        import { Use } from './use.ts';

        console.log(`${Use.run()}`);
        """;

    [Test]
    public async Task StaticFieldsAndAutoProperties_EmitModuleVariables()
    {
        var files = TranspileHelper.Transpile(Host);

        var host = files["host.ts"];
        await Assert.That(host).Contains("export const Base: number = 3;");
        await Assert.That(host).Contains("export const label: string = \"h\";");
        await Assert.That(host).Contains("export let hits: number = 7;");
        await Assert.That(host).Contains("export let step: number = 2;");
        await Assert.That(host).Contains("hits = (hits + step) | 0;");
        await Assert.That(host).DoesNotContain("export class Host");
    }

    [Test]
    public async Task ReadFromAnotherFile_ImportsAndFlattens()
    {
        var files = TranspileHelper.Transpile(Host + Reader);

        var reader = files["reader.ts"];

        await Assert
            .That(reader)
            .Contains("import { Base, hits, label, step, twice } from \"./host.js\";");

        await Assert
            .That(reader)
            .Contains("return (hits + step + Base + twice(1) + label.length) | 0;");

        await Assert.That(reader).DoesNotContain("Host.hits");

        await Assert
            .That(files["index.ts"])
            .Contains("export { Base, hit, hits, label, step, twice } from \"./host.js\";");
    }

    [Test]
    public async Task UsingStaticRead_ImportsAndFlattens()
    {
        var files = TranspileHelper.Transpile(
            "using static Host;\n"
                + Host
                + """

                [Transpile]
                public class Reader
                {
                    public static int Read() => Hits + Step;
                }
                """
        );

        var reader = files["reader.ts"];
        await Assert.That(reader).Contains("import { hits, step } from \"./host.js\";");
        await Assert.That(reader).Contains("return (hits + step) | 0;");
    }

    [Test]
    public async Task Output_TypeChecksUnderStrict()
    {
        await AssertTypeChecks(TranspileHelper.Transpile(Host + Reader));
    }

    [Test]
    public async Task ModuleState_KeepsTheCSharpValues()
    {
        var files = TranspileHelper.Transpile(Host + Reader);

        var driver = """
            import { Reader } from './reader.ts';
            import { hit } from './host.ts';

            const before = Reader.read();
            hit();
            console.log(`${before}:${Reader.read()}`);
            """;

        // 7 + 2 + 3 + 2 + 1 = 15, then Hits becomes 9.
        await Assert.That(await Support.BunTestRunner.Run(files, driver)).IsEqualTo("15:17");
    }

    [Test]
    public async Task PrivateField_StaysModuleLocal()
    {
        var files = TranspileHelper.Transpile(
            """
            [Transpile]
            public static class Host
            {
                private static int Seed = 3;

                public static int Scale(this int x) => x * Seed;
            }
            """
        );

        await Assert.That(files["host.ts"]).Contains("let seed: number = 3;");
        await Assert.That(files["host.ts"]).DoesNotContain("export let seed");
        await Assert.That(files["index.ts"]).DoesNotContain("seed");
    }

    [Test]
    public async Task ReservedWordField_IsEscapedAtBothSites()
    {
        var files = TranspileHelper.Transpile(
            """
            [Transpile]
            public static class Host
            {
                public static int Default = 1;

                public static int Twice(this int x) => x * 2;
            }

            [Transpile]
            public class Reader
            {
                public static int Read() => Host.Default;
            }
            """
        );

        await Assert.That(files["host.ts"]).Contains("export let default_: number = 1;");
        await Assert.That(files["reader.ts"]).Contains("return default_;");
    }

    [Test]
    public async Task ImportedHolder_KeepsQualifiedRead()
    {
        var files = TranspileHelper.Transpile(
            """
            [Transpile, Import("Host", "acme-host")]
            public static class Host
            {
                public static int Hits = 7;

                public static int Twice(this int x) => x * 2;
            }

            [Transpile]
            public class Reader
            {
                public static int Read() => Host.Hits;
            }
            """
        );

        await Assert.That(files["reader.ts"]).Contains("return Host.hits;");
        await Assert.That(files.Keys).DoesNotContain("host.ts");
    }

    [Test]
    public async Task Dart_KeepsTheHostClass()
    {
        var (files, _) = DartTranspileHelper.Transpile(Host + Reader);

        var dart = string.Join("\n", files.Values);
        await Assert.That(dart).Contains("class Host");
        await Assert.That(dart).Contains("Host.hits");
    }

    [Test]
    public async Task CrossPackageRead_ImportsFromPackage()
    {
        var library = """
            [assembly: TranspileAssembly]
            [assembly: EmitPackage("@scope/lib")]

            namespace MyLib.Text;

            public static class Strings
            {
                public static readonly string Separator = ", ";

                public static string Join(this string a, string b) => a + Separator + b;
            }
            """;

        var consumer = """
            [assembly: TranspileAssembly]

            namespace App;

            public class Joiner
            {
                public string Read() => MyLib.Text.Strings.Separator;
            }
            """;

        var output = TranspileHelper.TranspileWithLibrary(library, consumer)["app/joiner.ts"];

        await Assert.That(output).Contains("import { separator } from \"@scope/lib/my-lib/text\";");

        await Assert.That(output).Contains("return separator;");
    }

    [Test]
    public async Task WriteFromAnotherFile_ReportsUnsupported()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Host
                + """

                [Transpile]
                public class Clicker
                {
                    public void Click() => Host.Hits++;
                }
                """
        );

        var rejected = UnsupportedFeatures(diagnostics);
        await Assert.That(rejected.Count).IsEqualTo(1);
        await Assert.That(rejected[0].Message).Contains("assigned outside the file");
    }

    [Test]
    public async Task ParameterShadowingModuleVariable_ReportsUnsupported()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile]
            public static class Host
            {
                public static int Hits = 7;

                public static int Add(this int hits) => hits + Hits;
            }
            """
        );

        var rejected = UnsupportedFeatures(diagnostics);
        await Assert.That(rejected.Count).IsEqualTo(1);
        await Assert.That(rejected[0].Message).Contains("'hits'");
    }

    [Test]
    public async Task StaticConstructor_ReportsUnsupported()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile]
            public static class Host
            {
                public static readonly int Computed;

                static Host()
                {
                    Computed = 42;
                }

                public static int Twice(this int x) => x * 2;
            }
            """
        );

        var rejected = UnsupportedFeatures(diagnostics);
        await Assert.That(rejected.Count).IsEqualTo(1);
        await Assert.That(rejected[0].Message).Contains("static constructor");
    }

    [Test]
    public async Task ComputedStaticProperty_ReportsUnsupported()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile]
            public static class Host
            {
                public static int Hits = 7;
                public static int Doubled => Hits * 2;

                public static int Twice(this int x) => x * 2;
            }
            """
        );

        var rejected = UnsupportedFeatures(diagnostics);
        await Assert.That(rejected.Count).IsEqualTo(1);
        await Assert.That(rejected[0].Message).Contains("'Host.Doubled'");
        await Assert.That(files["host.ts"]).DoesNotContain("let doubled");
    }

    [Test]
    public async Task VariableClashingWithContainerlessExport_ReportsNameClash()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Host
                + """

                [Transpile, NoContainer]
                public static class Limits
                {
                    public static int Hits;
                }
                """
        );

        await Assert
            .That(
                diagnostics.Any(d =>
                    d.Code == DiagnosticCodes.NoContainerFactoryNameClash
                    && d.Message.Contains("'hits'")
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task ExtensionBlock_PrivateStatics_StayModuleLocal()
    {
        var files = TranspileHelper.Transpile(BlockHost);

        var host = files["counter-extensions.ts"];
        await Assert.That(host).Contains("let _calls: number = 0;");
        await Assert.That(host).Contains("const _seed: number = compute();");
        await Assert.That(host).Contains("const Step: number = 10;");
        await Assert.That(host).Contains("let last: number = 0;");
        await Assert.That(host).DoesNotContain("export let _calls");
        await Assert.That(host).DoesNotContain("export const _seed");
        await Assert.That(host).DoesNotContain("export const Step");
        await Assert.That(host).DoesNotContain("export let last");
        await Assert.That(host).Contains("export let hits: number = 7;");
        await Assert.That(host).Contains("export const label: string = \"h\";");
        await Assert.That(host).Contains("export const Max: number = 9;");
        await Assert.That(host).DoesNotContain("export class CounterExtensions");

        await Assert
            .That(files["index.ts"])
            .Contains(
                "export { __add$Counter, bump, hits, label, Max, reset, seeded$get, total$get, "
                    + "tracked$get, tracked$set } from \"./counter-extensions.js\";"
            );
    }

    /// <summary>
    /// The expected text is what the same program prints on .NET: <c>Seeded</c>,
    /// <c>Bump</c>, <c>Tracked</c>, the sum, <c>Total</c> before and after
    /// <c>Reset</c>, and a last <c>Bump</c>.
    /// </summary>
    [Test]
    public async Task ExtensionBlock_ModuleState_TypeChecksAndRunsAsInCSharp()
    {
        var files = TranspileHelper.Transpile(BlockHost);

        await AssertTypeChecks(files);

        await Assert
            .That(await Support.BunTestRunner.Run(files, UseDriver))
            .IsEqualTo("100:2:16:2:12:0:2");
    }

    [Test]
    public async Task ExtensionBlock_NonPublicMembers_AreEmittedAndOnlyPrivateOnesStayLocal()
    {
        var files = TranspileHelper.Transpile(
            Counter
                + """
                [Transpile]
                public static class Hidden
                {
                    private static int _calls;

                    extension(Counter c)
                    {
                        public int ReadAll() =>
                            c.Next() + c.Doubled + c[1] + Counter.Peek() + Counter.Grand;

                        private int Next() => ++_calls;

                        private int Doubled => _calls * 2;

                        private int this[int i] => _calls + i;

                        private static int Peek() => _calls;

                        internal static int Grand => _calls + 100;
                    }
                }

                [Transpile]
                public static class Use
                {
                    public static int Run() => new Counter(1).ReadAll();
                }
                """
        );

        var host = files["hidden.ts"];
        await Assert.That(host).Contains("function next(c: Counter): number {");
        await Assert.That(host).Contains("function doubled$get(c: Counter): number {");
        await Assert.That(host).Contains("function item$get(c: Counter, i: number): number {");
        await Assert.That(host).Contains("function peek(): number {");
        await Assert.That(host).DoesNotContain("export function next(");
        await Assert.That(host).DoesNotContain("export function doubled$get(");
        await Assert.That(host).DoesNotContain("export function item$get(");
        await Assert.That(host).DoesNotContain("export function peek(");
        await Assert.That(host).Contains("export function grand$get(): number {");

        await Assert
            .That(files["index.ts"])
            .Contains("export { grand$get, readAll } from \"./hidden.js\";");

        await AssertTypeChecks(files);
        await Assert.That(await Support.BunTestRunner.Run(files, UseDriver)).IsEqualTo("107");
    }

    [Test]
    public async Task GenericExtensionBlock_LiftedFunctions_DeclareTheBlockTypeParameters()
    {
        var files = TranspileHelper.Transpile(
            """
            [Transpile]
            public sealed class Box<T>(T value)
            {
                public T Value { get; } = value;
            }

            [Transpile]
            public static class BoxExtensions
            {
                private static int _made;

                extension<T>(Box<T> box)
                {
                    public T Peek
                    {
                        get
                        {
                            _made++;

                            return box.Value;
                        }
                    }

                    public static Box<T> Make(T value)
                    {
                        _made++;

                        return new Box<T>(value);
                    }

                    public static int Total => _made;
                }
            }

            [Transpile]
            public static class Use
            {
                public static string Run()
                {
                    var box = new Box<int>(4);

                    return $"{box.Peek}:{Box<int>.Make(5).Value}:{Box<int>.Total}";
                }
            }
            """
        );

        var host = files["box-extensions.ts"];
        await Assert.That(host).Contains("export function peek$get<T>(box: Box<T>): T {");
        await Assert.That(host).Contains("export function make<T>(value: T): Box<T> {");

        await AssertTypeChecks(files);
        await Assert.That(await Support.BunTestRunner.Run(files, UseDriver)).IsEqualTo("4:5:2");
    }

    /// <summary>
    /// A static member of a generic block has no receiver argument for
    /// TypeScript to infer the block's type parameter from, so the call states it.
    /// </summary>
    [Test]
    public async Task GenericExtensionBlock_StaticMembersReturningTheBlockType_StateItAtTheCall()
    {
        var files = TranspileHelper.Transpile(
            """
            using System.Collections.Generic;

            [Transpile]
            public sealed class Item(int size)
            {
                public int Size { get; } = size;
            }

            [Transpile]
            public sealed class Box<T>(T value)
            {
                public T Value { get; } = value;
            }

            [Transpile]
            public static class BoxExtensions
            {
                private static int _writes;

                extension<T>(Box<T>)
                {
                    public static List<T> Empty => new List<T>();

                    public static List<T> Fresh() => new List<T>();

                    public static List<T>? Cache
                    {
                        get => null;
                        set => _writes++;
                    }
                }
            }

            [Transpile]
            public static class Use
            {
                public static int Run()
                {
                    var read = Box<Item>.Empty;
                    var called = Box<Item>.Fresh();
                    var stored = Box<Item>.Cache ??= new List<Item>();
                    read.Add(new Item(1));
                    called.Add(new Item(2));
                    stored.Add(new Item(4));

                    return read[0].Size + called[0].Size + stored[0].Size;
                }
            }
            """
        );

        var use = files["use.ts"];
        await Assert.That(use).Contains("empty$get<Item>()");
        await Assert.That(use).Contains("fresh<Item>()");
        await Assert.That(use).Contains("cache$get<Item>()");

        await AssertTypeChecks(files);
        await Assert.That(await Support.BunTestRunner.Run(files, UseDriver)).IsEqualTo("7");
    }

    [Test]
    public async Task ExtensionBlock_StaticConstructor_ReportsUnsupported()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Counter
                + """
                [Transpile]
                public static class Host
                {
                    private static readonly int _seed;

                    static Host()
                    {
                        _seed = 42;
                    }

                    extension(Counter c)
                    {
                        public int Seeded() => _seed;
                    }
                }
                """
        );

        var rejected = UnsupportedFeatures(diagnostics);
        await Assert.That(rejected.Count).IsEqualTo(1);
        await Assert.That(rejected[0].Message).Contains("static constructor");
    }

    [Test]
    [Arguments("c", "public int Add(int hits) => hits + Hits;")]
    [Arguments("hits", "public int Add() => hits.Value + Hits;")]
    [Arguments("c", "public int Add() { var hits = 1; return hits + Hits; }")]
    [Arguments("c", "public int Spot { get => 0; set => Value = value; }")]
    [Arguments("c", "public int this[int hits] => hits + Hits;")]
    [Arguments("c", "public static int Add(int hits) => hits + Hits;")]
    [Arguments("c", "public static int operator *(Counter hits, Counter b) => Hits + b.Value;")]
    public async Task ExtensionBlock_LocalShadowingModuleVariable_ReportsUnsupported(
        string receiver,
        string member
    )
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            ShadowingHost(receiver, member)
        );

        var rejected = UnsupportedFeatures(diagnostics);
        await Assert.That(rejected.Count).IsEqualTo(1);
        await Assert.That(rejected[0].Message).Contains("shadows here");
    }

    /// <summary>A static block member gets no receiver parameter, so nothing shadows.</summary>
    [Test]
    public async Task ExtensionBlock_StaticMember_IsNotShadowedByTheReceiverName()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            ShadowingHost("hits", "public static int Read() => Hits;")
        );

        await Assert.That(UnsupportedFeatures(diagnostics)).IsEmpty();
        await Assert.That(files["host.ts"]).Contains("return hits;");
    }

    [Test]
    [Arguments("public static int Read() => Apply(() => Hits);")]
    [Arguments("public static int Read() { int Get() => Hits; return Get(); }")]
    public async Task ExtensionBlock_LambdaInAStaticMember_IsNotShadowedByTheReceiverName(
        string member
    )
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            ShadowingHost("hits", member)
        );

        await Assert.That(UnsupportedFeatures(diagnostics)).IsEmpty();
    }

    [Test]
    [Arguments("public int Read() => Apply(static () => Hits);")]
    [Arguments("public int Read() { static int Get() => Hits; return Get(); }")]
    public async Task ExtensionBlock_StaticLambdaInAnInstanceMember_IsShadowedByTheReceiverName(
        string member
    )
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            ShadowingHost("hits", member)
        );

        var rejected = UnsupportedFeatures(diagnostics);
        await Assert.That(rejected.Count).IsEqualTo(1);
        await Assert.That(rejected[0].Message).Contains("shadows here");
    }

    [Test]
    public async Task ExtensionBlock_UnnamedPrivateSiblingIndexers_ReportUnsupported()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Counter
                + """
                [Transpile]
                public static class Host
                {
                    extension(Counter c)
                    {
                        private int this[int i] => i;
                    }

                    extension(Counter c)
                    {
                        internal int this[string k] => 0;
                    }
                }
                """
        );

        var rejected = UnsupportedFeatures(diagnostics);

        // One per indexer, then the error for the two functions of one name.
        await Assert
            .That(rejected.Count(d => d.Message.Contains("shares its helper name")))
            .IsEqualTo(2);

        await Assert
            .That(rejected.Count(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEqualTo(1);
    }

    [Test]
    public async Task ExtensionBlock_IndexerOfANestedClass_IsNotASiblingOfTheBlockIndexer()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Counter
                + """
                [Transpile]
                public static class Host
                {
                    extension(Counter c)
                    {
                        public int this[int i] => i;
                    }

                    private sealed class Table
                    {
                        public int this[int i] => i;
                    }
                }
                """
        );

        await Assert
            .That(diagnostics.Where(d => d.Message.Contains("shares its helper name")))
            .IsEmpty();
    }

    [Test]
    public async Task ExtensionBlock_MethodNamedAsAModuleVariableOfItsHost_ReportsUnsupported()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Counter
                + """
                [Transpile]
                public static class Host
                {
                    private static int reset;

                    extension(Counter c)
                    {
                        public static void Reset() => reset = 0;
                    }
                }
                """
        );

        var rejected = UnsupportedFeatures(diagnostics);
        await Assert.That(rejected.Count).IsEqualTo(1);
        await Assert.That(rejected[0].Message).Contains("emitted under the same name");
    }

    [Test]
    public async Task ExtensionBlock_WriteFromAnotherHost_ReportsUnsupported()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Counter
                + """
                [Transpile]
                public static class Other
                {
                    public static int Hits;

                    public static int Twice(this int x) => x * 2;
                }

                [Transpile]
                public static class Host
                {
                    extension(Counter c)
                    {
                        public void Poke() => Other.Hits = 3;
                    }
                }
                """
        );

        var rejected = UnsupportedFeatures(diagnostics);
        await Assert.That(rejected.Count).IsEqualTo(1);
        await Assert.That(rejected[0].Message).Contains("assigned outside the file");
    }

    [Test]
    public async Task ExtensionBlock_FunctionClashingWithAModuleVariable_ReportsNameClash()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Counter
                + """
                [Transpile]
                public static class Host
                {
                    public static int Reset;

                    public static int Twice(this int x) => x * 2;
                }

                [Transpile]
                public static class Other
                {
                    extension(Counter c)
                    {
                        public static void Reset() { }
                    }
                }
                """
        );

        await Assert
            .That(
                diagnostics.Any(d =>
                    d.Code == DiagnosticCodes.NoContainerFactoryNameClash
                    && d.Message.Contains("'reset'")
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task ExtensionBlock_IgnoredMember_IsNotEmittedAndAReferenceReports()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Counter
                + """
                [Transpile]
                public static class Host
                {
                    extension(Counter c)
                    {
                        [Ignore]
                        public int Skipped => 2;

                        [Ignore]
                        public static int Gone() => 3;

                        public int Kept => 1;
                    }
                }

                [Transpile]
                public static class Use
                {
                    public static int Run(Counter a) => a.Skipped + Counter.Gone();
                }
                """
        );

        await Assert.That(files["host.ts"]).Contains("export function kept$get(c: Counter)");
        await Assert.That(files["host.ts"]).DoesNotContain("function skipped$get(");
        await Assert.That(files["host.ts"]).DoesNotContain("function gone(");

        var referenced = IgnoredReferenceMessages(diagnostics);

        await Assert.That(referenced.Count).IsEqualTo(2);
        await Assert.That(referenced.Any(message => message.Contains("Skipped"))).IsTrue();
        await Assert.That(referenced.Any(message => message.Contains("Gone"))).IsTrue();
    }

    [Test]
    [Arguments("[Ignore]", "Host")]
    [Arguments("[Ignore]", "Caller")]
    [Arguments("[Ignore(TargetLanguage.TypeScript)]", "Host")]
    [Arguments("[Ignore(TargetLanguage.TypeScript)]", "Caller")]
    public async Task ExtensionBlock_BodyReferencingAnIgnoredBlockMember_Reports(
        string ignore,
        string callingHost
    )
    {
        const string callers = """
            extension(Counter c)
            {
                public int ReadAll() => c.Skipped + Counter.Gone() + c[1];

                public void Write() => c.Skipped = 1;
            }
            """;

        // A second part of the same host cannot repeat the attribute.
        var callerAttribute = callingHost == "Host" ? "" : "[Transpile]";

        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Counter
                + $$"""
                [Transpile]
                public static partial class Host
                {
                    extension(Counter c)
                    {
                        {{ignore}}
                        public int Skipped { get => 0; set { } }

                        {{ignore}}
                        public static int Gone() => 3;

                        {{ignore}}
                        public int this[int i] => i;
                    }
                }

                {{callerAttribute}}
                public static partial class {{callingHost}}
                {
                    {{callers}}
                }
                """
        );

        var referenced = IgnoredReferenceMessages(diagnostics);

        await Assert
            .That(referenced.Select(QuotedSymbol).Order())
            .IsEquivalentTo(["Host.Gone", "Host.Skipped", "Host.Skipped", "Host.this[]"]);
    }

    /// <summary>An element access spells no member name, yet calls the indexer.</summary>
    [Test]
    [Arguments("return c[1];")]
    [Arguments("return c?[1] ?? 0;")]
    [Arguments("c[1] = 2; return 0;")]
    [Arguments("c[1] += 2; return 0;")]
    [Arguments("return new Counter(1) { [1] = 2 }.Value;")]
    public async Task IgnoredBlockIndexer_AccessFromARegularClass_Reports(string body)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Counter
                + $$"""
                [Transpile]
                public static class Host
                {
                    extension(Counter c)
                    {
                        [Ignore]
                        public int this[int i] { get => i; set { } }
                    }
                }

                [Transpile]
                public static class Use
                {
                    public static int Run()
                    {
                        var c = new Counter(1);
                        {{body}}
                    }
                }
                """
        );

        var referenced = IgnoredReferenceMessages(diagnostics);

        await Assert.That(referenced.Count).IsEqualTo(1);
        await Assert.That(referenced[0]).Contains("'Host.this[]'");
    }

    [Test]
    [Arguments("[Ignore]")]
    [Arguments("[Ignore(TargetLanguage.TypeScript)]")]
    public async Task ExtensionBlock_IgnoredMemberReferencingAnIgnoredMember_DoesNotReport(
        string ignore
    )
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Counter
                + $$"""
                [Transpile]
                public static class Host
                {
                    extension(Counter c)
                    {
                        {{ignore}}
                        public static int Gone() => 3;

                        {{ignore}}
                        public int Skipped => Counter.Gone();

                        {{ignore}}
                        public int Spot
                        {
                            get { return c.Skipped; }
                            set { _ = c.Skipped; }
                        }

                        {{ignore}}
                        public int this[int i] => c.Spot + c.Skipped;

                        {{ignore}}
                        public int Twice() => c[1] * 2;

                        public int Kept => 1;
                    }
                }
                """
        );

        await Assert.That(IgnoredReferenceMessages(diagnostics)).IsEmpty();
    }

    [Test]
    public async Task ExtensionBlock_MemberIgnoredForAnotherTarget_IsReferencedFreely()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Counter
                + """
                [Transpile]
                public static class Host
                {
                    extension(Counter c)
                    {
                        [Ignore(TargetLanguage.Dart)]
                        public int this[int i] => c.Value + i;

                        public int Read() => c[1];
                    }
                }

                [Transpile]
                public static class Use
                {
                    public static int Run() => new Counter(1).Read();
                }
                """
        );

        await Assert.That(IgnoredReferenceMessages(diagnostics)).IsEmpty();
        await AssertTypeChecks(files);
        await Assert.That(await Support.BunTestRunner.Run(files, UseDriver)).IsEqualTo("2");
    }

    /// <summary>
    /// A block's type parameters are declared by the functions its members lift
    /// to, so their constraints are emitted only when a member is.
    /// </summary>
    [Test]
    [Arguments("public int Sides() => 0;", 1)]
    [Arguments("[Ignore] public int Sides() => 0;", 0)]
    public async Task ExtensionBlock_IgnoredTypeConstraint_ReportsWhenAMemberIsEmitted(
        string member,
        int expected
    )
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [Ignore]
            public interface IShape;

            [Transpile]
            public static class Host
            {
                extension<T>(T shape)
                    where T : IShape
                {
                    {{member}}
                }
            }
            """
        );

        await Assert.That(IgnoredReferenceMessages(diagnostics).Count).IsEqualTo(expected);
    }

    [Test]
    public async Task ExtensionBlock_ConstraintOnAnInternalType_PullsTheTypeIntoTheOutput()
    {
        var files = TranspileHelper.Transpile(
            """
            [assembly: TranspileAssembly]

            internal interface IShape;

            [Transpile]
            internal static class Host
            {
                extension<T>(T shape)
                    where T : IShape
                {
                    public int Sides() => 0;
                }
            }
            """
        );

        await Assert.That(files.Keys).Contains("i-shape.ts");
    }

    /// <summary>The receiver is the first parameter of every instance function.</summary>
    [Test]
    [Arguments("public int Zero() => 0;", 1)]
    [Arguments("public int Zero => 0;", 1)]
    [Arguments("public static int Zero() => 0;", 0)]
    [Arguments("[Ignore] public int Zero() => 0;", 0)]
    public async Task ExtensionBlock_IgnoredReceiverType_ReportsWhenItIsEmitted(
        string member,
        int expected
    )
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [Ignore]
            public sealed class Secret;

            [Transpile]
            public static class Host
            {
                extension(Secret s)
                {
                    {{member}}
                }
            }
            """
        );

        await Assert.That(IgnoredReferenceMessages(diagnostics).Count).IsEqualTo(expected);
    }

    [Test]
    public async Task ExtensionBlock_InternalReceiverType_PullsTheTypeIntoTheOutput()
    {
        var files = TranspileHelper.Transpile(
            """
            [assembly: TranspileAssembly]

            internal sealed class Hidden;

            [Transpile]
            internal static class Host
            {
                extension(Hidden h)
                {
                    public int Zero() => 0;
                }
            }
            """
        );

        await Assert.That(files.Keys).Contains("hidden.ts");
        await AssertTypeChecks(files);
    }

    /// <summary>
    /// The operator reports MS0001 and lowers to no function, so nothing its
    /// body references reaches the output.
    /// </summary>
    [Test]
    public async Task ExtensionBlock_OperatorThatIsNotLowered_IsNotPoliced()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            Counter
                + """
                [Transpile]
                public static class Host
                {
                    [Ignore]
                    public static void Gone() { }

                    extension(Counter c)
                    {
                        public void operator +=(int x) => Gone();

                        public int Kept => 1;
                    }
                }
                """
        );

        await Assert.That(UnsupportedFeatures(diagnostics)).IsNotEmpty();
        await Assert.That(IgnoredReferenceMessages(diagnostics)).IsEmpty();
    }

    /// <summary>
    /// Whether a block operator is lowered depends on whether its class is
    /// emitted, which for a reached internal class is what the walk that finds
    /// reached classes is still computing.
    /// </summary>
    [Test]
    public async Task ExtensionBlock_OperatorInAReachedInternalClass_Transpiles()
    {
        var files = TranspileHelper.Transpile(
            """
            [assembly: TranspileAssembly]

            public sealed class Counter;

            internal static class Host
            {
                extension(Counter c)
                {
                    public int One() => 1;

                    public static Counter operator +(Counter a, Counter b) => a;
                }
            }

            public static class Use
            {
                public static int Run() => new Counter().One();
            }
            """
        );

        await Assert.That(files.Keys).Contains("host.ts");
    }

    [Test]
    public async Task IgnoredIndexerOfAClass_Access_Reports()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile]
            public sealed class Table
            {
                [Ignore]
                public int this[int i] => i;
            }

            [Transpile]
            public static class Use
            {
                public static int Run() => new Table()[1];
            }
            """
        );

        var referenced = IgnoredReferenceMessages(diagnostics);

        await Assert.That(referenced.Count).IsEqualTo(1);
        await Assert.That(referenced[0]).Contains("'Table.this[]'");
    }

    [Test]
    public async Task Dart_KeepsTheBlockHostClass()
    {
        var (files, _) = DartTranspileHelper.Transpile(BlockHost);

        var dart = string.Join("\n", files.Values);
        await Assert.That(dart).Contains("class CounterExtensions");
    }

    private static string ShadowingHost(string receiver, string member) =>
        "using System;\n"
        + Counter
        + $$"""
            [Transpile]
            public static class Host
            {
                public static int Hits = 7;
                public static int Value;

                private static int Apply(Func<int> read) => read();

                extension(Counter {{receiver}})
                {
                    {{member}}
                }
            }
            """;

    private static async Task AssertTypeChecks(IReadOnlyDictionary<string, string> files)
    {
        var (exitCode, errors) = await Support.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        await Assert.That(errors).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    private static List<string> IgnoredReferenceMessages(
        IEnumerable<MetanoDiagnostic> diagnostics
    ) =>
        diagnostics
            .Where(d => d.Code == DiagnosticCodes.IgnoreReferencedByTranspiledCode)
            .Select(d => d.Message)
            .ToList();

    /// <summary>The symbol an <c>MS0013</c> message names, its first quoted part.</summary>
    private static string QuotedSymbol(string message) => message.Split('\'')[1];

    private static List<MetanoDiagnostic> UnsupportedFeatures(
        IEnumerable<MetanoDiagnostic> diagnostics
    ) => diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature).ToList();
}
