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

        await Assert.That(probes).Contains("const pair = Prop.$default<Pair>([Pair$runtimeType]);");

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
        await Assert.That(shapes).Contains("Prop.$default<Pair>([Pair$runtimeType])");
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
        await Assert.That(files["tagged.ts"]).DoesNotContain("typeArgumentOf");
        await Assert.That(files["tagged.ts"]).DoesNotContain("specializeClass");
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
    /// parameter owned by a type does not start carrying its type arguments for a zero
    /// value alone (the struct's own member, a <c>[PlainObject]</c> member); a parameter
    /// default runs before the descriptors are bound;
    /// and a value tuple has no descriptor with a default. Each reads none and
    /// reports the field it leaves unset; only a class reified for its own runtime
    /// question passes the argument it carries.
    /// </summary>
    [Test]
    public async Task UndescribedSites_ReportTheUnsetFieldWithoutReifying()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(UndescribedSites);

        var opt = files["opt.ts"];

        await Assert.That(opt).Contains("static __add<T>(a: Opt<T>, b: Opt<T>): Opt<T> {");
        await Assert.That(opt).Contains("reset(): Opt<T> {\n    return Opt.$default<T>();");
        await Assert.That(opt).DoesNotContain("typeArgumentOf");
        await Assert.That(opt).DoesNotContain("specializeClass");
        await Assert.That(opt).DoesNotContain("T$type");

        await Assert.That(files["cache.ts"]).Contains("Cache.seed = Prop.$default<T>();");

        var matcher = files["matcher.ts"];

        await Assert
            .That(matcher)
            .Contains("return Prop.$default<T>([typeArgumentOf<T>(this, Matcher, 0)]);");

        await Assert.That(files["dto.ts"]).Contains("return Prop.$default<T>();");

        var sites = files["sites.ts"];

        await Assert
            .That(sites)
            .Contains("static param<U extends {}>(p: Prop<U> = Prop.$default<U>()): number {");

        await Assert.That(sites).Contains("return Prop.$default<[number, number]>().value;");

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        await Assert
            .That(
                diagnostics.Where(d => d.Code == DiagnosticCodes.ReifiedParameterOnInteropSurface)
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

    [Test]
    public async Task ANestedClassOfACarryingOne_WarnsAboutTheFieldItLeavesUnset()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile]
            public struct Prop<T>
            {
                private T _value;

                public T Value => _value;
            }

            [Transpile]
            public class Matcher<T>
                where T : struct
            {
                public bool Matches(object value) => value is T;

                [Transpile]
                public class Inner
                {
                    public Prop<T> Read() => default;
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        await Assert
            .That(
                diagnostics
                    .Where(d => d.Code == DiagnosticCodes.UnsupportedFeature)
                    .Select(d => d.Message)
            )
            .IsEquivalentTo(["'default(Prop<T>)' has no target default for field '_value'."]);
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

        await Assert.That(files["uses.ts"]).Contains("static make<U extends {}>(): Prop<U> {");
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

        await Assert.That(make).Contains("static zero<U extends {}>(): Prop<U> {");

        await Assert
            .That(make)
            .Contains("static inner<U extends {}>(U$type: RuntimeType<U>): Prop<U> {");

        await Assert.That(make).Contains("static outer<U extends {}>(): Prop<U> {");
        await Assert.That(files["factory.ts"]).Contains("zero<U extends {}>(): Object {");
        await Assert.That(files["hidden-factory.ts"]).Contains("zero<U extends {}>(): Object {");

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

        await Assert.That(probes).Contains("static of<U extends {}>(): string {");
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
    /// A carrying struct's zero value is specialized even where no argument is
    /// described, so a runtime question over the type parameter reads
    /// <c>UnknownType</c> instead of failing on a missing argument.
    /// </summary>
    [Test]
    public async Task CarryingStruct_IsSpecializedWhenNoArgumentIsDescribed()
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
    /// A carrying nested struct's zero value stores only its own type arguments,
    /// as its construction does (#911), while its descriptor takes its container's
    /// first, as its <c>$default</c> does, and forwards them unchanged (#915).
    /// </summary>
    [Test]
    public async Task NestedInGenericClass_ZeroValueKeepsItsOwnTypeArguments_DescriptorTakesAll()
    {
        var nested = TranspileHelper.Transpile(NestedInGenericClass)["nested.ts"];

        await Assert
            .That(nested)
            .Contains("Object.create(specializeClass(Gen$Tagged, $typeArgs?.slice(1)).prototype)");

        await Assert
            .That(nested)
            .Contains(
                "default: (typeArguments) => Outer$Inner.$default(typeArguments as readonly [RuntimeType<unknown>, RuntimeType<unknown>] | undefined)"
            );

        await Assert.That(nested).Contains("typeParameters: [\"T\", \"U\"],");
        await Assert.That(nested).Contains("containerArity: 1,");
    }

    private const string ReachedThroughDescriptor = """
        [Transpile, EmitInFile("reached")]
        public struct Box<T>
        {
            public T V;
        }

        [Transpile, EmitInFile("reached")]
        public class Outer<T>
        {
            [Transpile, EmitInFile("reached")]
            public struct Inner<U>
            {
                public U V;
                public T W;
            }

            [Transpile, EmitInFile("reached")]
            public class Cls<U>
            {
                public bool Holds(object o) => o is U;
            }

            [Transpile, EmitInFile("reached")]
            public class Plain { }
        }

        [Transpile, EmitInFile("reached")]
        public class Deep<T>
        {
            [Transpile, EmitInFile("reached")]
            public class Mid<M>
            {
                [Transpile, EmitInFile("reached")]
                public struct Leaf<U>
                {
                    public U A;
                    public T B;
                    public M C;
                }
            }
        }

        [Transpile, EmitInFile("reached")]
        public static class Reached
        {
            public static Box<Outer<A>.Inner<string>> Open<A>() => default;

            public static T Make<T>() where T : new() => new T();

            public static string Run()
            {
                var inner = default(Box<Outer<int>.Inner<string>>);
                var leaf = default(Box<Deep<int>.Mid<long>.Leaf<double>>);
                var made = Make<Outer<int>.Cls<string>>();

                return $"{inner.V.W}|{inner.V.V is null}|{Open<int>().V.W}"
                    + $"|{leaf.V.A}:{leaf.V.B}:{leaf.V.C}"
                    + $"|{made.Holds("x")}:{made.Holds(1)}"
                    + $"|{typeof(Outer<int>.Plain).Name}"
                    + $"|{new Outer<int>.Plain().GetType() == typeof(Outer<int>.Plain)}"
                    + $"|{made.GetType() == typeof(Outer<int>.Cls<string>)}"
                    + $"|{typeof(Outer<int>.Inner<string>) == typeof(Outer<long>.Inner<string>)}";
            }
        }
        """;

    /// <summary>
    /// A type nested in generic classes reached through its descriptor
    /// (<c>default(Box&lt;Outer&lt;int&gt;.Inner&lt;string&gt;&gt;)</c>,
    /// <c>new T()</c>) is specialized over its containers' type arguments too, so a
    /// field typed by a container's parameter reads that argument's default (#915).
    /// </summary>
    [Test]
    public async Task NestedInGenericClass_ReachedThroughADescriptor_MatchesTheCSharpValues()
    {
        var files = TranspileHelper.Transpile(ReachedThroughDescriptor);

        var driver = """
            import { Reached } from './reached.ts';

            console.log(Reached.run());
            """;

        // Inner W:V-is-null | Open W | Leaf A:B:C | Cls Holds(string):Holds(int)
        // | Plain name | Plain GetType | Cls GetType | Inner over two containers
        await Assert
            .That(await Support.BunTestRunner.Run(files, driver))
            .IsEqualTo("0|True|0|0:0:0|True:False|Plain|True|True|False");
    }

    /// <summary>
    /// The descriptor of a type nested in generic classes declares its containers'
    /// type parameters ahead of its own and counts them in <c>containerArity</c>; a
    /// specialization passes their arguments, an open one's descriptor included, and
    /// a carrying class's <c>create</c> constructs it from its own (#915).
    /// </summary>
    [Test]
    public async Task NestedInGenericClass_DescriptorTakesTheContainersTypeArguments()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            ReachedThroughDescriptor
        );

        var reached = files["reached.ts"];

        await Assert
            .That(reached)
            .Contains(
                "specialize<Outer$Inner<A, string>>(Outer$Inner$runtimeType, [A$type, StringType])"
            );

        await Assert
            .That(reached)
            .Contains(
                "specialize<Deep$Mid$Leaf<number, bigint, number>>(Deep$Mid$Leaf$runtimeType, [Int32Type, Int64Type, DoubleType])"
            );

        await Assert.That(reached).Contains("typeParameters: [\"T\", \"M\", \"U\"],");
        await Assert.That(reached).Contains("containerArity: 2,");

        await Assert
            .That(reached)
            .Contains(
                "create: (typeArguments) => new (specializeClass(Outer$Cls, typeArguments?.slice(1) as readonly [RuntimeType<unknown>] | undefined))()"
            );

        await Assert.That(reached).Contains("${Outer$Plain$runtimeType.name}");

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEmpty();
    }

    /// <summary>
    /// A carrying struct's descriptor stands for every construction of its own
    /// type arguments, as its specialization does, so its zero value cannot read a container's:
    /// reached through a descriptor, a field typed by the container's parameter is
    /// reported (#915).
    /// </summary>
    [Test]
    public async Task NestedInGenericClass_CarryingStructReachedThroughADescriptor_ReportsTheField()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile, EmitInFile("slotted")]
            public struct Box<T>
            {
                public T V;
            }

            [Transpile, EmitInFile("slotted")]
            public class Outer<T>
            {
                [Transpile, EmitInFile("slotted")]
                public struct Tagged<U>
                {
                    public U V;
                    public T W;

                    public bool Holds(object o) => o is U;
                }
            }

            [Transpile, EmitInFile("slotted")]
            public static class Use
            {
                public static long Direct() => default(Outer<long>.Tagged<int>).W;

                public static long Boxed() => default(Box<Outer<long>.Tagged<int>>).V.W;
            }
            """
        );

        var reported = diagnostics
            .Where(d => d.Code == DiagnosticCodes.UnsupportedFeature)
            .Select(d => d.Message)
            .ToList();

        await Assert
            .That(reported)
            .IsEquivalentTo([
                "'default(Box<Outer<long>.Tagged<int>>)' has no target default for field 'V'.",
            ]);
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

    /// <summary>
    /// A struct argument reached through a descriptor reads its own zero value, a
    /// nested struct's container argument included, so its fields match .NET and
    /// nothing is reported (#915).
    /// </summary>
    [Test]
    public async Task StructArgumentReachedThroughADescriptor_ReadsItsZeroValue()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile, EmitInFile("args")]
            public struct Box<T>
            {
                public T V;
            }

            [Transpile, EmitInFile("args")]
            public struct Pt2
            {
                public int X;
            }

            [Transpile, EmitInFile("args")]
            public struct Pair<T>
            {
                public T A;
            }

            [Transpile, EmitInFile("args")]
            public class Outer<T>
            {
                [Transpile, EmitInFile("args")]
                public struct Inner<U>
                {
                    public U V;
                    public T W;
                }

                [Transpile, EmitInFile("args")]
                public class Mid
                {
                    [Transpile, EmitInFile("args")]
                    public struct Leaf<U>
                    {
                        public U V;
                        public T W;
                    }
                }
            }

            [Transpile, EmitInFile("args")]
            public static class Use
            {
                public static string Run() =>
                    $"{default(Box<Outer<Pt2>.Inner<string>>).V.W.X}|{default(Box<Pair<int>>).V.A}"
                    + $"|{default(Box<Outer<int>.Mid.Leaf<string>>).V.W}"
                    + $"|{default(Box<Outer<Pair<int>>.Inner<string>>).V.W.A}"
                    + $"|{default(Box<Outer<int?>.Inner<string>>).V.W is null}"
                    + $"|{Generic<long>()}";

                public static string Generic<A>() =>
                    $"{default(Box<Outer<Pair<A>>.Inner<A>>).V.W.A}:{default(Box<Outer<Pair<A>>.Inner<A>>).V.V}";
            }
            """
        );

        var driver = """
            import { Use } from './args.ts';

            console.log(Use.run());
            """;

        // Pt2 container | own Pair | non-generic middle class | Pair container
        // | int? container | generic method over Pair<A>
        await Assert
            .That(await Support.BunTestRunner.Run(files, driver))
            .IsEqualTo("0|0|0|0|True|0:0");

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEmpty();
    }

    /// <summary>
    /// A struct with no type parameters of its own, nested in a generic class, has a
    /// zero value that takes no type arguments, so reached through a descriptor its
    /// container-typed field stays unset and is reported (#915).
    /// </summary>
    [Test]
    public async Task NonGenericNestedStructReachedThroughADescriptor_ReportsTheField()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile, EmitInFile("plain")]
            public struct Box<T>
            {
                public T V;
            }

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
            public static class Use
            {
                public static int Boxed() => default(Box<Outer<int>.Plain>).V.W;
            }
            """
        );

        var reported = diagnostics
            .Where(d => d.Code == DiagnosticCodes.UnsupportedFeature)
            .Select(d => d.Message)
            .ToList();

        await Assert
            .That(reported)
            .IsEquivalentTo([
                "'default(Box<Outer<int>.Plain>)' has no target default for field 'V'.",
            ]);
    }

    /// <summary>
    /// A referenced assembly's descriptor may come from a compiler that passes a
    /// nested struct only its own type arguments, so reached through a descriptor its
    /// container-typed field is reported; a struct nested in no generic class keeps
    /// reading its arguments (#915).
    /// </summary>
    [Test]
    public async Task ReferencedNestedStructReachedThroughADescriptor_ReportsTheField()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            """
            [assembly: TranspileAssembly]
            [assembly: EmitPackage("lib")]

            public class Outer<T>
            {
                public struct Inner<U>
                {
                    public U V;
                    public T W;
                }
            }

            public struct Prop<T>
            {
                public T Value;
            }
            """,
            """
            [Transpile, EmitInFile("uses")]
            public struct Box<T>
            {
                public T V;
            }

            [Transpile, EmitInFile("uses")]
            public static class Uses
            {
                public static long Nested() => default(Box<Outer<long>.Inner<int>>).V.W;

                public static int Plain() => default(Box<Prop<int>>).V.Value;
            }
            """
        );

        var reported = diagnostics
            .Where(d => d.Code == DiagnosticCodes.UnsupportedFeature)
            .Select(d => d.Message)
            .ToList();

        await Assert
            .That(reported)
            .IsEquivalentTo([
                "'default(Box<Outer<long>.Inner<int>>)' has no target default for field 'V'.",
            ]);
    }

    /// <summary>
    /// A <c>decimal</c> or temporal argument's descriptor, in a specialization's
    /// arguments, gives no zero value, so a struct argument taking one, as its own
    /// argument or its container's, leaves the field unset and reports it (#915).
    /// </summary>
    [Test]
    public async Task DecimalOrTemporalArgumentOfAStructArgument_ReportsTheField()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System;

            [Transpile, EmitInFile("temporal")]
            public struct Box<T>
            {
                public T V;
            }

            [Transpile, EmitInFile("temporal")]
            public struct Pair<T>
            {
                public T A;
            }

            [Transpile, EmitInFile("temporal")]
            public class Outer<T>
            {
                [Transpile, EmitInFile("temporal")]
                public struct Inner<U>
                {
                    public U V;
                    public T W;
                }
            }

            [Transpile, EmitInFile("temporal")]
            public static class Use
            {
                public static decimal Own() => default(Box<Pair<decimal>>).V.A;

                public static decimal Container() => default(Box<Outer<decimal>.Inner<string>>).V.W;

                public static DateTime Temporal() => default(Box<Outer<DateTime>.Inner<string>>).V.W;

                public static decimal Direct() => default(Box<decimal>).V;
            }
            """
        );

        var reported = diagnostics
            .Where(d => d.Code == DiagnosticCodes.UnsupportedFeature)
            .Select(d => d.Message)
            .ToList();

        await Assert
            .That(reported)
            .IsEquivalentTo([
                "'default(Box<Pair<decimal>>)' has no target default for field 'V'.",
                "'default(Box<Outer<decimal>.Inner<string>>)' has no target default for field 'V'.",
                "'default(Box<Outer<System.DateTime>.Inner<string>>)' has no target default for field 'V'.",
            ]);
    }

    /// <summary>
    /// A collection built or tested where a container's type parameter has no
    /// descriptor specializes its element over <c>UnknownType</c> there, which the
    /// runtime matches against a closed construction position by position: the
    /// unresolved argument matches anything, the others must agree (#915).
    /// </summary>
    [Test]
    public async Task CollectionOfANestedTypeOverAnUnresolvedParameter_MatchesTheClosedType()
    {
        var files = TranspileHelper.Transpile(
            """
            using System.Collections.Generic;

            [Transpile, EmitInFile("slots")]
            public class Outer<T>
            {
                [Transpile, EmitInFile("slots")]
                public class Cls<U>
                {
                    public bool Holds(object o) => o is U;
                }

                [Transpile, EmitInFile("slots")]
                public class Inner<U> { }

                public static object Obj = new object();

                public static bool HoldsClsOfInt => Obj is List<Cls<int>>;
            }

            [Transpile, EmitInFile("slots")]
            public static class Use
            {
                private static object MakeList<A>() => new List<Outer<A>.Cls<int>>();

                private static object MakeSet<A>() => new HashSet<Outer<A>.Cls<int>>();

                private static object MakeInnerList<A>() => new List<Outer<A>.Inner<string>>();

                private static object MakeNullableList<A>() => new List<Outer<A>.Inner<string>?>();

                private static object MakeListOfLists<A>() =>
                    new List<IReadOnlyList<Outer<A>.Inner<string>>>();

                private static object MakeNestedList<A>() => new List<List<A>>();

                public static string Wrapped() =>
                    $"{MakeNullableList<int>() is List<Outer<int>.Inner<string>?>}|"
                    + $"{MakeListOfLists<int>() is List<IReadOnlyList<Outer<int>.Inner<string>>>}|"
                    + $"{typeof(List<Outer<int>.Inner<string>>).IsAssignableFrom(MakeInnerList<int>().GetType())}|"
                    + $"{MakeNestedList<long>() is List<List<int>>}";

                public static string Run()
                {
                    var built = $"{MakeList<int>() is List<Outer<int>.Cls<int>>}|{MakeSet<int>() is HashSet<Outer<int>.Cls<int>>}";

                    Outer<int>.Obj = new List<Outer<int>.Cls<string>>();
                    var otherOwn = Outer<int>.HoldsClsOfInt;

                    Outer<int>.Obj = new List<Outer<int>.Cls<int>>();
                    var sameOwn = Outer<int>.HoldsClsOfInt;

                    return $"{built}|{otherOwn}|{sameOwn}";
                }
            }
            """
        );

        var driver = """
            import { Use } from './slots.ts';

            console.log(`${Use.run()}|${Use.wrapped()}`);
            """;

        await Assert
            .That(await Support.BunTestRunner.Run(files, driver))
            .IsEqualTo("True|True|False|True|True|True|True|False");
    }

    private const string NestedUnderTranspileAssembly = """
        [assembly: TranspileAssembly]

        public class NC
        {
            public struct Opt<U>
            {
                public U V;
                public static readonly Opt<U> Empty = default;
                public static Opt<U> None => default;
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

            public static string Peek() => $"{Secret<int>.None.V}";
        }

        public class Outer<T>
        {
            public struct Opt<U>
            {
                public U V;
                public static readonly Opt<U> Empty = default;
                public static Opt<U> None => default;
            }
        }

        public struct OD<T>
        {
            public struct Opt<U>
            {
                public U V;
                public static readonly Opt<U> Empty = default;
                public static Opt<U> None => default;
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
    /// unset field (MS0001) and reads <c>null</c>, as with <c>[Transpile]</c>. The
    /// shapes: a struct in a class, two levels deep, private, non-generic with a
    /// constructor, and in a generic class or struct.
    /// </summary>
    [Test]
    public async Task NestedStructWithoutTranspile_UnderTranspileAssembly_DeclaresItsDefault()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            NestedUnderTranspileAssembly
        );

        var nc = files["nc.ts"];

        await Assert.That(nc).Contains("static $default(): NC$Point {");

        await Assert
            .That(files["outer.ts"])
            .Contains(
                "static $default<T, U>($typeArgs?: readonly [RuntimeType<T>, RuntimeType<U>]): Outer$Opt<T, U> {"
            );

        await Assert
            .That(files["od.ts"])
            .Contains(
                "static $default<T, U>($typeArgs?: readonly [RuntimeType<T>, RuntimeType<U>]): OD$Opt<T, U> {"
            );

        foreach (var owner in new[] { "NC$Opt", "NC$Mid$Deep", "NC$Secret" })
        {
            await Assert
                .That(nc)
                .Contains(
                    $"static $default<U>($typeArgs?: readonly [RuntimeType<U>]): {owner}<U> {{"
                );
        }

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

        // In Use.Run's order: only NC.Point.Origin.X, a non-generic int field, reads 0.
        await Assert
            .That(await Support.BunTestRunner.Run(files, driver))
            .IsEqualTo("null|null|null|0|null|null|null|null|null");
    }
}
