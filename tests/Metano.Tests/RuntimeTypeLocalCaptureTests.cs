using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

public class RuntimeTypeLocalCaptureTests
{
    [Test]
    [Arguments("bool Make() => o is T { };")]
    [Arguments("T Make() => default(T);")]
    [Arguments("Inner<T> Make() => default;")]
    [Arguments("static T Make() => default(T);")]
    [Arguments("System.Collections.Generic.IEnumerable<Inner<T>> Make() { yield return default; }")]
    public async Task LocalRuntimeQuestion_ReifiesWithoutSiblingTrigger(string declaration)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [Transpile] public struct Inner<U> { public U Value; public bool Is(object o) => o is U; }
            [Transpile] public class Box<T>
            {
                public object? Run(object o) { return Make(); {{declaration}} }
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
    [Arguments("bool Make() => o is T { };")]
    [Arguments("T? Make() => default(T);")]
    [Arguments("Inner<T> Make() => default;")]
    [Arguments("System.Collections.Generic.IEnumerable<T?> Make() { yield return default(T); }")]
    [Arguments("object? Make() { System.Func<T?> read = static () => default(T); return read(); }")]
    public async Task MethodAndConstructorDescriptors_DoNotCapture(string declaration)
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [Transpile] public struct Inner<U> { public bool Is(object o) => o is U; }
            [Transpile] public class Box<T> where T : class
            {
                public object? Value;
                public bool Is(object o) => o is T;
                public Box(object o) { Value = Make(); {{declaration}} }
                public static object? Run(object o) { return Make(); {{declaration}} }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEmpty();

        await Assert.That(files["box.ts"]).DoesNotContain("const make =");
    }

    [Test]
    public async Task UnavailableInterfaceTest_KeepsExistingDiagnostic()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile] public class Box<T>
            {
                public bool Is(object o) => o is T;
                public object? Run<U>(U value)
                {
                    return Check();
                    object? Check() => value as System.Collections.Generic.IList<T>;
                }
            }
            """
        );

        await Assert
            .That(
                diagnostics.Any(d =>
                    d.Code == DiagnosticCodes.UnsupportedFeature
                    && d.Message.Contains("no collection descriptor")
                )
            )
            .IsTrue();
    }

    [Test]
    [Arguments("bool Check() => o is T { };", "return Check();", "")]
    [Arguments(
        "bool Check() => o is System.Collections.Generic.List<T> { Count: > 0 };",
        "return Check();",
        ""
    )]
    [Arguments("bool Check() => o is Pair<T>(_);", "return Check();", "")]
    [Arguments("object? Check() => u as T;", "return Check();", "where T : class")]
    [Arguments(
        "System.Collections.Generic.IEnumerable<object?> Check() { yield return u as T; }",
        "return Check();",
        "where T : class"
    )]
    [Arguments("static T? Make() => default(T);", "return Make();", "where T : class")]
    [Arguments("static Inner<T> Make() => default;", "return Make();", "")]
    [Arguments(
        "bool Check() { System.Func<bool> test = () => o is T { }; return test(); }",
        "return Check();",
        ""
    )]
    [Arguments("bool Check() => o is T { }; bool Outer() => Check();", "return Outer();", "")]
    [Arguments("T? Make() => default(T);", "return Make();", "where T : class")]
    [Arguments("Inner<T> Make() => default;", "return Make();", "")]
    [Arguments(
        "System.Collections.Generic.IEnumerable<bool> Check() { yield return o is T { }; }",
        "return Check();",
        ""
    )]
    [Arguments(
        "System.Collections.Generic.IEnumerable<T?> Make() { yield return default(T); }",
        "return Make();",
        "where T : class"
    )]
    [Arguments(
        "System.Collections.Generic.IEnumerable<Inner<T>> Make() { yield return default; }",
        "return Make();",
        ""
    )]
    public async Task RuntimeTypeRead_KeepsDiagnostic(
        string declaration,
        string call,
        string constraint
    )
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [Transpile] public struct Inner<U> { public bool Is(object o) => o is U; }
            [Transpile] public record Pair<U>(int Value) { public bool Is(object o) => o is U; }
            [Transpile] public class Box<T> {{constraint}}
            {
                public bool Is(object o) => o is T;
                public object? Run<U>(object o, U u) { {{call}} {{declaration}} }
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
}
