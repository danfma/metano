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
    /// type argument, and a struct argument reached only through the default. A
    /// non-generic struct's constructor stores no default for a generic struct
    /// field, so <c>default(Holder)</c> still reports <c>P</c>.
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

    private const string UndescribedSites = """
        [Transpile]
        public struct Prop<T>
        {
            private T _value;

            public Prop(T value)
            {
                _value = value;
            }

            public T Value => _value;
        }

        [Transpile]
        public struct Opt<T>
        {
            private T _v;

            public Opt(T v)
            {
                _v = v;
            }

            public T V => _v;

            public static Opt<T> operator +(Opt<T> a, Opt<T> b) => default;

            public static explicit operator Opt<T>(int x) => default;

            public Opt<T> Reset() => default;
        }

        [Transpile]
        public class Cache<T>
            where T : struct
        {
            public static Prop<T> Seed;

            static Cache()
            {
                Seed = default;
            }
        }

        [Transpile]
        public class Matcher<T>
            where T : struct
        {
            public bool Matches(object value) => value is T;

            public Prop<T> Own() => default;

            [Transpile]
            public class Inner
            {
                public Prop<T> Read() => default;
            }
        }

        [Transpile, PlainObject]
        public record Dto<T>(int N)
            where T : struct
        {
            public Prop<T> Read() => default;
        }

        [Transpile]
        public static class Sites
        {
            public static int Param<U>(Prop<U> p = default)
                where U : struct => 1;

            public static (int, int) Tuple() => default(Prop<(int, int)>).Value;
        }
        """;

    /// <summary>
    /// Sites no descriptor of the zero value's type argument reaches: an operator,
    /// a conversion and a static constructor take no hidden parameter; a type
    /// parameter owned by a type gains no slot for a zero value alone (the struct's
    /// own member, a <c>[PlainObject]</c> member); a nested class holds no slot of
    /// its outer class; a parameter default runs before the descriptors are bound;
    /// and a value tuple has no descriptor with a default. Each reads none and
    /// reports the field it leaves unset; only a class reified for its own runtime
    /// question passes its slot.
    /// </summary>
    [Test]
    public async Task UndescribedSites_ReportTheUnsetFieldWithoutReifying()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(UndescribedSites);

        var opt = files["opt.ts"];

        await Assert.That(opt).Contains("static __add<T>(a: Opt<T>, b: Opt<T>): Opt<T> {");
        await Assert.That(opt).Contains("reset(): Opt<T> {\n    return Opt.$default<T>();");
        await Assert.That(opt).DoesNotContain("$typeArguments$Opt");
        await Assert.That(opt).DoesNotContain("T$type");

        await Assert.That(files["cache.ts"]).Contains("Cache.seed = Prop.$default<T>();");

        var matcher = files["matcher.ts"];

        await Assert
            .That(matcher)
            .Contains("return Prop.$default<T>([this.$typeArguments$Matcher[0]]);");

        await Assert.That(matcher).Contains("read(): Prop<T> {\n    return Prop.$default<T>();");

        await Assert.That(files["dto.ts"]).Contains("return Prop.$default<T>();");

        var sites = files["sites.ts"];

        await Assert
            .That(sites)
            .Contains("static param<U>(p: Prop<U> = Prop.$default<U>()): number {");

        await Assert.That(sites).Contains("return Prop.$default<[number, number]>().value;");

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        await Assert
            .That(
                diagnostics.Where(d =>
                    d.Code == DiagnosticCodes.ReifiedParameterOnInteropSurface
                    && !d.Message.Contains("'Matcher'")
                )
            )
            .IsEmpty();

        await Assert
            .That(
                diagnostics
                    .Where(d => d.Code == DiagnosticCodes.UnsupportedFeature)
                    .Select(d => d.Message)
                    .Distinct()
            )
            .IsEquivalentTo([
                "'default(Opt<T>)' has no target default for field '_v'.",
                "'default(Prop<T>)' has no target default for field '_value'.",
                "'default(Prop<U>)' has no target default for field '_value'.",
                "'default(Prop<(int, int)>)' has no target default for field '_value'.",
            ]);
    }

    /// <summary>
    /// A nested generic struct field whose argument is built from the enclosing
    /// struct's type parameter (<c>Prop&lt;Box&lt;T&gt;&gt;</c>) reads that parameter
    /// through the argument's descriptor.
    /// </summary>
    [Test]
    public async Task NestedCompositeArgument_ReadsTheEnclosingTypeArgument()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile, EmitInFile("wraps")]
            public struct Box<T>
            {
                public T V;
            }

            [Transpile, EmitInFile("wraps")]
            public struct Prop<T>
            {
                private T _value;

                public T Value => _value;
            }

            [Transpile, EmitInFile("wraps")]
            public struct Wrap<T>
            {
                public Prop<Box<T>> Inner;
            }

            [Transpile, EmitInFile("wraps")]
            public static class Use
            {
                public static string Run() => $"{default(Wrap<int>).Inner.Value.V}";
            }
            """
        );

        await Assert.That(files["wraps.ts"]).Contains("Wrap.$default<number>([Int32Type])");

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEmpty();

        var driver = """
            import { Use } from './wraps.ts';

            console.log(Use.run());
            """;

        await Assert.That(await Support.BunTestRunner.Run(files, driver)).IsEqualTo("0");
    }

    /// <summary>
    /// A struct of a referenced assembly reads no zero-value arguments in this
    /// compilation, so a generic method spelling its default gains no hidden
    /// parameter and reports the field it leaves unset.
    /// </summary>
    [Test]
    public async Task ReferencedStruct_TakesNoZeroValueArguments()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            """
            [assembly: TranspileAssembly]
            [assembly: EmitPackage("lib")]

            public struct Prop<T>
            {
                private T _value;

                public Prop(T value)
                {
                    _value = value;
                }

                public T Value => _value;
            }
            """,
            """
            [Transpile]
            public static class Uses
            {
                public static Prop<U> Make<U>()
                    where U : struct => default;
            }
            """
        );

        await Assert.That(files["uses.ts"]).Contains("static make<U>(): Prop<U> {");
        await Assert.That(files["uses.ts"]).Contains("return Prop.$default<U>();");

        await Assert
            .That(diagnostics.Select(d => d.Message))
            .Contains("'default(Prop<U>)' has no target default for field '_value'.");
    }

    /// <summary>
    /// An <c>[EmitPackage]</c> library's exported method, and a method implementing a
    /// generic method of an exported interface (even from an internal class), take no
    /// hidden parameter for a zero value: the
    /// zero value reads <c>UnknownType</c> and reports MS0001, and an exported caller
    /// of a helper that does take one passes <c>UnknownType</c> on (MS0001, not
    /// MS0054).
    /// </summary>
    [Test]
    public async Task ClosedMethods_ReportTheZeroValueInsteadOfAnUnreifiableParameter()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [assembly: TranspileAssembly]
            [assembly: EmitPackage("lib")]

            public struct Prop<T>
            {
                private T _value;

                public T Value => _value;
            }

            public interface IFactory
            {
                object Zero<U>()
                    where U : struct;
            }

            public static class Make
            {
                public static Prop<U> Zero<U>()
                    where U : struct => default;

                internal static Prop<U> Inner<U>()
                    where U : struct => default;

                public static Prop<U> Outer<U>()
                    where U : struct => Inner<U>();
            }

            public sealed class Factory : IFactory
            {
                public object Zero<U>()
                    where U : struct => default(Prop<U>);
            }

            [Transpile]
            internal sealed class HiddenFactory : IFactory
            {
                public object Zero<U>()
                    where U : struct => default(Prop<U>);
            }
            """
        );

        var make = files["make.ts"];

        await Assert.That(make).Contains("static zero<U>(): Prop<U> {");
        await Assert.That(make).Contains("static inner<U>(U$type: RuntimeType<U>): Prop<U> {");
        await Assert.That(make).Contains("static outer<U>(): Prop<U> {");
        await Assert.That(files["factory.ts"]).Contains("zero<U>(): Object {");
        await Assert.That(files["hidden-factory.ts"]).Contains("zero<U>(): Object {");

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        var messages = diagnostics.Select(d => d.Message).ToList();

        await Assert
            .That(messages)
            .Contains("'default(Prop<U>)' has no target default for field '_value'.");

        await Assert
            .That(messages)
            .Contains(
                "'Make.Outer' cannot take hidden type-argument descriptors, so the zero "
                    + "values it reaches leave the fields typed by those arguments null."
            );
    }

    /// <summary>
    /// A nullable value type argument's default is <c>null</c>, which a zero value
    /// gives without its descriptor; a value tuple or <c>KeyValuePair</c> argument
    /// has no descriptor with a zero value, so a nested field built from one reads
    /// <c>UnknownType</c> and reports MS0001.
    /// </summary>
    [Test]
    public async Task NullableAndTupleArguments_ReadNoDescriptorOfTheirDefault()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System.Collections.Generic;

            [Transpile, EmitInFile("probes")]
            public struct Prop<T>
            {
                private T _value;

                public T Value => _value;
            }

            [Transpile, EmitInFile("probes")]
            public struct Wrap<T>
                where T : struct
            {
                public T Tag;
                public Prop<T?> Inner;
                public Prop<(T, int)> Pair;
                public Prop<KeyValuePair<T, int>> Entry;
            }

            [Transpile, EmitInFile("probes")]
            public static class Use
            {
                static string Of<U>()
                    where U : struct => default(Prop<U?>).Value is null ? "null" : "set";

                public static string Run() =>
                    $"{Of<int>()} {(default(Wrap<int>).Inner.Value is null ? "null" : "set")} {default(Wrap<int>).Tag}";
            }
            """
        );

        var probes = files["probes.ts"];

        await Assert.That(probes).Contains("static of<U>(): string {");
        await Assert.That(probes).Contains("pair: Prop.$default<[T, number]>([UnknownType]),");
        await Assert
            .That(probes)
            .Contains("entry: Prop.$default<readonly [T, number]>([UnknownType]),");

        await Assert
            .That(
                diagnostics
                    .Where(d => d.Code == DiagnosticCodes.UnsupportedFeature)
                    .Select(d => d.Message)
                    .Distinct()
            )
            .IsEquivalentTo([
                "'default(Wrap<int>)' has no target default for fields 'Pair', 'Entry'.",
            ]);

        var driver = """
            import { Use } from './probes.ts';

            console.log(Use.run());
            """;

        await Assert.That(await Support.BunTestRunner.Run(files, driver)).IsEqualTo("null null 0");
    }

    /// <summary>
    /// A slot-reified struct's zero value stores its slot even where no argument is
    /// described, so a runtime question over the type parameter reads
    /// <c>UnknownType</c> instead of failing on a missing slot.
    /// </summary>
    [Test]
    public async Task SlotReifiedStruct_StoresItsSlotWhenNoArgumentIsDescribed()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile, EmitInFile("slots")]
            public struct Slot<T>
            {
                private T _value;

                public bool Holds(object o) => o is T;
            }

            [Transpile, EmitInFile("slots")]
            public static class Use
            {
                static bool Check<U>(object o, Slot<U> s = default) => s.Holds(o);

                public static string Run() => $"{Check<int>(1)}";
            }
            """
        );

        await Assert.That(files["slots.ts"]).Contains("Slot.$default<U>([UnknownType])");

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        var driver = """
            import { Use } from './slots.ts';

            console.log(Use.run());
            """;

        await Assert.That(await Support.BunTestRunner.Run(files, driver)).IsEqualTo("True");
    }

    private const string NestedInGenericClass = """
        [Transpile, EmitInFile("nested")]
        public class Outer<T>
        {
            [Transpile, EmitInFile("nested")]
            public struct Inner<U>
            {
                public U V;
                public T W;
            }

            [Transpile, EmitInFile("nested")]
            public struct Own<U>
            {
                public U V;
            }
        }

        [Transpile, EmitInFile("nested")]
        public struct Holder<X>
        {
            public Outer<X>.Inner<int> F;
        }

        [Transpile, EmitInFile("nested")]
        public class Gen<T>
        {
            [Transpile, EmitInFile("nested")]
            public struct Tagged<U>
            {
                public U V;
                public T W;

                public bool Holds(object o) => o is U;
            }
        }

        [Transpile, EmitInFile("nested")]
        public class Deep<T>
        {
            [Transpile, EmitInFile("nested")]
            public class Mid<M>
            {
                [Transpile, EmitInFile("nested")]
                public struct Leaf<U>
                {
                    public U A;
                    public T B;
                    public M C;
                }
            }
        }

        [Transpile, EmitInFile("nested")]
        public static class Nested
        {
            public static string Run()
            {
                var tagged = default(Gen<int>.Tagged<long>);
                var leaf = default(Deep<int>.Mid<long>.Leaf<double>);

                return $"{default(Outer<string>.Inner<int>).V}|{default(Outer<int>.Inner<string>).W}"
                    + $"|{default(Outer<string>.Own<int>).V}|{Open<string, bool>().V}"
                    + $"|{default(Holder<long>).F.W}|{OpenInner<double, bool>().W}"
                    + $"|{tagged.W}:{tagged.V}:{tagged.Holds(3L)}:{tagged.Holds(3)}"
                    + $"|{leaf.A}:{leaf.B}:{leaf.C}";
            }

            public static Outer<A>.Own<B> Open<A, B>() => default(Outer<A>.Own<B>);

            public static Outer<A>.Inner<B> OpenInner<A, B>() => default(Outer<A>.Inner<B>);
        }
        """;

    /// <summary>
    /// A struct nested in a generic class declares its container's type parameters
    /// ahead of its own (#436), and so does its <c>$default</c> (#911): the factory,
    /// its descriptor tuple and every call site take the same list, and a field typed
    /// by the container's parameter reads that argument's default.
    /// </summary>
    [Test]
    public async Task NestedInGenericClass_DefaultFactoryTakesTheContainersTypeArguments()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(NestedInGenericClass);

        var nested = files["nested.ts"];

        await Assert
            .That(nested)
            .Contains(
                "static $default<T, U>($typeArgs?: readonly [RuntimeType<T>, RuntimeType<U>]): Outer$Inner<T, U>"
            );

        await Assert.That(nested).Contains("w: ($typeArgs?.[0]?.default?.() ?? null)");

        await Assert
            .That(nested)
            .Contains("Outer$Inner.$default<number, string>([Int32Type, UnknownType])");

        await Assert.That(nested).Contains("Outer$Own.$default<A, B>([UnknownType, B$type])");

        await Assert
            .That(nested)
            .Contains(
                "f: Outer$Inner.$default<X, number>([($typeArgs?.[0] ?? UnknownType), Int32Type])"
            );

        await Assert
            .That(nested)
            .Contains(
                "Deep$Mid$Leaf.$default<number, bigint, number>([Int32Type, Int64Type, DoubleType])"
            );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEmpty();
    }

    /// <summary>
    /// A slot-reified nested struct's zero value stores only its own type arguments,
    /// as its construction does, and a specialized descriptor, which carries its own
    /// arguments only, gives the container's positions <c>UnknownType</c> (#911).
    /// </summary>
    [Test]
    public async Task NestedInGenericClass_SlotAndDescriptorKeepTheirOwnTypeArguments()
    {
        var nested = TranspileHelper.Transpile(NestedInGenericClass)["nested.ts"];

        await Assert
            .That(nested)
            .Contains(
                "Object.defineProperty(instance, \"$typeArguments$Tagged\", { value: $typeArgs?.slice(1), enumerable: false });"
            );

        await Assert
            .That(nested)
            .Contains(
                "default: (typeArguments) => Outer$Inner.$default((typeArguments === undefined ? undefined : [UnknownType, ...typeArguments]) as readonly [RuntimeType<unknown>, RuntimeType<unknown>] | undefined)"
            );
    }

    [Test]
    public async Task NestedInGenericClass_TypeChecksUnderStrict()
    {
        var files = TranspileHelper.Transpile(NestedInGenericClass);

        var (exitCode, errors) = await Support.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        await Assert.That(errors).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    [Test]
    public async Task NestedInGenericClass_ZeroValuesMatchTheCSharpDefaults()
    {
        var files = TranspileHelper.Transpile(NestedInGenericClass);

        var driver = """
            import { Nested } from './nested.ts';

            console.log(Nested.run());
            """;

        // Inner.V | Inner.W | Own.V | Open.V | Holder.F.W | OpenInner.W
        // | Tagged W:V:Holds(long):Holds(int) | Leaf A:B:C
        await Assert
            .That(await Support.BunTestRunner.Run(files, driver))
            .IsEqualTo("0|0|0|False|0|0|0:0:True:False|0:0:0");
    }

    private const string NonGenericNestedInGenericClass = """
        [Transpile, EmitInFile("plain")]
        public class Outer<A>
        {
            [Transpile, EmitInFile("plain")]
            public struct Plain
            {
                public A W;
            }
        }

        [Transpile, EmitInFile("plain")]
        public struct Holder<X>
        {
            public Outer<X>.Plain N;
            public X Other;
        }

        [Transpile, EmitInFile("plain")]
        public static class Use
        {
            public static string Run() => $"{default(Holder<int>).Other}";
        }
        """;

    /// <summary>
    /// A struct with no type parameters of its own, nested in a generic class, takes
    /// no type arguments in its zero value, so a field of it whose container-typed
    /// field stays unset is still reported (#911).
    /// </summary>
    [Test]
    public async Task NonGenericStructNestedInGenericClass_StillReportsItsUnsetField()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            NonGenericNestedInGenericClass
        );

        await Assert
            .That(
                diagnostics.Where(d =>
                    d.Code == DiagnosticCodes.UnsupportedFeature && d.Message.Contains("field 'N'")
                )
            )
            .IsNotEmpty();
    }

    private const string NestedUnderTranspileAssembly = """
        [assembly: TranspileAssembly]

        public class NC
        {
            public struct Opt<U>
            {
                public U V;
                public static Opt<U> None => default;
                public static readonly Opt<U> Empty = default;
            }

            public class Mid
            {
                public struct Deep<U>
                {
                    public U V;
                    public static Deep<U> None => default;
                }
            }

            public struct Point
            {
                public int X;

                public Point(int x)
                {
                    X = x;
                }

                public static Point Origin => default;
            }

            private struct Secret<U>
            {
                public U V;
                public static Secret<U> None => default;
            }

            [Ignore]
            public struct Skipped
            {
                public int X;

                public Skipped(int x)
                {
                    X = x;
                }

                public static Skipped Zero => default;
            }

            public static string Peek() => $"{Secret<int>.None.V}";
        }

        public class Outer<T>
        {
            public struct Opt<U>
            {
                public U V;
                public static Opt<U> None => default;
                public static readonly Opt<U> Empty = default;
            }
        }

        public struct OD<T>
        {
            public struct Opt<U>
            {
                public U V;
                public static Opt<U> None => default;
                public static readonly Opt<U> Empty = default;
            }
        }

        public static class Use
        {
            public static string Run() =>
                $"{NC.Opt<int>.None.V}|{NC.Opt<int>.Empty.V}|{NC.Mid.Deep<int>.None.V}"
                + $"|{NC.Point.Origin.X}|{Outer<long>.Opt<int>.None.V}"
                + $"|{Outer<long>.Opt<int>.Empty.V}|{OD<long>.Opt<int>.None.V}"
                + $"|{OD<long>.Opt<int>.Empty.V}|{NC.Peek()}";
        }
        """;

    /// <summary>
    /// Under <c>[assembly: TranspileAssembly]</c>, a struct nested in another type
    /// without a <c>[Transpile]</c> of its own declares the <c>$default</c> its
    /// static members' target-typed <c>default</c> calls (#914): the module loads,
    /// and the zero value that reads the struct's own type parameter reports its
    /// unset field (MS0001) and reads <c>null</c>, as with <c>[Transpile]</c>.
    /// </summary>
    [Test]
    public async Task NestedStructWithoutTranspile_UnderTranspileAssembly_DeclaresItsDefault()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            NestedUnderTranspileAssembly
        );

        await Assert
            .That(files["nc.ts"])
            .Contains("static $default<U>($typeArgs?: readonly [RuntimeType<U>]): NC$Opt<U> {");
        await Assert
            .That(files["nc.ts"])
            .Contains(
                "static $default<U>($typeArgs?: readonly [RuntimeType<U>]): NC$Mid$Deep<U> {"
            );
        await Assert.That(files["nc.ts"]).Contains("static $default(): NC$Point {");
        await Assert
            .That(files["nc.ts"])
            .Contains("static $default<U>($typeArgs?: readonly [RuntimeType<U>]): NC$Secret<U> {");
        await Assert.That(files["nc.ts"]).DoesNotContain("Skipped");
        await Assert.That(files["outer.ts"]).Contains("static $default<T, U>(");
        await Assert.That(files["od.ts"]).Contains("static $default<T, U>(");

        await Assert
            .That(
                diagnostics
                    .Where(d => d.Code == DiagnosticCodes.UnsupportedFeature)
                    .Select(d => d.Message)
                    .Distinct()
            )
            .IsEquivalentTo([
                "'default(NC.Opt<U>)' has no target default for field 'V'.",
                "'default(NC.Mid.Deep<U>)' has no target default for field 'V'.",
                "'default(NC.Secret<U>)' has no target default for field 'V'.",
                "'default(Outer<T>.Opt<U>)' has no target default for field 'V'.",
                "'default(OD<T>.Opt<U>)' has no target default for field 'V'.",
            ]);

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        var driver = """
            import { Use } from './use.ts';

            console.log(Use.run());
            """;

        await Assert
            .That(await Support.BunTestRunner.Run(files, driver))
            .IsEqualTo("null|null|null|0|null|null|null|null|null");
    }
}
