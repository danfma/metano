using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// TypeScript lowers local declarations, calls and method groups without MS0001 (#782).
/// </summary>
public class LocalFunctionDeclarationTests
{
    [Test]
    [Arguments("return Twice(a);")]
    [Arguments("Func<int, int> f = Twice; return f(a);")]
    [Arguments("return new[] { a }.Select(Twice).First();")]
    [Arguments("Func<int> f = () => Twice(a); return f();")]
    [Arguments("Action<int> h = null!; h += x => Twice(x); return a;")]
    [Arguments("var r = Twice(a); return r;")]
    public async Task UsedLocalFunction_ReportsNoError(string body)
    {
        var errors = DeclarationErrors(body, "int Twice(int x) => x * 2;");

        await Assert.That(errors).IsEmpty();
    }

    [Test]
    public async Task ChainedLocalFunctions_ReportNoError()
    {
        var errors = DeclarationErrors(
            "return Four(a);",
            "int Four(int x) => Twice(Twice(x)); int Twice(int x) => x * 2;"
        );

        await Assert.That(errors).IsEmpty();
    }

    [Test]
    public async Task GenericLocalFunction_ReportsNoError()
    {
        var errors = DeclarationErrors("return Id<int>(a) + Id(a);", "T Id<T>(T x) => x;");

        await Assert.That(errors).IsEmpty();
    }

    [Test]
    public async Task EventHandlerLocalFunction_ReportsNoError()
    {
        var errors = DeclarationErrors(
            "Changed += OnChanged; return a;",
            "void OnChanged(int x) { }"
        );

        await Assert.That(errors).IsEmpty();
    }

    [Test]
    [Arguments("return a;")]
    [Arguments("var name = nameof(Twice); return a;")]
    public async Task UnusedLocalFunction_ReportsNothing(string body)
    {
        var errors = DeclarationErrors(body, "int Twice(int x) => x <= 0 ? 0 : Twice(x - 1);");

        await Assert.That(errors).IsEmpty();
    }

    private static List<MetanoDiagnostic> DeclarationErrors(string body, string function)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            using System.Linq;

            [Transpile]
            public static class Uses
            {
                public static event Action<int>? Changed;

                public static int Run(int a)
                {
                    {{body}}
                    {{function}}
                }
            }
            """
        );

        return
        [
            .. diagnostics.Where(d =>
                d.Severity == MetanoDiagnosticSeverity.Error && d.Message.Contains("local function")
            ),
        ];
    }
}
