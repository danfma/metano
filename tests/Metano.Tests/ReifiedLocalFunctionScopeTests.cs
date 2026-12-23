using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

public class ReifiedLocalFunctionScopeTests
{
    [Test]
    [Arguments("return Kind(); static System.Type Kind() => typeof(T);")]
    [Arguments(
        "return Kind(); System.Type Kind() { System.Func<System.Type> read = static () => typeof(T); return read(); }"
    )]
    [Arguments(
        "return Kind(); static System.Type Kind() { System.Func<System.Type> read = static () => typeof(T); return read(); }"
    )]
    [Arguments(
        "return null; static System.Collections.Generic.IEnumerable<System.Type> Kinds() { yield return typeof(T); }"
    )]
    public async Task StaticLocalReadingAClassParameter_KeepsDiagnostic(string body)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [Transpile] public class Box<T>
            {
                public T[] Other(int n) => new T[n];
                public System.Type? Run() { {{body}} }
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
    [Arguments("", "")]
    [Arguments("static ", "")]
    [Arguments("", "public T[] Other(int n) => new T[n];")]
    [Arguments("static ", "public T[] Other(int n) => new T[n];")]
    public async Task StaticRootLocalArray_IsHoisted(string modifier, string other)
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [Transpile] public class Box<T>
            {
                {{other}}
                public static T[] Run(int n) { return Make(); {{modifier}}T[] Make() => new T[2]; }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEmpty();

        await Assert.That(files["box.ts"]).Contains("function make()");
    }

    [Test]
    [Arguments("", "")]
    [Arguments("static ", "")]
    [Arguments("", "public T[] Other(int n) => new T[n];")]
    [Arguments("static ", "public T[] Other(int n) => new T[n];")]
    public async Task StaticRootIterator_IsHoisted(string modifier, string other)
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [Transpile] public class Box<T>
            {
                {{other}}
                public static System.Collections.Generic.IEnumerable<T> Run()
                {
                    return Items();
                    {{modifier}}System.Collections.Generic.IEnumerable<T> Items() { yield return (new T[2])[0]; }
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEmpty();

        await Assert.That(files["box.ts"]).Contains("function* items()");
    }

    [Test]
    public async Task ConstructorLocalArray_IsHoisted()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile] public class Box<T>
            {
                public T[] Items;
                public Box(int n) { Items = Make(); T[] Make() => new T[n]; }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEmpty();

        await Assert.That(files["box.ts"]).Contains("function make()");
    }
}
