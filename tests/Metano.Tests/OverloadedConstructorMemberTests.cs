namespace Metano.Tests;

/// <summary>
/// A class whose constructors lower through the overload dispatcher declares
/// every property it assigns, calls <c>super()</c> in each branch that reaches
/// an implicit base constructor, and matches an omitted optional argument by
/// arity (#280, #283).
/// </summary>
public class OverloadedConstructorMemberTests
{
    private const string Source = """
        [Transpile, EmitInFile("probes")]
        public class Coded
        {
            public Coded() : this(0) { }

            public Coded(int code) { Code = code; }

            public int Code { get; }
        }

        [Transpile, EmitInFile("probes")]
        public class Labeled
        {
            public Labeled() : this(0) { }

            public Labeled(int code) : this(code, "x") { }

            public Labeled(int code, string label) { Code = code; Label = label; }

            public int Code { get; }

            public string Label { get; }
        }

        [Transpile, EmitInFile("probes")]
        public static class Log
        {
            public static string Text = "";

            public static int Mark(string step, int value) { Text += step; return value; }
        }

        [Transpile, EmitInFile("probes")]
        public class Init
        {
            public int First = Log.Mark("f", 1);

            public Init() : this(0) { Log.Mark("x", 0); }

            public Init(int seed) { Log.Mark("s", 0); Second = seed + First; }

            public int Second { get; } = Log.Mark("p", 5);
        }

        [Transpile, EmitInFile("probes")]
        public class Root
        {
            public int N;

            public Root() { N = -1; }

            public Root(int n) { N = n; }
        }

        [Transpile, EmitInFile("probes")]
        public class Leaf : Root
        {
            public Leaf(string s) { S = s; }

            public Leaf(int n) : base(n) { S = "n"; }

            public string S { get; }
        }

        [Transpile, EmitInFile("probes")]
        public class ChainDefaults
        {
            public ChainDefaults() : this(1) { }

            public ChainDefaults(int a, int b = 7) { A = a; B = b; }

            public int A { get; }

            public int B { get; }
        }
        """;

    [Test]
    public async Task DispatchedConstructors_DeclareTheirProperties()
    {
        var probes = TranspileHelper.Transpile(Source)["probes.ts"];

        await Assert.That(probes).Contains("declare readonly code: number;");
        await Assert.That(probes).Contains("declare readonly label: string;");
        await Assert.That(probes).Contains("declare readonly s: string;");
        await Assert.That(probes).Contains("declare readonly a: number;");
        await Assert.That(probes).Contains("declare readonly b: number;");
    }

    [Test]
    public async Task ImplicitBaseCall_EmitsSuperInItsDispatcherBranch()
    {
        var probes = TranspileHelper.Transpile(Source)["probes.ts"];

        await Assert.That(probes).Contains("super(Root.byRootDefault);");
        await Assert.That(probes).Contains("super(Root.byRootN, n);");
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

    [Test]
    public async Task Construction_MatchesCSharpValues()
    {
        var files = TranspileHelper.Transpile(Source);

        var driver = """
            import { ChainDefaults, Coded, Init, Labeled, Leaf, Log } from "./probes.ts";

            const chain = (c: ChainDefaults) => `${c.a}/${c.b}`;
            console.log([
              new Coded().code,
              new Coded(5).code,
              `${new Labeled().code}${new Labeled().label}`,
              `${new Labeled(4).code}${new Labeled(4).label}`,
              `${new Labeled(4, "y").code}${new Labeled(4, "y").label}`,
              `${new Leaf("s").n}:${new Leaf("s").s}`,
              `${new Leaf(5).n}:${new Leaf(5).s}`,
              chain(new ChainDefaults()),
              chain(new ChainDefaults(9)),
              chain(new ChainDefaults(2, 3)),
              `${new Init().second}:${Log.text}`,
            ].join(","));
            """;

        // What .NET prints for the same constructions: initializers run once, in
        // the constructor that does not chain to this(...), before its body.
        await Assert
            .That(await Support.BunTestRunner.Run(files["probes.ts"], driver))
            .IsEqualTo("0,5,0x,4x,4y,-1:s,5:n,1/7,9/7,2/3,1:fpsx");
    }
}
