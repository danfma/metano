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
    [Arguments(
        "bool Make() => o is T { };",
        "function make(): boolean {\n      return isType(o, ($typeArgs?.[0] ?? UnknownType));\n    }",
        "function make(): boolean {\n      return isType(o, T$type);\n    }"
    )]
    [Arguments(
        "T? Make() => default(T);",
        "function make(): T | null {\n      return null;\n    }",
        "function make(): T | null {\n      return null;\n    }"
    )]
    [Arguments(
        "Inner<T> Make() => default;",
        "function make(): Inner<T> {\n      return Inner.$default<T>([($typeArgs?.[0] ?? UnknownType)]);\n    }",
        "function make(): Inner<T> {\n      return Inner.$default<T>([T$type]);\n    }"
    )]
    [Arguments(
        "System.Collections.Generic.IEnumerable<T?> Make() { yield return default(T); }",
        "function* make(): Generator<T | null> {\n      yield null;\n    }",
        "function* make(): Generator<T | null> {\n      yield null;\n    }"
    )]
    [Arguments(
        "object? Make() { System.Func<T?> read = static () => default(T); return read(); }",
        "function make(): Object | null {\n      const read = () => null;\n\n      return read();\n    }",
        "function make(): Object | null {\n      const read = () => null;\n\n      return read();\n    }"
    )]
    public async Task MethodAndConstructorDescriptors_DoNotCapture(
        string declaration,
        string constructorSnippet,
        string methodSnippet
    )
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

        await Assert.That(files["box.ts"]).Contains(constructorSnippet);
        await Assert.That(files["box.ts"]).Contains(methodSnippet);
        await Assert.That(files["box.ts"]).DoesNotContain(".default?.()");
    }

    [Test]
    [Arguments(
        "T? Make() => default(T);",
        "function make(): T | null {\n      return (($typeArgs?.[0] ?? UnknownType).default?.() ?? null) as T;\n    }",
        "function make(): T | null {\n      return (T$type.default?.() ?? null) as T;\n    }"
    )]
    [Arguments(
        "System.Collections.Generic.IEnumerable<T?> Make() { yield return default(T); }",
        "function* make(): Generator<T | null> {\n      yield (($typeArgs?.[0] ?? UnknownType).default?.() ?? null) as T;\n    }",
        "function* make(): Generator<T | null> {\n      yield (T$type.default?.() ?? null) as T;\n    }"
    )]
    [Arguments(
        "object? Make() { System.Func<T?> read = static () => default(T); return read(); }",
        "function make(): Object | null {\n      const read = () => (($typeArgs?.[0] ?? UnknownType).default?.() ?? null) as T;\n\n      return read();\n    }",
        "function make(): Object | null {\n      const read = () => (T$type.default?.() ?? null) as T;\n\n      return read();\n    }"
    )]
    public async Task UnconstrainedDefaultDescriptors_DoNotCapture(
        string declaration,
        string constructorSnippet,
        string methodSnippet
    )
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [Transpile] public class Box<T>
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

        await Assert.That(files["box.ts"]).Contains(constructorSnippet);
        await Assert.That(files["box.ts"]).Contains(methodSnippet);
    }

    [Test]
    [Arguments(
        "static T? Make() => default(T);",
        "return Make();",
        "function make(): T | null {\n      return null;\n    }"
    )]
    [Arguments(
        "T? Make() => default(T);",
        "return Make();",
        "function make(): T | null {\n      return null;\n    }"
    )]
    [Arguments(
        "System.Collections.Generic.IEnumerable<T?> Make() { yield return default(T); }",
        "return Make();",
        "function* make(): Generator<T | null> {\n      yield null;\n    }"
    )]
    public async Task ReferenceConstrainedDefault_DoesNotCaptureOrReport(
        string declaration,
        string call,
        string snippet
    )
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [Transpile] public class Box<T> where T : class
            {
                public bool Is(object o) => o is T;
                public object? Run() { {{call}} {{declaration}} }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEmpty();

        await Assert.That(files["box.ts"]).Contains(snippet);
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
    [Arguments("T Check() => (T)o;", "return Check();", "where T : class")]
    [Arguments("T Check() => unchecked((T)o);", "return Check();", "where T : class")]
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
    [Arguments("static T? Make() => default(T);", "return Make();", "")]
    [Arguments("static Inner<T> Make() => default;", "return Make();", "")]
    [Arguments(
        "bool Check() { System.Func<bool> test = () => o is T { }; return test(); }",
        "return Check();",
        ""
    )]
    [Arguments("bool Check() => o is T { }; bool Outer() => Check();", "return Outer();", "")]
    [Arguments("T? Make() => default(T);", "return Make();", "")]
    [Arguments("Inner<T> Make() => default;", "return Make();", "")]
    [Arguments(
        "System.Collections.Generic.IEnumerable<bool> Check() { yield return o is T { }; }",
        "return Check();",
        ""
    )]
    [Arguments(
        "System.Collections.Generic.IEnumerable<T?> Make() { yield return default(T); }",
        "return Make();",
        ""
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
