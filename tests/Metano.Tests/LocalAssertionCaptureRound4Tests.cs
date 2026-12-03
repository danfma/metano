using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

public class LocalAssertionCaptureRound4Tests
{
    [Test]
    [Arguments(
        "T Cast() => (T)value;",
        "return Cast();",
        "function cast(): T {\n      return value;\n    }"
    )]
    [Arguments(
        "System.Collections.Generic.IEnumerable<T> Cast() { yield return (T)value; }",
        "return Cast();",
        "function* cast(): Generator<T> {\n      yield value;\n    }"
    )]
    public async Task AssertionCast_DoesNotCaptureDescriptor(
        string declaration,
        string call,
        string expected
    )
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [Transpile] public class Box<T> where T : class
            {
                public bool Is(object value) => value is T;
                public object Run(T value) { {{call}} {{declaration}} }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEmpty();

        await Assert.That(files["box.ts"]).Contains(expected);
    }
}
