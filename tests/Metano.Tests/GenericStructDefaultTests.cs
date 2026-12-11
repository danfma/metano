using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// <c>default(S&lt;T&gt;)</c> of a generic struct that stores a type parameter
/// in a field (#851): its zero value (<c>$default</c>) takes the type arguments
/// and gives the field the argument's default, a concrete one at a closed site
/// and the caller's reified argument in generic code. The struct's
/// construction is not reified for it.
/// </summary>
public class GenericStructDefaultTests
{
    private const string Source = """
        [Transpile, EmitInFile("probes")]
        public struct Prop<T>
        {
            private T _value;

            public T Value => _value;
        }

        [Transpile, EmitInFile("probes")]
        public struct Auto<T>
        {
            public T Item { get; set; }
        }

        [Transpile, EmitInFile("probes")]
        public struct Ctor<T>
        {
            public T V;
            public int K;

            public Ctor(T v)
            {
                V = v;
                K = 1;
            }
        }

        [Transpile, EmitInFile("probes")]
        public struct Outer<T>
        {
            public Prop<T> Inner;
            public int N;
        }

        [Transpile, EmitInFile("probes")]
        public struct Pair
        {
            public int A;
            public string? B;
        }

        [Transpile, EmitInFile("probes")]
        public static class Defaults
        {
            public static string Run()
            {
                var number = default(Prop<int>);
                var text = default(Prop<string>);
                var pair = default(Prop<Pair>);
                Prop<long> wide = default;
                var auto = default(Auto<double>);
                var built = default(Ctor<int>);
                var nested = default(Outer<int>);

                return $"{number.Value}|{text.Value is null}|{pair.Value.A}|{pair.Value.B is null}"
                    + $"|{wide.Value}|{auto.Item}|{built.V}:{built.K}|{Open<int>().Value}"
                    + $"|{Open<bool>().Value}|{nested.Inner.Value}:{nested.N}";
            }

            public static Prop<T> Open<T>() => default(Prop<T>);
        }
        """;

    [Test]
    public async Task ClosedAndOpenArguments_BuildTheZeroValueThroughTheDefaultFactory()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(Source);

        var probes = files["probes.ts"];

        await Assert.That(probes).Contains("const number = Prop.$default<number>([Int32Type]);");

        await Assert
            .That(probes)
            .Contains("const pair = Prop.$default<Pair>([Pair.$runtimeType]);");

        await Assert.That(probes).Contains("const wide = Prop.$default<bigint>([Int64Type]);");
        await Assert.That(probes).Contains("return Prop.$default<T>([T$type]);");
        await Assert.That(probes).Contains("_value: ($typeArgs?.[0]?.default?.() ?? null)");

        await Assert
            .That(probes)
            .Contains("inner: Prop.$default<T>([($typeArgs?.[0] ?? UnknownType)])");

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEmpty();
    }

    [Test]
    public async Task ZeroValueArguments_LeaveTheConstructionUnreified()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(Source);

        await Assert
            .That(
                diagnostics.Where(d => d.Code == DiagnosticCodes.ReifiedParameterOnInteropSurface)
            )
            .IsEmpty();

        await TranspileHelper.AssertGolden("generic-struct-zero-value.ts", files["probes.ts"]);
    }

    [Test]
    public async Task Output_TypeChecksUnderStrict()
    {
        var files = TranspileHelper.Transpile(Source);

        var (exitCode, errors) = await Support.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        await Assert.That(errors).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    [Test]
    public async Task ZeroValues_MatchTheCSharpDefaults()
    {
        var files = TranspileHelper.Transpile(Source);

        var driver = """
            import { Defaults } from './probes.ts';

            console.log(Defaults.run());
            """;

        await Assert
            .That(await Support.BunTestRunner.Run(files["probes.ts"], driver))
            .IsEqualTo("0|True|0|True|0|0|0:0|0|False|0:0");
    }

    private const string StaticDefaults = """
        [Transpile, EmitInFile("statics")]
        public struct Opt<T>
        {
            private T _value;
            private bool _has;

            public Opt(T value)
            {
                _value = value;
                _has = true;
            }

            public static Opt<T> None => default;

            public static readonly Opt<T> Empty = default;

            public T Value => _value;

            public bool Has => _has;
        }

        [Transpile, EmitInFile("statics")]
        public static class Cache<T>
        {
            public static Opt<T> Empty = default;
        }

        [Transpile, EmitInFile("statics")]
        public static class Use
        {
            public static string Run() =>
                $"{Opt<int>.None.Has}|{Opt<int>.Empty.Has}|{Cache<int>.Empty.Has}|{new Opt<int>(2).Value}";
        }
        """;

    /// <summary>
    /// A static property or field reading its own type's parameter has no
    /// descriptor to pass: its zero value takes none and reports the field it
    /// leaves unset, and the module still loads.
    /// </summary>
    [Test]
    public async Task StaticDefaultOfItsOwnTypeParameter_ReportsTheUnsetFieldAndLoads()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(StaticDefaults);

        var statics = files["statics.ts"];

        await Assert.That(statics).Contains("return Opt.$default<T>();");
        await Assert
            .That(statics)
            .Contains("static readonly empty = /* @__PURE__ */ Opt.$default<T>()");
        await Assert.That(statics).Contains("static empty = /* @__PURE__ */ Opt.$default<T>()");
        await Assert.That(statics).DoesNotContain("([($typeArgs");

        await Assert
            .That(
                diagnostics
                    .Where(d => d.Code == DiagnosticCodes.UnsupportedFeature)
                    .Select(d => d.Message)
            )
            .IsEquivalentTo(
                Enumerable.Repeat("'default(Opt<T>)' has no target default for field '_value'.", 3)
            );

        // Bun runs the module without type-checking it: a static member typed by
        // its class's own type parameter is TS2302 under tsc whatever its body.
        var driver = """
            import { Use } from './statics.ts';

            console.log(Use.run());
            """;

        await Assert
            .That(await Support.BunTestRunner.Run(files, driver))
            .IsEqualTo("False|False|False|2");
    }

    private const string ZeroValueSites = """
        [Transpile, EmitInFile("shapes")]
        public struct Prop<T>
        {
            private T _value;

            public Prop(T value)
            {
                _value = value;
            }

            public T Value => _value;
        }

        [Transpile, EmitInFile("shapes")]
        public struct Outer<T>
        {
            public Prop<T> Inner;
            public int N;
        }

        [Transpile, EmitInFile("shapes")]
        public struct Pair
        {
            public int A;
        }

        [Transpile, EmitInFile("shapes")]
        public struct Holder
        {
            public Prop<int> P;
        }

        [Transpile, EmitInFile("shapes")]
        public static class Shapes
        {
            public static string Run() =>
                $"{new Prop<int>().Value}|{Param()}|{default(Outer<long>).Inner.Value}"
                + $"|{default(Outer<string>).Inner.Value is null}|{default(Prop<Pair>).Value.A}"
                + $"|{default(Prop<int[]>).Value is null}";

            public static int Param(Prop<int> p = default) => p.Value;

            public static Holder Hold() => default;
        }
        """;

    /// <summary>
    /// The other sites of a zero value: <c>new S&lt;int&gt;()</c> through the
    /// implicit constructor of a struct that declares one, a parameter's
    /// <c>= default</c>, a nested struct that declares a constructor, a reference
    /// type argument, and a struct argument reached only through the default.
    /// </summary>
    [Test]
    public async Task ZeroValueSites_PassTheArgumentsTheZeroValueReads()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(ZeroValueSites);

        var shapes = files["shapes.ts"];

        await Assert.That(shapes).Contains("${Prop.$default<number>([Int32Type]).value}");
        await Assert.That(shapes).Contains("p: Prop<number> = Prop.$default<number>([Int32Type])");
        await Assert.That(shapes).Contains("Outer.$default<string>().inner.value");
        await Assert.That(shapes).Contains("Prop.$default<Pair>([Pair.$runtimeType])");
        await Assert.That(shapes).Contains("Prop.$default<number[]>().value");

        await Assert
            .That(
                diagnostics
                    .Where(d => d.Severity != MetanoDiagnosticSeverity.Info)
                    .Select(d => d.Message)
            )
            .IsEquivalentTo(["'default(Holder)' has no target default for field 'P'."]);

        var driver = """
            import { Shapes } from './shapes.ts';

            console.log(Shapes.run());
            """;

        await Assert
            .That(await Support.BunTestRunner.Run(files, driver))
            .IsEqualTo("0|0|0|True|0|True");
    }

    [Test]
    public async Task StructWithoutTypeParameterField_IsNotReified()
    {
        var files = TranspileHelper.Transpile(
            """
            [Transpile]
            public struct Tagged<T>
            {
                public int Count;
                public T[]? Items;
            }

            [Transpile]
            public static class Defaults
            {
                public static int Run() => default(Tagged<int>).Count;
            }
            """
        );

        await Assert.That(files["defaults.ts"]).Contains("return new Tagged<number>().count;");
        await Assert.That(files["tagged.ts"]).Contains("  constructor() {");
        await Assert.That(files["tagged.ts"]).DoesNotContain("$typeArgs");
    }

    [Test]
    public async Task PlainObjectStruct_IsNotReifiedAndKeepsReporting()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [PlainObject, Transpile]
            public struct Dto<T>
            {
                public T Data;
            }

            [Transpile]
            public static class Defaults
            {
                public static int Run() => default(Dto<int>).Data;
            }
            """
        );

        await Assert.That(files["dto.ts"]).Contains("export interface Dto<T> {");
        await Assert.That(files["defaults.ts"]).DoesNotContain("$default");

        await Assert
            .That(
                diagnostics
                    .Where(d => d.Code == DiagnosticCodes.UnsupportedFeature)
                    .Select(d => d.Message)
            )
            .IsEquivalentTo([
                "'default(Dto<int>)' has no literal in the target: it is left as an unresolved placeholder.",
            ]);

        await Assert
            .That(
                diagnostics.Where(d => d.Code == DiagnosticCodes.ReifiedParameterOnInteropSurface)
            )
            .IsEmpty();
    }

    [Test]
    public async Task Dart_KeepsReportingTheUnsetField()
    {
        var (_, diagnostics) = DartTranspileHelper.Transpile(
            """
            [Transpile]
            public struct Prop<T>
            {
                private T _value;

                public T Value => _value;
            }

            [Transpile]
            public static class Defaults
            {
                public static int Run() => default(Prop<int>).Value;
            }
            """
        );

        await Assert
            .That(
                diagnostics
                    .Where(d => d.Code == DiagnosticCodes.UnsupportedFeature)
                    .Select(d => d.Message)
            )
            .IsEquivalentTo(["'default(Prop<int>)' has no target default for field '_value'."]);
    }
}
