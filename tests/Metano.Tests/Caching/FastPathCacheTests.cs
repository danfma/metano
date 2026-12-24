namespace Metano.Tests.Caching;

/// <summary>
/// An incremental build emits what a clean build emits for every fast path: a call
/// spells names and default values that another file, or a referenced project,
/// declares, so a change to either must reach the cached caller.
/// </summary>
public class FastPathCacheTests
{
    private readonly IncrementalBuild _incremental = new();

    private readonly IncrementalBuild _clean = new();

    [After(Test)]
    public void DeleteOutput()
    {
        _incremental.Dispose();
        _clean.Dispose();
    }

    [Test]
    [Arguments("public int Add(int {0}) => 1; public int Add(string s) => 2;", "new Kit().Add(1)")]
    [Arguments(
        "public static int Of(int {0}) => 1; public static int Of(string s) => 2;",
        "Kit.Of(1)"
    )]
    [Arguments(
        "public int Pick<T>(T {0}, int n) => 1; public int Pick(string s) => 2;",
        "new Kit().Pick(1.5, 1)"
    )]
    [Arguments("public Kit(int {0}) {{ }} public Kit(string s) {{ }}", "new Kit(1)")]
    public async Task AReferencedOverloadThatRenamesAParameter_ReachesTheCachedCaller(
        string members,
        string call
    )
    {
        var before = Producer(string.Format(members, "first"));
        var after = Producer(string.Format(members, "second"));

        await AssertIncrementalMatchesClean(
            new Sources(CallerOfPackage(call), before),
            new Sources(CallerOfPackage(call), after)
        );
    }

    [Test]
    [Arguments("public int Add(int {0}) => 1; public int Add(string s) => 2;", "new Kit().Add(1)")]
    [Arguments(
        "public static int Of(int {0}) => 1; public static int Of(string s) => 2;",
        "Kit.Of(1)"
    )]
    [Arguments("public Kit(int {0}) {{ }} public Kit(string s) {{ }}", "new Kit(1)")]
    public async Task AnOverloadOfAnotherFileThatRenamesAParameter_ReachesTheCachedCaller(
        string members,
        string call
    )
    {
        await AssertIncrementalMatchesClean(
            new Sources(CallerInAssembly(call, string.Format(members, "first"))),
            new Sources(CallerInAssembly(call, string.Format(members, "second")))
        );
    }

    [Test]
    public async Task AnOverloadOfAnotherFileThatChangesItsSignature_ReachesTheCachedCaller()
    {
        await AssertIncrementalMatchesClean(
            new Sources(
                CallerInAssembly(
                    "new Kit().Add(1)",
                    "public int Add(int x) => 1; public int Add(string s) => 2;"
                )
            ),
            new Sources(
                CallerInAssembly(
                    "new Kit().Add(1)",
                    "public int Add(long wide) => 1; public int Add(string s) => 2;"
                )
            )
        );
    }

    [Test]
    public async Task ADefaultValueOfAnotherFile_ReachesTheCachedCaller()
    {
        await AssertIncrementalMatchesClean(
            new Sources(CallerInAssembly("new Kit().Add(5)", WithDefault(1))),
            new Sources(CallerInAssembly("new Kit().Add(5)", WithDefault(2)))
        );
    }

    [Test]
    public async Task ADefaultValueOfAReferencedProject_ReachesTheCachedCaller()
    {
        await AssertIncrementalMatchesClean(
            new Sources(CallerOfPackage("new Kit().Add(5)"), Producer(WithDefault(1))),
            new Sources(CallerOfPackage("new Kit().Add(5)"), Producer(WithDefault(2)))
        );
    }

    [Test]
    public async Task AnInlineBodyOfAReferencedProject_ReachesTheCachedCaller()
    {
        await AssertIncrementalMatchesClean(
            new Sources(CallerOfPackage("Kit.Twice(5)"), Producer(Inline("x * 2"))),
            new Sources(CallerOfPackage("Kit.Twice(5)"), Producer(Inline("x + x")))
        );
    }

    [Test]
    public async Task ABodyEditOfAReferencedProject_StillHitsTheCache()
    {
        var caller = CallerOfPackage("new Kit().Add(1)");

        await _incremental.Run(new Sources(caller, Producer(WithBody(1))));

        var rerun = await _incremental.Run(new Sources(caller, Producer(WithBody(2))));

        await Assert.That(rerun.ServedFromCache).IsTrue();
    }

    [Test]
    [Arguments(
        "public Kit(int a) {{ }} public Kit(string s) {{ }} public bool Is<T>(object o) => {0}; public bool Has<T>(object o) => o is T;",
        "new object[] {{ new Kit(1).Is<int>(1), new Kit(1).Has<int>(2) }}"
    )]
    [Arguments(
        "public bool Is<T>(object o) => {0}; public bool Has<T>(object o) => o is T;",
        "new object[] {{ new Kit().Is<int>(1), new Kit().Has<int>(2) }}"
    )]
    [Arguments(
        "public static bool Is<T>(object o) => {0}; public static bool Has<T>(object o) => o is T;",
        "new object[] {{ Kit.Is<int>(1), Kit.Has<int>(2) }}"
    )]
    public async Task ABodyThatStartsToTestItsTypeParameter_ReachesTheCachedCaller(
        string members,
        string call
    )
    {
        var run = string.Format(call);

        await AssertIncrementalMatchesClean(
            new Sources(CallerInAssembly(run, string.Format(members, "false"))),
            new Sources(CallerInAssembly(run, string.Format(members, "o is T")))
        );
    }

    [Test]
    public async Task AGenericClassThatStartsToTestItsTypeParameter_ReachesTheCachedCaller()
    {
        const string Call = "new object[] { new Box<int>().Has(1), new Seen<int>().Has(1) }";

        await AssertIncrementalMatchesClean(
            new Sources(CallerBesideBox(Call, "false")),
            new Sources(CallerBesideBox(Call, "o is T"))
        );
    }

    [Test]
    public async Task ABodyThatStartsToReadADefault_ReachesTheCachedCaller()
    {
        const string Call = "new object?[] { new Kit().Zero<int>(), new Seen().Zero<int>() }";

        await AssertIncrementalMatchesClean(
            new Sources(CallerBesideZero(Call, "public object? Zero<T>() => 0;")),
            new Sources(CallerBesideZero(Call, "public object? Zero<T>() => default(Cell<T>);"))
        );
    }

    [Test]
    public async Task AStaticThatStartsToBuildItsSelfType_ReachesTheCachedCaller()
    {
        const string Call = "new object?[] { Base<Derived>.Make(), Base<Derived>.Other() }";

        await AssertIncrementalMatchesClean(
            new Sources(CallerOfSelfTyped(Call, "null")),
            new Sources(CallerOfSelfTyped(Call, "new TSelf()"))
        );
    }

    [Test]
    public async Task APreprocessorSymbolOfTheProject_ReachesTheCachedCaller()
    {
        const string Members = """

            #if FOO
            public int Add(int x, int y = 2) => 1;
            #else
            public int Add(int x, int y = 1) => 1;
            #endif
            public int Add(string s) => 2;
            """;

        var sources = new Sources(CallerInAssembly("new Kit().Add(5)", Members));

        await AssertIncrementalMatchesClean(sources, sources with { Symbols = ["FOO"] });
    }

    [Test]
    public async Task OverflowCheckingOfTheProject_ReachesTheCachedCaller()
    {
        var sources = new Sources([Caller("", "int.Parse(\"1\") * int.Parse(\"2\")")]);

        await AssertIncrementalMatchesClean(sources, sources with { Checked = true });
    }

    [Test]
    public async Task ABodyEditInTheSameAssembly_ReusesTheOtherGroups()
    {
        await _incremental.Run(new Sources(CallerInAssembly("new Kit().Add(1)", WithBody(1))));

        await _incremental.Run(new Sources(CallerInAssembly("new Kit().Add(1)", WithBody(2))));

        await Assert
            .That(TestContext.Current!.GetStandardOutput())
            .Contains("Per-group cache: 1/2 group(s) reused");
    }

    [Test]
    public async Task AVeryDeepConstant_OfTheProjectAndOfAReferencedOne_IsBuilt()
    {
        var operands = string.Join(" + ", Enumerable.Repeat("\"a\"", 20_000));
        var constant = $"public const string S = {operands};";

        var sources = new Sources(
            CallerOfPackage("new Kit().Add(1)")
                .Append(new("Deep.cs", $"namespace App; public class Deep {{ {constant} }}"))
                .ToArray(),
            Producer(constant + WithBody(1))
        );

        var built = await _incremental.Run(sources);

        await Assert.That(built.CallerText).Contains("new Kit().addX(1)");
    }

    [Test]
    [Arguments(
        "public class Kit {{ internal bool Is<T>(object o) => {0}; }}",
        "new Kit().Is<int>(1)"
    )]
    [Arguments(
        "public static class Kit {{ internal static bool Is<T>(this object o) => {0}; }}",
        "1.Is<int>()"
    )]
    [Arguments(
        "public static class Kit {{ [Inline] public static bool Check(object o) => Hidden.IsOf<int>(o); }} "
            + "internal static class Hidden {{ internal static bool IsOf<T>(object o) => {0}; }}",
        "Kit.Check(1)"
    )]
    public async Task AReferencedBodyThatStartsToTestItsTypeParameter_ReachesTheCachedCaller(
        string library,
        string call
    )
    {
        await AssertIncrementalMatchesClean(
            new Sources(CallerOfPackage(call), FriendProducer(string.Format(library, "true"))),
            new Sources(CallerOfPackage(call), FriendProducer(string.Format(library, "o is T")))
        );
    }

    private async Task AssertIncrementalMatchesClean(Sources before, Sources after)
    {
        var first = await _incremental.Run(before);
        var second = await _incremental.Run(after);
        var clean = await _clean.Run(after);

        await Assert.That(clean.CallerText).IsNotEqualTo(first.CallerText);
        await Assert.That(second.CallerText).IsEqualTo(clean.CallerText);
    }

    private static string WithDefault(int value) =>
        $"public int Add(int x, int y = {value}) => 1; public int Add(string s) => 2;";

    private static string WithBody(int result) =>
        $"public int Add(int x) => {result}; public int Add(string s) => 2;";

    private static string Inline(string body) =>
        $"[Inline] public static int Twice(int x) => {body};";

    private static string Producer(string members) =>
        $$"""
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("pkg-a")]

            namespace PkgA;

            public class Kit
            {
                {{members}}
            }
            """;

    private static string FriendProducer(string types) =>
        $$"""
            using System.Runtime.CompilerServices;
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("pkg-a")]
            [assembly: InternalsVisibleTo("App")]

            namespace PkgA;

            {{types}}
            """;

    private static SourceFile[] CallerOfPackage(string call) => [Caller("using PkgA;", call)];

    private static SourceFile[] CallerInAssembly(string call, string members) =>
        [
            Caller("", call),
            new(
                "Kit.cs",
                $$"""
                namespace App;

                public class Kit
                {
                    {{members}}
                }
                """
            ),
        ];

    private static SourceFile[] CallerBesideBox(string call, string body) =>
        [
            Caller("", call),
            new(
                "Box.cs",
                $$"""
                namespace App;

                public class Box<T>
                {
                    public bool Has(object o) => {{body}};
                }

                public class Seen<T>
                {
                    public bool Has(object o) => o is T;
                }
                """
            ),
        ];

    private static SourceFile[] CallerBesideZero(string call, string member) =>
        [
            Caller("", call),
            new(
                "Kit.cs",
                $$"""
                namespace App;

                public struct Cell<T>
                {
                    public T Value;
                }

                public class Kit
                {
                    {{member}}
                }

                public class Seen
                {
                    public object? Zero<T>() => default(Cell<T>);
                }
                """
            ),
        ];

    private static SourceFile[] CallerOfSelfTyped(string call, string body) =>
        [
            Caller("", call),
            new(
                "Base.cs",
                $$"""
                namespace App;

                public abstract class Base<TSelf>
                    where TSelf : Base<TSelf>, new()
                {
                    public static TSelf? Make() => {{body}};

                    public static TSelf Other() => new TSelf();
                }

                public class Derived : Base<Derived> { }
                """
            ),
        ];

    private static SourceFile Caller(string usings, string call) =>
        new(
            "Use.cs",
            $$"""
            using Metano.Annotations;
            {{usings}}

            [assembly: TranspileAssembly]

            namespace App;

            public class Use
            {
                public object Run() => {{call}};
            }
            """
        );
}
