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
    public async Task ABodyEdit_KeepsTheHash(string before, string after)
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
    [Arguments(
        "void System.IDisposable.Dispose() => A(); void A() { } void B() { }",
        "void System.IDisposable.Dispose() => B(); void A() { } void B() { }"
    )]
    public async Task AChangeACallerReads_MovesTheHash(string before, string after)
    {
        await Assert.That(HashOf(after)).IsNotEqualTo(HashOf(before));
    }

    private static string HashOf(string members) =>
        DeclarationSurfaceHasher.Hash(
            TranspileHelper.CompileLibrary(
                $$"""
                public class Kit : System.IDisposable
                {
                    {{members}}

                    {{(members.Contains("Dispose") ? "" : "public void Dispose() { }")}}
                }
                """
            )
        );
}
