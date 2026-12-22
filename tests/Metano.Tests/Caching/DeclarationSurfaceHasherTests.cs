using Metano.Compiler.Caching;

namespace Metano.Tests.Caching;

/// <summary>
/// The surface the incremental caches key on: it moves with every declaration and
/// with what the compiler reads out of a body, and stays put on any other body edit.
/// </summary>
public class DeclarationSurfaceHasherTests
{
    [Test]
    [Arguments("public int M() => 1;", "public int M() => 2;")]
    [Arguments("public int M() { return 1; }", "public int M() { var x = 2; return x; }")]
    [Arguments("public Kit() { }", "public Kit() { System.Console.WriteLine(); }")]
    [Arguments("public int P { get { return 1; } }", "public int P { get { return 2; } }")]
    [Arguments("public int M() => 1;", "// a comment\npublic int M() => 1;")]
    public async Task ABodyOrCommentEdit_KeepsTheHash(string before, string after)
    {
        await Assert.That(HashOf(after)).IsEqualTo(HashOf(before));
    }

    [Test]
    [Arguments("public int M(int x) => 1;", "public int M(int y) => 1;")]
    [Arguments("public int M(int x = 1) => 1;", "public int M(int x = 2) => 1;")]
    [Arguments("public const int C = 1;", "public const int C = 2;")]
    [Arguments("public int F;", "public int F => 1;")]
    [Arguments("public int P { get; }", "public int P { get { return 1; } }")]
    [Arguments("public int P { get => 1; }", "public int P { get => field; }")]
    [Arguments(
        "public System.Collections.IEnumerable M() { return null!; }",
        "public System.Collections.IEnumerable M() { yield return 1; }"
    )]
    [Arguments(
        "[Metano.Annotations.Inline] public static int M() => 1;",
        "[Metano.Annotations.Inline] public static int M() => 2;"
    )]
    public async Task AChangeACallerReads_MovesTheHash(string before, string after)
    {
        await Assert.That(HashOf(after)).IsNotEqualTo(HashOf(before));
    }

    [Test]
    public async Task AnExplicitImplementationThatForwardsElsewhere_MovesTheHash()
    {
        const string Members =
            "void System.IDisposable.Dispose() => {0}(); void A() {{ }} void B() {{ }}";

        var toA = HashOfDisposable(string.Format(Members, "A"));
        var toB = HashOfDisposable(string.Format(Members, "B"));

        await Assert.That(toB).IsNotEqualTo(toA);
    }

    [Test]
    [Arguments(
        "public string A = null!;\n#nullable disable\npublic string B;",
        "#nullable disable\npublic string A = null!;\npublic string B;"
    )]
    [Arguments(
        "public void M()\n{\n#nullable disable\n}\npublic string B = null!;",
        "#nullable disable\npublic void M()\n{\n}\npublic string B = null!;"
    )]
    public async Task AMovedNullableDirective_MovesTheHash(string before, string after)
    {
        await Assert.That(HashOf(after)).IsNotEqualTo(HashOf(before));
    }

    [Test]
    public async Task AnInlineStaticClassDeclaredInParts_KeepsItsBodies()
    {
        const string Parts = """
            [Metano.Annotations.Inline] public static partial class Part { }
            public static partial class Part { public static int M() => 1; }
            """;

        var hash = HashOf(Parts.Replace("=> 1", "=> 2"));

        await Assert.That(hash).IsNotEqualTo(HashOf(Parts));
    }

    [Test]
    public async Task AVeryDeepExpression_IsHashed()
    {
        var operands = string.Join(" + ", Enumerable.Repeat("\"a\"", 20_000));

        var hash = HashOf($"public const string S = {operands}; public string M() => {operands};");

        await Assert.That(hash).IsNotEmpty();
    }

    private static string HashOfDisposable(string members) =>
        DeclarationSurfaceHasher.Hash(
            TranspileHelper.CompileLibrary(
                $$"""
                public class Kit : System.IDisposable
                {
                    {{members}}
                }
                """
            )
        );

    private static string HashOf(string members) =>
        DeclarationSurfaceHasher.Hash(
            TranspileHelper.CompileLibrary(
                $$"""
                public class Kit
                {
                    {{members}}
                }
                """
            )
        );
}
