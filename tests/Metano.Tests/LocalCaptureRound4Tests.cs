using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

public class LocalCaptureRound4Tests
{
    [Test]
    public async Task ReferenceDefault_ForwardLocalDoesNotReify()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile] public class Repo<T> where T : class
            {
                public T? Find() { return F(); T? F() => default(T); }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEmpty();

        await Assert.That(files["repo.ts"]).DoesNotContain("$typeArgs");
        await Assert.That(files["repo.ts"]).DoesNotContain("typeArgumentOf");
        await Assert.That(files["repo.ts"]).DoesNotContain("specializeClass");

        await Assert
            .That(files["repo.ts"])
            .Contains("function f(): T | null {\n      return null;\n    }");
    }

    [Test]
    public async Task BoxedDefault_ReifiesOriginalType()
    {
        var files = TranspileHelper.Transpile(
            """
            [Transpile] public class Box<T>
            {
                public object? Run() { object? Make() => default(T); return Make(); }
            }
            """
        );

        await Assert
            .That(files["box.ts"])
            .Contains(
                "const make = (): Object | null => {\n      return (typeArgumentOf<T>(this, Box, 0).default?.() ?? null) as T;\n    };"
            );
    }
}
