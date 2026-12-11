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

        var coded = ClassBody(probes, "Coded");
        var labeled = ClassBody(probes, "Labeled");
        var leaf = ClassBody(probes, "Leaf");
        var chain = ClassBody(probes, "ChainDefaults");

        await Assert.That(coded).Contains("declare readonly code: number;");
        await Assert.That(labeled).Contains("declare readonly code: number;");
        await Assert.That(labeled).Contains("declare readonly label: string;");
        await Assert.That(leaf).Contains("declare readonly s: string;");
        await Assert.That(chain).Contains("declare readonly a: number;");
        await Assert.That(chain).Contains("declare readonly b: number;");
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
            const init = (make: () => Init) => {
              Log.text = "";
              return `${make().second}:${Log.text}`;
            };
            console.log([
              `coded()=${new Coded().code}`,
              `coded(5)=${new Coded(5).code}`,
              `labeled()=${new Labeled().code}${new Labeled().label}`,
              `labeled(4)=${new Labeled(4).code}${new Labeled(4).label}`,
              `labeled(4,y)=${new Labeled(4, "y").code}${new Labeled(4, "y").label}`,
              `leaf(s)=${new Leaf("s").n}:${new Leaf("s").s}`,
              `leaf(5)=${new Leaf(5).n}:${new Leaf(5).s}`,
              `chain()=${chain(new ChainDefaults())}`,
              `chain(9)=${chain(new ChainDefaults(9))}`,
              `chain(2,3)=${chain(new ChainDefaults(2, 3))}`,
              `init()=${init(() => new Init())}`,
              `init(3)=${init(() => new Init(3))}`,
            ].join("\n"));
            """;

        // What .NET prints for the same constructions: initializers run once, in
        // the constructor that does not chain to this(...), before its body.
        await Assert
            .That(await Support.BunTestRunner.Run(files["probes.ts"], driver))
            .IsEqualTo(
                """
                coded()=0
                coded(5)=5
                labeled()=0x
                labeled(4)=4x
                labeled(4,y)=4y
                leaf(s)=-1:s
                leaf(5)=5:n
                chain()=1/7
                chain(9)=9/7
                chain(2,3)=2/3
                init()=1:fpsx
                init(3)=4:fps
                """
            );
    }

    /// <summary>
    /// The text of the class <paramref name="name"/> in <paramref name="probes"/>,
    /// up to the next exported declaration.
    /// </summary>
    private static string ClassBody(string probes, string name)
    {
        var start = probes.IndexOf($"export class {name} ", StringComparison.Ordinal);

        if (start < 0)
            throw new InvalidOperationException($"probes.ts declares no class '{name}'.");

        var end = probes.IndexOf("\nexport ", start + 1, StringComparison.Ordinal);

        return end < 0 ? probes[start..] : probes[start..end];
    }
}
