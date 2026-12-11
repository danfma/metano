using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// <c>default(S&lt;T&gt;)</c> of a generic struct that stores a type parameter
/// in a field (#851): the struct reifies that parameter, so its zero value
/// (<c>$default</c>) gives the field the type argument's default, a concrete
/// one at a closed site and the caller's reified argument in generic code.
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
    public async Task ReifiedStructs_WarnAboutTheHiddenTypeArgumentsParameter()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(Source);

        await Assert
            .That(
                diagnostics
                    .Where(d => d.Code == DiagnosticCodes.ReifiedParameterOnInteropSurface)
                    .Select(d => d.Message.Split('\'')[1])
            )
            .IsEquivalentTo(["Prop", "Auto", "Ctor", "Outer"]);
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
