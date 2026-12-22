using Metano.Compiler.Caching;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Metano.Tests.Caching;

/// <summary>
/// What the cache keys say beyond the source text: the compilation options, and every
/// referenced project, including two of one assembly name.
/// </summary>
public class CompilationOptionsCacheTests
{
    private const string Source = "public class Kit { public int M() => 1; }";

    [Test]
    [Arguments("checked")]
    [Arguments("nullable")]
    [Arguments("version")]
    [Arguments("symbols")]
    public async Task ACompilationOption_MovesTheHash(string option)
    {
        var plain = DeclarationSurfaceHasher.Hash(Compile(Source, "Lib"));

        var changed = DeclarationSurfaceHasher.Hash(Compile(Source, "Lib", option));

        await Assert.That(changed).IsNotEqualTo(plain);
    }

    [Test]
    public async Task TwoReferencedProjectsOfOneName_BothReachTheFingerprint()
    {
        var other = Compile("public class Other { }", "Twin");

        var before = FingerprintOf(Compile(Source, "Twin"), other);

        var after = FingerprintOf(
            Compile("public class Kit { public int N() => 1; }", "Twin"),
            other
        );

        await Assert.That(after).IsNotEqualTo(before);
    }

    private static string FingerprintOf(params Compilation[] projects)
    {
        var app = CSharpCompilation.Create(
            "App",
            references: projects.Select(project => project.ToMetadataReference())
        );

        return CacheKeyBuilder.ComputeReferenceFingerprints(app)["project:Twin"];
    }

    private static CSharpCompilation Compile(string source, string name, string option = "")
    {
        var parse = new CSharpParseOptions(
            option == "version" ? LanguageVersion.CSharp12 : LanguageVersion.Preview,
            preprocessorSymbols: option == "symbols" ? ["TRACE"] : []
        );

        return CSharpCompilation.Create(
            name,
            [CSharpSyntaxTree.ParseText(source, parse)],
            TranspileHelper.BaseReferences,
            new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                checkOverflow: option == "checked",
                nullableContextOptions: option == "nullable"
                    ? NullableContextOptions.Enable
                    : NullableContextOptions.Disable
            )
        );
    }
}
