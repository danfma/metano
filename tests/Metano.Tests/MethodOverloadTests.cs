using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

public class MethodOverloadTests
{
    [Test]
    public async Task SingleMethod_NoDispatcher()
    {
        var result = TranspileHelper.Transpile(
            """
            [Transpile]
            public class Calculator
            {
                public int Add(int a, int b) { return a + b; }
            }
            """
        );

        var output = result["calculator.ts"];
        await Assert.That(output).DoesNotContain("...args");
        await Assert.That(output).Contains("add(a: number, b: number): number");
    }

    [Test]
    public async Task TwoOverloads_GeneratesDispatcher()
    {
        var result = TranspileHelper.Transpile(
            """
            [Transpile]
            public class Formatter
            {
                public string Format(int value) { return value.ToString(); }
                public string Format(string text) { return text; }
            }
            """
        );

        var output = result["formatter.ts"];
        // Overload signatures
        await Assert.That(output).Contains("format(value: number): string;");
        await Assert.That(output).Contains("format(text: string): string;");
        // Dispatcher
        await Assert.That(output).Contains("...args: unknown[]");
        // Type checks
        await Assert.That(output).Contains("isInt32");
        await Assert.That(output).Contains("isString");
    }

    [Test]
    public async Task StaticOverloads_GeneratesStaticDispatcher()
    {
        var result = TranspileHelper.Transpile(
            """
            [Transpile]
            public class MathHelper
            {
                public static int Max(int a, int b) { return a > b ? a : b; }
                public static int Max(int a, int b, int c) { return Max(Max(a, b), c); }
            }
            """
        );

        var output = result["math-helper.ts"];
        // Overload signatures should be static
        await Assert.That(output).Contains("static max(a: number, b: number, c: number): number;");
        await Assert.That(output).Contains("static max(a: number, b: number): number;");
        // Dispatcher should be static
        await Assert.That(output).Contains("static max(...args: unknown[]): number");
    }

    [Test]
    public async Task VoidOverloads_HandlesVoidReturn()
    {
        var result = TranspileHelper.Transpile(
            """
            [Transpile]
            public class Logger
            {
                public void Log(string message) { Console.WriteLine(message); }
                public void Log(string message, int level) { Console.WriteLine($"{level}: {message}"); }
            }
            """
        );

        var output = result["logger.ts"];
        // Overload signatures
        await Assert.That(output).Contains("log(message: string, level: number): void;");
        await Assert.That(output).Contains("log(message: string): void;");
        // Dispatcher
        await Assert.That(output).Contains("...args: unknown[]");
        // Should not have throw for matching overload (has bare return instead)
        await Assert.That(output).Contains("No matching overload for log");
    }

    [Test]
    public async Task DifferentReturnTypes_UsesCommonReturn()
    {
        var result = TranspileHelper.Transpile(
            """
            [Transpile]
            public class Parser
            {
                public int Parse(int value) { return value; }
                public string Parse(string text) { return text; }
            }
            """
        );

        var output = result["parser.ts"];
        // Individual overload signatures keep their own return types
        await Assert.That(output).Contains("parse(value: number): number;");
        await Assert.That(output).Contains("parse(text: string): string;");
        // Dispatcher should NOT have a specific type (uses unknown or any since they differ)
        await Assert.That(output).DoesNotContain("...args: unknown[]): number {");
        await Assert.That(output).DoesNotContain("...args: unknown[]): string {");
    }

    [Test]
    public async Task MixedPrimitiveAndClass_UsesCorrectChecks()
    {
        var result = TranspileHelper.Transpile(
            """
            [Transpile]
            public class Point
            {
                public int X { get; }
                public int Y { get; }
                public Point(int x, int y) { X = x; Y = y; }
            }

            [Transpile]
            public class Geometry
            {
                public double Distance(int x, int y) { return 0; }
                public double Distance(Point p) { return 0; }
            }
            """
        );

        var output = result["geometry.ts"];
        // Overload signatures
        await Assert.That(output).Contains("distance(x: number, y: number): number;");
        await Assert.That(output).Contains("distance(p: Point): number;");
        // Type checks: primitives use isInt32, class uses instanceof
        await Assert.That(output).Contains("isInt32");
        await Assert.That(output).Contains("instanceof Point");
    }

    [Test]
    public async Task ThreeOverloads_AllSignaturesGenerated()
    {
        var result = TranspileHelper.Transpile(
            """
            [Transpile]
            public class Builder
            {
                public string Build(string name, int count, bool flag) { return name; }
                public string Build(string name, int count) { return name; }
                public string Build(string name) { return name; }
            }
            """
        );

        var output = result["builder.ts"];
        // All three overload signatures
        await Assert
            .That(output)
            .Contains("build(name: string, count: number, flag: boolean): string;");

        await Assert.That(output).Contains("build(name: string, count: number): string;");
        await Assert.That(output).Contains("build(name: string): string;");
        // Dispatcher
        await Assert.That(output).Contains("...args: unknown[]");
        // Type checks
        await Assert.That(output).Contains("isString");
        await Assert.That(output).Contains("isInt32");
        await Assert.That(output).Contains("isBool");
    }

    [Test]
    public async Task AsyncOverloads_DispatcherIsAsync()
    {
        var result = TranspileHelper.Transpile(
            """
            using System.Threading.Tasks;

            [Transpile]
            public class Repository
            {
                public async Task<string> FindAsync(int id) { return await Task.FromResult(id.ToString()); }
                public async Task<string> FindAsync(string name) { return await Task.FromResult(name); }
            }
            """
        );

        var output = result["repository.ts"];
        // Dispatcher should be async
        await Assert.That(output).Contains("async findAsync(...args: unknown[])");
    }

    [Test]
    public async Task ParameterlessOverride_DoesNotMergeWithSiblingParameterizedAbstract()
    {
        var (result, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            namespace App;

            [Transpile]
            public abstract class Widget
            {
                public abstract string Build();
            }

            [Transpile]
            public abstract class StatefulWidget : Widget
            {
                protected abstract Widget Build(int context);

                public override string Build() => "ok";
            }
            """
        );

        await Assert.That(diagnostics.Any(d => d.Code == "MS0001")).IsFalse();

        var output = result["app/stateful-widget.ts"];
        await Assert.That(output).Contains("build(): string");
        await Assert.That(output).Contains("buildContext(context: number): Widget");
        await Assert.That(output).DoesNotContain("override buildContext");
        await Assert.That(output).DoesNotContain("...args: unknown[]");
    }

    [Test]
    public async Task DelegateOverload_DispatchesOnTypeofFunction()
    {
        var result = TranspileHelper.Transpile(
            """
            using System;
            namespace App;

            [Transpile]
            public sealed class Setter<T>
            {
                public void Set(T value) { }
                public void Set(Func<T, T> updater) { }
            }
            """
        );

        var output = result["app/setter.ts"];
        await Assert.That(output).Contains("typeof args[0] === \"function\")");
        await Assert.That(output).DoesNotContain("args[0].length");
    }

    [Test]
    public async Task DelegateOverload_NullableFunc_ChecksNullOrFunctionShape()
    {
        var result = TranspileHelper.Transpile(
            """
            using System;
            namespace App;

            [Transpile]
            public sealed class Pipe<T>
            {
                public void Wire(T value) { }
                public void Wire(Func<T, T>? mapper) { }
            }
            """
        );

        var output = result["app/pipe.ts"];
        await Assert.That(output).Contains("args[0] === null");
        await Assert.That(output).Contains("typeof args[0] === \"function\"");
        await Assert.That(output).DoesNotContain("args[0].length");
    }

    /// <summary>
    /// Delegate overloads of different arities stay apart (#778) by
    /// non-overlapping <c>Function.length</c> ranges; the smallest has no
    /// lower bound, so a callback that ignores its arguments still lands.
    /// </summary>
    [Test]
    public async Task DelegateOverload_DifferentArity_DispatchesByLengthRange()
    {
        var (result, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System;
            namespace App;

            [Transpile]
            public sealed class Bus
            {
                public void Subscribe(Action handler) { }
                public void Subscribe(Action<int> handler) { }
            }
            """
        );

        var output = result["app/bus.ts"];

        var wider = output.IndexOf(
            "if (args.length === 1 && typeof args[0] === \"function\" && args[0].length >= 1) {",
            StringComparison.Ordinal
        );

        var narrower = output.IndexOf(
            "if (args.length === 1 && typeof args[0] === \"function\" && args[0].length < 1) {",
            StringComparison.Ordinal
        );

        await Assert.That(wider).IsGreaterThan(-1);
        await Assert.That(narrower).IsGreaterThan(wider);
        await Assert.That(output).Contains("this.subscribeActionOfInt32(");
        await Assert.That(output).Contains("this.subscribeAction(");

        await Assert
            .That(diagnostics.Count(d => d.Code == DiagnosticCodes.AmbiguousRuntimeDispatch))
            .IsEqualTo(0);
    }
}
