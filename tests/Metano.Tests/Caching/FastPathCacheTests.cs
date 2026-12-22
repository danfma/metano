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

    private async Task AssertIncrementalMatchesClean(Sources before, Sources after)
    {
        var first = await _incremental.Run(before);
        var second = await _incremental.Run(after);
        var clean = await _clean.Run(after);

        await Assert.That(clean.Caller).IsNotEqualTo(first.Caller);
        await Assert.That(second.Caller).IsEqualTo(clean.Caller);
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
