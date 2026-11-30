using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// Local-function references bind to the nested declaration, never a member (#782).
/// </summary>
public class LocalFunctionReferenceTests
{
    [Test]
    [Arguments("return Twice(2); static int Twice(int x) => x * 2;")]
    [Arguments("static int Twice(int x) => x * 2; return Twice(2);")]
    [Arguments("var k = 3; return Twice(2); int Twice(int x) => x + k;")]
    public async Task CallToALocalFunction_BindsWithoutAMemberCall(string body)
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [Transpile]
            public static class Local
            {
                public static int Run()
                {
                    {{body}}
                }
            }
            """
        );

        var messages = diagnostics
            .Where(d => d.Code == DiagnosticCodes.UnsupportedFeature)
            .Select(d => d.Message)
            .ToList();

        await Assert.That(messages).IsEmpty();
        await Assert.That(files["local.ts"]).Contains("function twice(x: number): number");
        await Assert.That(files["local.ts"]).DoesNotContain("Local.twice");
        await Assert.That(files["local.ts"]).DoesNotContain("this.twice");
    }
}
