using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

public class LocalFunctionCaptureTests
{
    [Test]
    [Arguments("_items.Add(v);", "void", "Add(3); return 0;")]
    [Arguments("return Prop.Length + v;", "int", "return Add(3);")]
    [Arguments("return Count.ToString().Length + v;", "int", "return Add(3);")]
    public async Task ImplicitInstanceReceiver_UsesLexicalThis(
        string body,
        string returnType,
        string call
    )
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            using System.Collections.Generic;
            [Transpile] public class Bag
            {
                private List<int> _items = new();
                public string Prop => "abc";
                public int Count = 2;
                public int Run()
                {
                    {{returnType}} Add(int v) { {{body}} }
                    {{call}}
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEmpty();

        await Assert.That(files["bag.ts"]).Contains("const add =");
    }

    [Test]
    [Arguments("s?.Length ?? 0")]
    [Arguments("new Payload { Name = 1 }.Name")]
    [Arguments("s is { Length: > 0 } ? 1 : 0")]
    [Arguments("(new Payload(1) with { Name = 2 }).Name")]
    public async Task ForeignInstanceReceiver_DoesNotRequireLexicalThis(string expression)
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [Transpile] public record Payload(int Name = 0);
            [Transpile] public class Bag
            {
                public int Run(string? s)
                {
                    return Read();
                    int Read() => {{expression}};
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEmpty();

        await Assert.That(files["bag.ts"]).Contains("function read()");
    }

    [Test]
    public async Task TransitiveImplicitInstanceReceiver_UsesLexicalThis()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile] public class Bag
            {
                public string Prop => "abc";
                public int Run()
                {
                    int Read() => Prop.Length;
                    int Outer() => Read();
                    return Outer();
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEmpty();

        await Assert.That(files["bag.ts"]).Contains("const outer =");
    }
}
