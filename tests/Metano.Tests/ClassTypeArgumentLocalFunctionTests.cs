using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

public class ClassTypeArgumentLocalFunctionTests
{
    [Test]
    [Arguments("return Make(); T[] Make() => new T[n];")]
    [Arguments("return Outer(); T[] Make() => new T[n]; T[] Outer() => Make();")]
    [Arguments(
        "return Make(); T[] Make() { System.Func<T[]> create = () => new T[n]; return create(); }"
    )]
    [Arguments(
        "return new T[0]; System.Collections.Generic.IEnumerable<T> Items() { yield return (new T[n])[0]; }"
    )]
    public async Task LocalFunctionReadingAClassParameter_KeepsSafetyDiagnostic(string body)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [Transpile] public class Box<T>
            {
                public T[] Run(int n)
                {
                    {{body}}
                }
            }
            """
        );

        await Assert
            .That(
                diagnostics.Any(d =>
                    d.Code == DiagnosticCodes.UnsupportedFeature
                    && d.Message.Contains("captures the enclosing instance")
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task LocalFunctionReadingAClassParameter_UsesLexicalThisTransitively()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile] public class Box<T>
            {
                public T[] Run(int n)
                {
                    T[] Make() => new T[n];
                    T[] Outer() => Make();
                    return Outer();
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEmpty();

        await Assert.That(files["box.ts"]).Contains("const make =");
        await Assert.That(files["box.ts"]).Contains("const outer =");
    }

    [Test]
    [Arguments("new T[0]", "")]
    [Arguments("new T[n]", "where T : class")]
    public async Task DescriptorFreeLocalArray_DoesNotCaptureInstance(
        string expression,
        string constraint
    )
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [Transpile] public class Box<T> {{constraint}}
            {
                public T[] Other(int n) => new T[n];
                public T[] Run(int n)
                {
                    return Make();
                    T[] Make() => {{expression}};
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEmpty();

        await Assert.That(files["box.ts"]).Contains("function make()");
    }

    [Test]
    public async Task MethodReifiedLocalArray_DoesNotCaptureInstance()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile] public class Box
            {
                public T[] Run<T>(int n)
                {
                    return Make();
                    T[] Make() => new T[n];
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEmpty();

        await Assert.That(files["box.ts"]).Contains("function make()");
    }

    [Test]
    public async Task JsxClassParameterArrayCapture_KeepsTransitiveSafetyDiagnostic()
    {
        var (_, diagnostics) = TranspileHelper.TranspileJsxWithDiagnostics(
            """
            using Metano.TypeScript.SolidJs;
            using Metano.TypeScript.SolidJs.Web;
            using Metano.TypeScript.DOM;
            [Transpile] public sealed record Panel<T> : JsxComponent
            {
                public override JsxElement Render()
                {
                    return Build();
                    int Size() => (new T[2]).Length;
                    JsxElement Build() => new Html.Div { Children = [Text(Size())] };
                }
            }
            """
        );

        await Assert
            .That(
                diagnostics.Any(d =>
                    d.Code == DiagnosticCodes.UnsupportedFeature
                    && d.Message.Contains("captures the enclosing instance")
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task StaticMethodParameterLocalArray_DoesNotCaptureInstance()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile] public class Box
            {
                public static T[] Run<T>(int n)
                {
                    return Make();
                    T[] Make() => new T[n];
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEmpty();

        await Assert.That(files["box.ts"]).Contains("function make()");
    }
}
