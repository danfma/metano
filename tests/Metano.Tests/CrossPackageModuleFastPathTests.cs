using System.Text.RegularExpressions;
using Metano.Compiler.Diagnostics;
using Metano.Compiler.Extraction;
using Metano.Compiler.IR;
using Metano.Compiler.TypeScript;
using Metano.Compiler.TypeScript.Bridge;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Metano.Tests;

/// <summary>
/// #961 (spec 013 FR-018, FR-032, DECIDED-24): a call into an overloaded
/// module function or extension method of a project-referenced package binds to
/// the fast path its barrel claimed, imported from the package, instead of the
/// variadic dispatcher. A producer read from metadata only keeps the
/// dispatcher, and a fast path whose name the calling file already takes is
/// imported under an alias.
/// </summary>
public class CrossPackageModuleFastPathTests
{
    private const string Library = """
        using System.Collections.Generic;
        using Metano.Annotations;

        [assembly: System.Reflection.AssemblyVersion("3.2.0.0")]
        [assembly: TranspileAssembly]
        [assembly: EmitPackage("metanui-ui")]

        namespace Ui;

        public class Widget { }

        public sealed class Grid : Widget { }

        public sealed class Source<T>(T value)
        {
            public T Value { get; } = value;
        }

        public sealed class Node(string text)
        {
            public string Text { get; } = text;
        }

        [NoContainer]
        public static class Flow
        {
            public static string For<T, TKey>(Source<T> source, Func<T, TKey> key, Func<T, Node> item) => "sk";

            public static string For<T, TKey>(IReadOnlyList<T> items, Func<T, TKey> key, Func<T, Node> item) => "ik";

            public static string For<T>(Source<T> source, Func<T, Node> item) => "si";

            public static string For<T>(IReadOnlyList<T> items, Func<T, Node> item) => "ii";

            public static string Show(bool when, string then) => "w2";

            public static string Show(bool when, string then, string otherwise) => "w3";
        }

        public static class WidgetModifiers
        {
            public static string BindVisible<T>(this T widget, Source<bool> source) where T : Widget => "bs";

            public static string BindVisible<T>(this T widget, Func<bool> predicate) where T : Widget => "bp";

            public static string Padding(this Widget w, int all) => "p1";

            public static string Padding(this Widget w, int h, int v) => "p2";
        }

        [ExportedAsModule]
        public static class Extras
        {
            public static int Twice(int x) => x * 2;

            public static int Twice(string s) => s.Length * 2;
        }
        """;

    private const string CollidingLibrary = """
        using Metano.Annotations;

        [assembly: TranspileAssembly]
        [assembly: EmitPackage("acme-lib")]

        namespace Lib;

        [NoContainer]
        public static class Names
        {
            public static int TwiceX(int v) => v + 100;

            public static int Twice(int x) => x * 2;

            public static int Twice(string s) => s.Length * 2;
        }
        """;

    private const string ParamsLibrary = """
        using Metano.Annotations;

        [assembly: TranspileAssembly]
        [assembly: EmitPackage("acme-lib")]

        namespace Lib;

        public class Widget { }

        public static class Probe
        {
            public static string Describe<T>(this Widget w, T value, int times = 1) => "d" + times;

            public static string Describe<T>(this Widget w, string label, params T[] values) =>
                label + values.Length;
        }
        """;

    private const string MetanuiConsumer = """
        using System.Collections.Generic;
        using Metano.Annotations;
        using Ui;
        using static Ui.Flow;

        [assembly: TranspileAssembly]

        namespace App;

        public sealed record BenchRow(int Id);

        public static class Use
        {
            public static string Run(Source<BenchRow> src, IReadOnlyList<BenchRow> rows, Grid grid)
            {
                var a = For<BenchRow, int>(src, r => r.Id, r => new Node("x"));
                var b = Flow.For(rows, r => r.Id, r => new Node("x"));
                var c = For(src, r => new Node("x"));
                var d = Flow.For<BenchRow>(rows, r => new Node("x"));
                var e = Show(true, "a") + Flow.Show(true, "a", "b");
                var f = grid.BindVisible(new Source<bool>(true));
                var g = grid.BindVisible<Grid>(() => true);
                var h = WidgetModifiers.BindVisible(grid, () => false);
                var i = grid.Padding(1) + grid.Padding(1, 2);
                var j = Extras.Twice(21) + "," + Extras.Twice("abc");

                return a + "," + b + "," + c + "," + d + "," + e + "," + f + "," + g + "," + h + "," + i + "," + j;
            }
        }
        """;

    private static readonly string[] Dispatchers =
    [
        "for_",
        "show",
        "bindVisible",
        "padding",
        "twice",
    ];

    [Test]
    public async Task ProjectReference_BindsTheMetanuiShapedCallsToTheirFastPaths()
    {
        var (files, _) = TranspileWithTransformer(Library, MetanuiConsumer);
        var use = files["app/use.ts"];

        await Assert.That(use).Contains("for_SourceKeyItem<BenchRow, number>(src,");
        await Assert.That(use).Contains("for_ItemsKeyItem<BenchRow, number>(rows,");
        await Assert.That(use).Contains("for_SourceItem<BenchRow>(src,");
        await Assert.That(use).Contains("for_ItemsItem<BenchRow>(rows,");
        await Assert.That(use).Contains("showWhenThen(true, \"a\")");
        await Assert.That(use).Contains("showWhenThenOtherwise(true, \"a\", \"b\")");
        await Assert.That(use).Contains("bindVisibleSource<Grid>(grid,");
        await Assert.That(use).Contains("bindVisiblePredicate<Grid>(grid,");
        await Assert.That(use).Contains("paddingAll(grid, 1)");
        await Assert.That(use).Contains("paddingHV(grid, 1, 2)");
        await Assert.That(use).Contains("twiceX(21)");
        await Assert.That(use).Contains("twiceS(\"abc\")");

        var imported = ImportedNames(use, "metanui-ui/ui");

        foreach (var dispatcher in Dispatchers)
            await Assert.That(imported).DoesNotContain(dispatcher);
    }

    [Test]
    public async Task ProjectReference_FastPathsTypeCheckAndRun()
    {
        var (files, _) = TranspileWithTransformer(Library, MetanuiConsumer);
        var library = TranspileHelper.Transpile(Library);

        var (exitCode, output) = await Support.StrictTypeCheck.Run(files, ("metanui-ui", library));

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);

        const string driver = """
            import { Use } from './app/use.ts';
            import { BenchRow } from './app/bench-row.ts';
            import { Grid, Source } from 'metanui-ui/ui';

            console.log(Use.run(new Source(new BenchRow(1)), [new BenchRow(2)], new Grid()));
            """;

        await Assert
            .That(await Support.BunTestRunner.Run(files, driver, ("metanui-ui", library)))
            .IsEqualTo("sk,ik,si,ii,w2w3,bs,bp,bp,p1p2,42,6");
    }

    [Test]
    public async Task ProjectReference_ImportingOnlyAFastPath_PromotesThePackageDependency()
    {
        const string consumer = """
            using Metano.Annotations;
            using static Ui.Flow;

            [assembly: TranspileAssembly]

            namespace App;

            public static class Use
            {
                public static string Run() => Show(true, "a", "b");
            }
            """;

        var (files, transformer) = TranspileWithTransformer(Library, consumer);

        await Assert
            .That(files["app/use.ts"])
            .Contains("import { showWhenThenOtherwise } from \"metanui-ui/ui\";");

        await Assert.That(transformer.CrossPackageDependencies["metanui-ui"]).IsEqualTo("^3.2.0");
    }

    [Test]
    public async Task ProjectReference_ImportingOnlyAnExtensionFastPath_PromotesThePackageDependency()
    {
        const string consumer = """
            using Metano.Annotations;
            using Ui;

            [assembly: TranspileAssembly]

            namespace App;

            public static class Use
            {
                public static string Run(Grid grid) => grid.Padding(1, 2);
            }
            """;

        var (files, transformer) = TranspileWithTransformer(Library, consumer);

        await Assert.That(files["app/use.ts"]).Contains("paddingHV(grid, 1, 2)");

        await Assert
            .That(ImportedNames(files["app/use.ts"], "metanui-ui/ui"))
            .DoesNotContain("padding");

        await Assert.That(transformer.CrossPackageDependencies["metanui-ui"]).IsEqualTo("^3.2.0");
    }

    /// <summary>
    /// The producer's own barrel took <c>twiceX</c> for a function of that name, so
    /// its fast path is <c>twiceX$</c> (MS0067 in the producer). The consumer
    /// rebuilds the same barrel to spell it and reports nothing of the
    /// producer's findings.
    /// </summary>
    [Test]
    public async Task ProducerBarrelCollision_IsSpelledByTheConsumerWithoutReportingIt()
    {
        const string consumer = """
            using Metano.Annotations;
            using static Lib.Names;

            [assembly: TranspileAssembly]

            namespace App;

            public static class Use
            {
                public static string Run() => Twice(21) + ":" + Twice("abc") + ":" + TwiceX(1);
            }
            """;

        var producerDiagnostics = TranspileHelper
            .TranspileWithDiagnostics(CollidingLibrary)
            .Diagnostics;

        await Assert
            .That(producerDiagnostics.Count(d => d.Code == DiagnosticCodes.OverloadNameShadowed))
            .IsEqualTo(1);

        var (files, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            CollidingLibrary,
            consumer
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.OverloadNameShadowed))
            .IsEmpty();

        await Assert.That(files["app/use.ts"]).Contains("twiceX$(21)");
        await Assert.That(files["app/use.ts"]).Contains("twiceS(\"abc\")");

        var library = TranspileHelper.Transpile(CollidingLibrary);
        var (exitCode, output) = await Support.StrictTypeCheck.Run(files, ("acme-lib", library));

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);

        const string driver = """
            import { Use } from './app/use.ts';

            console.log(Use.run());
            """;

        await Assert
            .That(await Support.BunTestRunner.Run(files, driver, ("acme-lib", library)))
            .IsEqualTo("42:6:101");
    }

    /// <summary>
    /// A project reached through another one: the consumer and the library in between
    /// each see their own retargeted copy of it, the second one when a body inlined from
    /// that library is extracted. Overloaded methods and module functions bind their fast
    /// paths through both.
    /// </summary>
    [Test]
    public async Task RetargetedProjectReferenceOfAReference_BindsTheFastPaths()
    {
        const string baseLibrary = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("base-lib")]

            namespace BaseLib;

            [NoContainer]
            public static class Extras
            {
                public static int Twice(int x) => x * 2;

                public static int Twice(string s) => s.Length * 2;
            }

            public class Box
            {
                public int Put(int count) => count;

                public int Put(string text) => text.Length;
            }
            """;

        const string middleLibrary = """
            using Metano.Annotations;
            using BaseLib;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("middle-lib")]

            namespace MiddleLib;

            public static class Shortcuts
            {
                [Inline]
                public static int Go(int q) => Extras.Twice(q) + new Box().Put("abc");
            }
            """;

        const string consumer = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace App;

            public static class Use
            {
                public static int Run() =>
                    MiddleLib.Shortcuts.Go(20)
                    + BaseLib.Extras.Twice("ab")
                    + new BaseLib.Box().Put(5);
            }
            """;

        var basePackage = TranspileHelper.CompileLibraryToBeRetargeted(baseLibrary);

        var middle = TranspileHelper
            .CompileConsumer(middleLibrary, basePackage)
            .WithAssemblyName("MiddleLib");

        var compilation = TranspileHelper.CompileConsumer(consumer, basePackage, middle);

        foreach (var seenBy in new[] { compilation, middle })
        {
            var copy = seenBy.GetAssemblyOrModuleSymbol(
                seenBy.References.Single(reference => reference.Display == "TestLibrary")
            );

            await Assert.That(copy is ISourceAssemblySymbol).IsFalse();
        }

        var (ir, transformer) = TranspileHelper.NewTransformerWithIr(compilation);
        var printer = new Printer(moduleSpecifiers: transformer.ModuleSpecifiers);

        var use = printer.Print(
            transformer.TransformAll().Single(file => file.FileName == "app/use.ts")
        );

        await Assert
            .That(ir.Diagnostics.Concat(transformer.Diagnostics).Select(d => d.Message))
            .IsEmpty();

        await Assert.That(use).Contains("twiceX($q)");
        await Assert.That(use).Contains(".putText(\"abc\")");
        await Assert.That(use).Contains("twiceS(\"ab\")");
        await Assert.That(use).Contains(".putCount(5)");
    }

    [Test]
    public async Task RetargetedProjectReference_BindsTheFastPathsLikeTheSourceOne()
    {
        var retargeted = TranspileHelper.CompileLibraryToBeRetargeted(Library);
        var source = TranspileHelper.CompileLibrary(Library);
        var consumer = TranspileHelper.CompileConsumer(MetanuiConsumer, retargeted);
        var referenced = consumer.GetAssemblyOrModuleSymbol(consumer.References.Last());

        await Assert.That(referenced is ISourceAssemblySymbol).IsFalse();

        var viaRetargeted = TranspileHelper.TranspileConsumerAndDiagnostics(
            MetanuiConsumer,
            retargeted
        );

        var viaSource = TranspileHelper.TranspileConsumerAndDiagnostics(MetanuiConsumer, source);

        await Assert
            .That(
                viaRetargeted.Diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error)
            )
            .IsEmpty();

        await Assert
            .That(viaRetargeted.Files["app/use.ts"])
            .Contains("for_SourceKeyItem<BenchRow, number>(src,");

        await Assert.That(viaRetargeted.Files["app/use.ts"]).Contains("twiceX(21)");
        await Assert.That(viaRetargeted.Files["app/use.ts"]).Contains("paddingHV(grid, 1, 2)");

        await Assert
            .That(viaRetargeted.Files["app/use.ts"])
            .IsEqualTo(viaSource.Files["app/use.ts"]);

        await Assert
            .That(viaRetargeted.Diagnostics.Select(d => (d.Code, d.Message)))
            .IsEquivalentTo(viaSource.Diagnostics.Select(d => (d.Code, d.Message)));
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task MetadataOnlyReference_KeepsTheDispatchers(bool referenceAssembly)
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithLibraryImageAndDiagnostics(
            Library,
            MetanuiConsumer,
            referenceAssembly
        );

        var use = files["app/use.ts"];

        await Assert.That(use).Contains("for_<BenchRow, number>(src,");
        await Assert.That(use).Contains("show(true, \"a\", \"b\")");
        await Assert.That(use).Contains("bindVisible(grid,");
        await Assert.That(use).Contains("padding(grid, 1, 2)");
        await Assert.That(use).Contains("twice(21)");

        var imported = ImportedNames(use, "metanui-ui/ui");

        foreach (var dispatcher in Dispatchers)
            await Assert.That(imported).Contains(dispatcher);

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        var library = TranspileHelper.Transpile(Library);
        var (exitCode, output) = await Support.StrictTypeCheck.Run(files, ("metanui-ui", library));

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    /// <summary>
    /// The consumer declares its own functions under the names the producer's
    /// fast paths claimed: the producer's are imported under an alias, so a call
    /// binds neither to the consumer's function nor to a second import of the
    /// name (TS2300).
    /// </summary>
    [Test]
    public async Task ConsumerFunctionOfTheSameName_NeverHijacksAFastPath()
    {
        const string consumer = """
            using Metano.Annotations;
            using Ui;

            [assembly: TranspileAssembly]

            namespace App;

            public sealed record BenchRow(int Id);

            [NoContainer]
            public static class Mine
            {
                public static int TwiceX(int x) => x + 1000;

                [Name("for_SourceKeyItem")]
                public static string Own() => "own";

                [Name("showWhenThenOtherwise")]
                public static string OwnShow() => "own-show";
            }

            public static class Use
            {
                public static string Run(Source<BenchRow> src) =>
                    Extras.Twice(21)
                    + ":"
                    + Mine.TwiceX(1)
                    + ":"
                    + Flow.For<BenchRow, int>(src, r => r.Id, r => new Node("x"))
                    + ":"
                    + Mine.Own()
                    + ":"
                    + Flow.Show(true, "a", "b")
                    + ":"
                    + Mine.OwnShow();
            }
            """;

        var (files, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            Library,
            consumer
        );

        var use = files["app/use.ts"];

        await Assert.That(use).Contains("twiceX$pkg(21)");
        await Assert.That(use).Contains("for_SourceKeyItem$pkg<BenchRow, number>(src,");
        await Assert.That(use).Contains("showWhenThenOtherwise$pkg(true, \"a\", \"b\")");
        await Assert.That(use).DoesNotContain("twiceX(21)");

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        var library = TranspileHelper.Transpile(Library);
        var (exitCode, output) = await Support.StrictTypeCheck.Run(files, ("metanui-ui", library));

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);

        const string driver = """
            import { Use } from './app/use.ts';
            import { BenchRow } from './app/bench-row.ts';
            import { Source } from 'metanui-ui/ui';

            console.log(Use.run(new Source(new BenchRow(1))));
            """;

        await Assert
            .That(await Support.BunTestRunner.Run(files, driver, ("metanui-ui", library)))
            .IsEqualTo("42:1001:sk:own:w3:own-show");
    }

    [Test]
    public async Task AnAnonymousTypeArgument_KeepsTheDispatcher()
    {
        const string library = """
            using System.Collections.Generic;
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("acme-lib")]

            namespace Lib;

            public sealed class Source<T>(T value)
            {
                public T Value { get; } = value;

                public Nest MakeNest() => new();

                public sealed class Nest { }
            }

            [NoContainer]
            public static class Echoes
            {
                public static string Echo<T>(T value) => "one";

                public static string Echo<T>(T value, int times) => "two";

                public static Source<T> MakeSource<T>(T value) => new(value);

                public static List<T> MakeList<T>(T value) => [value];
            }

            public class Widget { }

            public static class Widgets
            {
                public static string Tag<T>(this Widget w, T v) => "a";

                public static string Tag<T>(this Widget w, T v, int n) => "b";
            }
            """;

        const string strictConsumer = """
            using Metano.Annotations;
            using Lib;
            using static Lib.Echoes;

            [assembly: TranspileAssembly]

            namespace App;

            public static class Use
            {
                public static string Run() =>
                    Echo(new { A = 1 })
                    + Echo(new[] { new { A = 1 } })
                    + Echo(MakeSource(new { A = 1 }))
                    + Echo(MakeList(new { A = 1 }))
                    + Echo(MakeSource(new { A = 1 }).MakeNest())
                    + Echo("x")
                    + Echo(1, 2)
                    + new Widget().Tag(new { A = 1 })
                    + new Widget().Tag(new[] { new { A = 1 } })
                    + new Widget().Tag("x");
            }
            """;

        const string tupleConsumer = """
            using Metano.Annotations;
            using Lib;
            using static Lib.Echoes;

            [assembly: TranspileAssembly]

            namespace App;

            public static class UseTuple
            {
                public static string Run() => Echo((new { A = 1 }, 1)) + Echo("x");
            }
            """;

        var (files, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            library,
            strictConsumer
        );

        var use = files["app/use.ts"];

        await Assert.That(use).Contains("echo(throwError(");
        await Assert.That(use).Contains("echo([throwError(");
        await Assert.That(use).Contains("echo(makeSource(throwError(");
        await Assert.That(use).Contains("echo(makeList(throwError(");
        // A type nested in a generic one carries the anonymous type through its container.
        await Assert.That(Regex.IsMatch(use, @"echo\(makeSource\([^+]*\.makeNest\(\)\)")).IsTrue();
        await Assert.That(use).Contains("echoValue<string>(\"x\")");
        await Assert.That(use).Contains("echoValueTimes<number>(1, 2)");
        await Assert.That(use).Contains("tag(new Widget(), throwError(");
        await Assert.That(use).Contains("tag(new Widget(), [throwError(");
        await Assert.That(use).Contains("tagV<string>(new Widget(), \"x\")");
        await Assert.That(use).DoesNotContain("tag(new Widget(), \"x\")");
        await Assert.That(use).DoesNotContain("echoValue<never");
        await Assert.That(use).DoesNotContain("tagV<never");

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        var (tupleFiles, tupleDiagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            library,
            tupleConsumer
        );

        var useTuple = tupleFiles["app/use-tuple.ts"];

        await Assert.That(useTuple).Contains("echo([throwError(");
        await Assert.That(useTuple).Contains("echoValue<string>(\"x\")");
        await Assert.That(useTuple).DoesNotContain("echoValue<[");

        await Assert
            .That(tupleDiagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        var libFiles = TranspileHelper.Transpile(library);
        var (exitCode, output) = await Support.StrictTypeCheck.Run(files, ("acme-lib", libFiles));

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);
    }

    /// <summary>
    /// A generic overloaded extension group with an optional default and a
    /// <c>params</c> array: the call passes Roslyn's bound arguments to the
    /// claimed fast path, spread or expanded as the overload takes them.
    /// </summary>
    [Test]
    public async Task GenericExtensionOverloads_WithParamsAndDefaults_BindTheirFastPaths()
    {
        const string consumer = """
            using Metano.Annotations;
            using Lib;

            [assembly: TranspileAssembly]

            namespace App;

            public static class Use
            {
                public static string Run(Widget w)
                {
                    var items = new[] { 1, 2 };

                    return w.Describe(5)
                        + ","
                        + w.Describe(5, 3)
                        + ","
                        + w.Describe<int>("l", 1, 2)
                        + ","
                        + w.Describe("l", "a", "b")
                        + ","
                        + w.Describe("l", items)
                        + ","
                        + w.Describe<int>("l");
                }
            }
            """;

        var (files, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            ParamsLibrary,
            consumer
        );

        var use = files["app/use.ts"];

        await Assert.That(use).Contains("describeValueTimes<number>(w, 5, 1)");
        await Assert.That(use).Contains("describeValueTimes<number>(w, 5, 3)");
        await Assert.That(use).Contains("describeLabelValues<number>(w, \"l\", 1, 2)");
        await Assert.That(use).Contains("describeLabelValues<string>(w, \"l\", \"a\", \"b\")");
        await Assert.That(use).Contains("describeLabelValues<number>(w, \"l\", ...items)");
        await Assert.That(use).Contains("describeLabelValues<number>(w, \"l\")");
        await Assert.That(ImportedNames(use, "acme-lib/lib")).DoesNotContain("describe");

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        var library = TranspileHelper.Transpile(ParamsLibrary);
        var (exitCode, output) = await Support.StrictTypeCheck.Run(files, ("acme-lib", library));

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);

        const string driver = """
            import { Use } from './app/use.ts';
            import { Widget } from 'acme-lib/lib';

            console.log(Use.run(new Widget()));
            """;

        await Assert
            .That(await Support.BunTestRunner.Run(files, driver, ("acme-lib", library)))
            .IsEqualTo("d1,d3,l2,l2,l2,l0");
    }

    /// <summary>
    /// A generic extension overload that asks a runtime question of its type
    /// parameter takes the type's descriptor as a hidden argument: the direct
    /// call passes it, like the dispatcher form, with the omitted defaults
    /// filled before it. (A public reified member of an <c>[EmitPackage]</c>
    /// library is MS0054, so the group is declared and called in one assembly.)
    /// </summary>
    [Test]
    public async Task GenericExtensionOverloads_WithReifiedTypes_PassTheDescriptorToTheFastPath()
    {
        var files = TranspileHelper.Transpile(
            """
            [assembly: TranspileAssembly]

            namespace App;

            public class Widget { }

            public static class Probe
            {
                public static string Describe<T>(this Widget w, object? probe = null, int times = 1) =>
                    (probe is T ? "t" : "f") + times;

                public static string Describe<T>(this Widget w, string label, params T[] values) =>
                    label + values.Length;
            }

            public static class Use
            {
                public static string Run(Widget w) =>
                    w.Describe<int>()
                    + ","
                    + w.Describe<int>(7, 3)
                    + ","
                    + w.Describe<int>("l", 1, 2)
                    + ","
                    + w.Describe("l", 1, 2);
            }
            """
        );

        var use = files["app/use.ts"];

        await Assert.That(use).Contains("describeProbeTimes<number>(w, null, 1, Int32Type)");
        await Assert.That(use).Contains("describeProbeTimes<number>(w, 7, 3, Int32Type)");
        await Assert.That(use).Contains("describeLabelValues<number>(w, \"l\", 1, 2)");
        await Assert.That(use).DoesNotContain("describe(");
        await Assert.That(use).DoesNotContain("describe<");

        await Assert
            .That(ImportedNames(use, "./probe.js"))
            .IsEquivalentTo(["describeProbeTimes", "describeLabelValues"]);

        var (exitCode, output) = await Support.StrictTypeCheck.Run(
            files,
            new Dictionary<string, string>()
        );

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);

        const string driver = """
            import { Use } from './app/use.ts';
            import { Widget } from './app/widget.ts';

            console.log(Use.run(new Widget()));
            """;

        await Assert.That(await Support.BunTestRunner.Run(files, driver)).IsEqualTo("f1,t3,l2,l2");
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task TwoNoContainerPackages_FastPathVsPlainFunction_RoutesPlainToSecondRegardlessOfOrder(
        bool pkgAFirst
    )
    {
        const string libASource = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("pkg-a")]

            namespace PkgA;

            [NoContainer]
            public static class CalcA
            {
                public static int Twice(int x) => x * 2;

                public static int Twice(string s) => s.Length * 2;
            }
            """;

        const string libBSource = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("pkg-b")]

            namespace PkgB;

            [NoContainer]
            public static class CalcB
            {
                public static int TwiceX(int v) => v + 100;
            }
            """;

        const string consumer = """
            using Metano.Annotations;
            using PkgA;
            using PkgB;

            [assembly: TranspileAssembly]

            namespace App;

            public static class Use
            {
                public static string Run() => CalcB.TwiceX(1) + ":" + CalcA.Twice(21);
            }
            """;

        var libA = TranspileHelper.CompileLibrary(libASource, "LibA");
        var libB = TranspileHelper.CompileLibrary(libBSource, "LibB");

        var references = pkgAFirst ? new[] { libA, libB } : new[] { libB, libA };
        var consumerCompilation = TranspileHelper.CompileConsumer(consumer, references);
        var (ir, transformer) = TranspileHelper.NewTransformerWithIr(consumerCompilation);
        var printer = new Printer(moduleSpecifiers: transformer.ModuleSpecifiers);

        var files = transformer
            .TransformAll()
            .ToDictionary(file => file.FileName, file => printer.Print(file));

        var diagnostics = ir.Diagnostics.Concat(transformer.Diagnostics).ToList();
        var use = files["app/use.ts"];

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        await Assert.That(use).Contains("twiceX(1)");
        await Assert.That(use).Contains("twiceX$pkg(21)");
        await Assert.That(ImportedNames(use, "pkg-b/pkg-b")).IsEquivalentTo(["twiceX"]);

        await Assert
            .That(ImportedNames(use, "pkg-a/pkg-a"))
            .IsEquivalentTo(["twiceX as twiceX$pkg"]);

        var libAFiles = TranspileHelper.Transpile(libASource);
        var libBFiles = TranspileHelper.Transpile(libBSource);

        var (exitCode, output) = await Support.StrictTypeCheck.Run(
            files,
            ("pkg-a", libAFiles),
            ("pkg-b", libBFiles)
        );

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);

        const string driver = """
            import { Use } from './app/use.ts';

            console.log(Use.run());
            """;

        var actual = await Support.BunTestRunner.Run(
            files,
            driver,
            ("pkg-a", libAFiles),
            ("pkg-b", libBFiles)
        );

        await Assert.That(actual).IsEqualTo("101:42");
    }

    /// <summary>
    /// The fast path is imported by the package that declares it, so the order of the
    /// references does not matter. The dispatcher <c>twice</c> resolves by its bare name,
    /// where the first reference wins.
    /// </summary>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task TwoNoContainerPackages_BothClaimingSameFastPath_CallTheDeclaringPackage(
        bool pkgAFirst
    )
    {
        const string libASource = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("pkg-a")]

            namespace PkgA;

            [NoContainer]
            public static class CalcA
            {
                public static int Twice(int x) => x * 2;

                public static int Twice(string s) => s.Length * 2;
            }
            """;

        const string libBSource = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("pkg-b")]

            namespace PkgB;

            [NoContainer]
            public static class CalcB
            {
                public static int Twice(int x) => x * 3;

                public static int Twice(double d) => (int)d;
            }
            """;

        const string consumer = """
            using Metano.Annotations;
            using PkgA;

            [assembly: TranspileAssembly]

            namespace App;

            public static class Use
            {
                public static int Run() => CalcA.Twice(21);
            }
            """;

        var libA = TranspileHelper.CompileLibrary(libASource, "LibA");
        var libB = TranspileHelper.CompileLibrary(libBSource, "LibB");

        var references = pkgAFirst ? new[] { libA, libB } : new[] { libB, libA };
        var consumerCompilation = TranspileHelper.CompileConsumer(consumer, references);
        var (ir, transformer) = TranspileHelper.NewTransformerWithIr(consumerCompilation);
        var printer = new Printer(moduleSpecifiers: transformer.ModuleSpecifiers);

        var files = transformer
            .TransformAll()
            .ToDictionary(file => file.FileName, file => printer.Print(file));

        var diagnostics = ir.Diagnostics.Concat(transformer.Diagnostics).ToList();
        var use = files["app/use.ts"];

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.ImportedNameClash))
            .IsEmpty();

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        await Assert.That(use).Contains("twiceX(21)");
        await Assert.That(ImportedNames(use, "pkg-a/pkg-a")).IsEquivalentTo(["twiceX"]);

        var libAFiles = TranspileHelper.Transpile(libASource);
        var libBFiles = TranspileHelper.Transpile(libBSource);

        var (exitCode, output) = await Support.StrictTypeCheck.Run(
            files,
            ("pkg-a", libAFiles),
            ("pkg-b", libBFiles)
        );

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);

        const string driver = """
            import { Use } from './app/use.ts';

            console.log(Use.run());
            """;

        var actual = await Support.BunTestRunner.Run(
            files,
            driver,
            ("pkg-a", libAFiles),
            ("pkg-b", libBFiles)
        );

        await Assert.That(actual).IsEqualTo("42");
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task TwoExtensionPackages_FastPathVsStandaloneHelper_AliasTheFastPathWithoutMS0070(
        bool pkgAFirst
    )
    {
        const string libASource = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("pkg-a")]

            namespace PkgA;

            public class WidgetA { }

            public static class ExtA
            {
                public static string Padding(this WidgetA w, int all) => "a1";

                public static string Padding(this WidgetA w, int h, int v) => "a2";
            }
            """;

        const string libBSource = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("pkg-b")]

            namespace PkgB;

            public class WidgetB { }

            public static class ExtB
            {
                public static string PaddingHV(this WidgetB w, int h, int v) => "b2";
            }
            """;

        const string consumer = """
            using Metano.Annotations;
            using PkgA;
            using PkgB;

            [assembly: TranspileAssembly]

            namespace App;

            public static class Use
            {
                public static string Run(WidgetA a, WidgetB b) => a.Padding(1, 2) + ":" + b.PaddingHV(1, 2);
            }
            """;

        var libA = TranspileHelper.CompileLibrary(libASource, "LibA");
        var libB = TranspileHelper.CompileLibrary(libBSource, "LibB");

        var references = pkgAFirst ? new[] { libA, libB } : new[] { libB, libA };
        var consumerCompilation = TranspileHelper.CompileConsumer(consumer, references);
        var (ir, transformer) = TranspileHelper.NewTransformerWithIr(consumerCompilation);
        var printer = new Printer(moduleSpecifiers: transformer.ModuleSpecifiers);

        var files = transformer
            .TransformAll()
            .ToDictionary(file => file.FileName, file => printer.Print(file));

        var diagnostics = ir.Diagnostics.Concat(transformer.Diagnostics).ToList();
        var use = files["app/use.ts"];

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.ImportedNameClash))
            .IsEmpty();

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        await Assert.That(use).Contains("paddingHV$pkg(a, 1, 2)");
        await Assert.That(use).Contains("paddingHV(b, 1, 2)");
        await Assert.That(ImportedNames(use, "pkg-a/pkg-a")).Contains("paddingHV as paddingHV$pkg");
        await Assert.That(ImportedNames(use, "pkg-b/pkg-b")).Contains("paddingHV");

        var libAFiles = TranspileHelper.Transpile(libASource);
        var libBFiles = TranspileHelper.Transpile(libBSource);

        var (exitCode, output) = await Support.StrictTypeCheck.Run(
            files,
            ("pkg-a", libAFiles),
            ("pkg-b", libBFiles)
        );

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);

        const string driver = """
            import { Use } from './app/use.ts';
            import { WidgetA } from 'pkg-a/pkg-a';
            import { WidgetB } from 'pkg-b/pkg-b';

            console.log(Use.run(new WidgetA(), new WidgetB()));
            """;

        var actual = await Support.BunTestRunner.Run(
            files,
            driver,
            ("pkg-a", libAFiles),
            ("pkg-b", libBFiles)
        );

        await Assert.That(actual).IsEqualTo("a2:b2");
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task TwoExtensionPackages_BothClaimingSameFastPath_BindEachWithoutMS0070(
        bool pkgAFirst
    )
    {
        const string libASource = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("pkg-a")]

            namespace PkgA;

            public class WidgetA { }

            public static class ExtA
            {
                public static string Padding(this WidgetA w, int all) => "a1";

                public static string Padding(this WidgetA w, int h, int v) => "a2";
            }
            """;

        const string libBSource = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("pkg-b")]

            namespace PkgB;

            public class WidgetB { }

            public static class ExtB
            {
                public static string Padding(this WidgetB w, int all) => "b1";

                public static string Padding(this WidgetB w, int h, int v) => "b2";
            }
            """;

        const string consumer = """
            using Metano.Annotations;
            using PkgA;
            using PkgB;

            [assembly: TranspileAssembly]

            namespace App;

            public static class UseA
            {
                public static string Run(WidgetA a) => a.Padding(1, 2);
            }

            public static class UseB
            {
                public static string Run(WidgetB b) => b.Padding(1, 2);
            }
            """;

        var libA = TranspileHelper.CompileLibrary(libASource, "LibA");
        var libB = TranspileHelper.CompileLibrary(libBSource, "LibB");

        var references = pkgAFirst ? new[] { libA, libB } : new[] { libB, libA };
        var consumerCompilation = TranspileHelper.CompileConsumer(consumer, references);
        var (ir, transformer) = TranspileHelper.NewTransformerWithIr(consumerCompilation);
        var printer = new Printer(moduleSpecifiers: transformer.ModuleSpecifiers);

        var files = transformer
            .TransformAll()
            .ToDictionary(file => file.FileName, file => printer.Print(file));

        var diagnostics = ir.Diagnostics.Concat(transformer.Diagnostics).ToList();
        var useA = files["app/use-a.ts"];
        var useB = files["app/use-b.ts"];

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.ImportedNameClash))
            .IsEmpty();

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        await Assert.That(useA).Contains("paddingHV(a, 1, 2)");
        await Assert.That(useB).Contains("paddingHV(b, 1, 2)");

        var libAFiles = TranspileHelper.Transpile(libASource);
        var libBFiles = TranspileHelper.Transpile(libBSource);

        var (exitCode, output) = await Support.StrictTypeCheck.Run(
            files,
            ("pkg-a", libAFiles),
            ("pkg-b", libBFiles)
        );

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);

        const string driver = """
            import { UseA } from './app/use-a.ts';
            import { UseB } from './app/use-b.ts';
            import { WidgetA } from 'pkg-a/pkg-a';
            import { WidgetB } from 'pkg-b/pkg-b';

            console.log(UseA.run(new WidgetA()) + ":" + UseB.run(new WidgetB()));
            """;

        var actual = await Support.BunTestRunner.Run(
            files,
            driver,
            ("pkg-a", libAFiles),
            ("pkg-b", libBFiles)
        );

        await Assert.That(actual).IsEqualTo("a2:b2");
    }

    [Test]
    public async Task ConsumerImportFacade_PreservesExtLibAndAliasesProducerFastPaths()
    {
        const string producer = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("metanui-ui")]

            namespace Ui;

            [NoContainer]
            public static class Extras
            {
                public static int Twice(int x) => x * 2;

                public static int Twice(string s) => s.Length * 2;
            }

            public static class IntExtensions
            {
                public static int Pad(this int x, int v) => x + v;

                public static int Pad(this int x, string s) => x + s.Length;
            }
            """;

        const string consumer = """
            using Metano.Annotations;
            using Ui;

            [assembly: TranspileAssembly]

            namespace App;

            [NoContainer]
            public static class ExtFacade
            {
                [Import("twiceX", "ext-lib")]
                public static int TwiceX(int x) => x;

                [Import("padV", "ext-lib")]
                public static int PadV(int x) => x;
            }

            public static class Use
            {
                public static string Run() =>
                    ExtFacade.TwiceX(1)
                    + ":"
                    + Extras.Twice(21)
                    + ":"
                    + ExtFacade.PadV(2)
                    + ":"
                    + 21.Pad(2);
            }
            """;

        var (files, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            producer,
            consumer
        );

        var use = files["app/use.ts"];

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        await Assert.That(use).Contains("import { padV, twiceX } from \"ext-lib\";");
        await Assert.That(use).Contains("twiceX$pkg(21)");
        await Assert.That(use).Contains("padV$pkg(21, 2)");

        await Assert
            .That(use)
            .Contains("import { padV as padV$pkg, twiceX as twiceX$pkg } from \"metanui-ui/ui\";");

        var libFiles = TranspileHelper.Transpile(producer);
        var extLibFiles = new Dictionary<string, string>
        {
            ["index.ts"] = """
                export function twiceX(x: number): number { return x + 2000; }
                export function padV(x: number): number { return x + 3000; }
                """,
        };

        var (exitCode, output) = await Support.StrictTypeCheck.Run(
            files,
            ("metanui-ui", libFiles),
            ("ext-lib", extLibFiles)
        );

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);

        const string driver = """
            import { Use } from './app/use.ts';

            console.log(Use.run());
            """;

        var actual = await Support.BunTestRunner.Run(
            files,
            driver,
            ("metanui-ui", libFiles),
            ("ext-lib", extLibFiles)
        );

        await Assert.That(actual).IsEqualTo("2001:42:3002:23");
    }

    [Test]
    public async Task ConsumerTypeGuardOfAnotherFile_LeavesTheProducerFastPathAlone()
    {
        const string modProducer = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("metanui-ui")]

            namespace Ui;

            [NoContainer]
            public static class Probes
            {
                public static string Is(int foo) => "mod-int:" + foo;

                public static string Is(string s) => "mod-str:" + s;
            }
            """;

        const string extProducer = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("metanui-ext")]

            namespace UiExt;

            public static class ExtProbes
            {
                public static string Is(this int bar) => "ext-int:" + bar;

                public static string Is(this string s) => "ext-str:" + s;
            }
            """;

        const string consumer = """
            using Metano.Annotations;
            using Ui;
            using UiExt;

            [assembly: TranspileAssembly]

            namespace App;

            [GenerateGuard]
            public sealed record Foo(int Id);

            [GenerateGuard]
            public sealed record Bar(int Id);

            public static class UseMod
            {
                public static string Run(object obj) =>
                    (obj is Foo f ? f.Id.ToString() : "none") + ":" + Probes.Is(21);
            }

            public static class UseExt
            {
                public static string Run(object obj) =>
                    (obj is Bar b ? b.Id.ToString() : "none") + ":" + 7.Is();
            }
            """;

        var modCompilation = TranspileHelper.CompileLibrary(modProducer, "UiMod");
        var extCompilation = TranspileHelper.CompileLibrary(extProducer, "UiExt");

        var consumerCompilation = TranspileHelper.CompileConsumer(
            consumer,
            modCompilation,
            extCompilation
        );

        var (ir, transformer) = TranspileHelper.NewTransformerWithIr(consumerCompilation);
        var printer = new Printer(moduleSpecifiers: transformer.ModuleSpecifiers);

        var files = transformer
            .TransformAll()
            .ToDictionary(file => file.FileName, file => printer.Print(file));

        var diagnostics = ir.Diagnostics.Concat(transformer.Diagnostics).ToList();
        var useMod = files["app/use-mod.ts"];
        var useExt = files["app/use-ext.ts"];

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        await Assert.That(files["app/foo.ts"]).Contains("export function isFoo(");
        await Assert.That(files["app/bar.ts"]).Contains("export function isBar(");
        await Assert.That(useMod).Contains("isFoo(21)");
        await Assert.That(useExt).Contains("isBar(7)");
        await Assert.That(ImportedNames(useMod, "metanui-ui/ui")).Contains("isFoo");
        await Assert.That(ImportedNames(useExt, "metanui-ext/ui-ext")).Contains("isBar");

        var modFiles = TranspileHelper.Transpile(modProducer);
        var extFiles = TranspileHelper.Transpile(extProducer);

        var (exitCode, output) = await Support.StrictTypeCheck.Run(
            files,
            ("metanui-ui", modFiles),
            ("metanui-ext", extFiles)
        );

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);

        const string driver = """
            import { UseMod } from './app/use-mod.ts';
            import { UseExt } from './app/use-ext.ts';
            import { Foo } from './app/foo.ts';

            console.log(UseMod.run(new Foo(5)) + ":" + UseExt.run(new Foo(5)));
            """;

        var actual = await Support.BunTestRunner.Run(
            files,
            driver,
            ("metanui-ui", modFiles),
            ("metanui-ext", extFiles)
        );

        await Assert.That(actual).IsEqualTo("5:mod-int:21:none:ext-int:7");
    }

    [Test]
    public async Task ConsumerExtensionHelper_NeverCausesMS0021AndAliasesProducerFastPaths()
    {
        const string producer = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("metanui-ui")]

            namespace Ui;

            [NoContainer]
            public static class Extras
            {
                public static int Twice(int x) => x * 2;

                public static int Twice(string s) => s.Length * 2;
            }

            public static class IntExt
            {
                public static int Pad(this int x, int v) => x + v;

                public static int Pad(this int x, string s) => x + s.Length;
            }
            """;

        const string consumer = """
            using Metano.Annotations;
            using Ui;

            [assembly: TranspileAssembly]

            namespace App;

            public static class OwnExt
            {
                public static int TwiceX(this int x) => x + 1000;

                public static int PadV(this int x) => x + 2000;
            }

            public static class Use
            {
                public static string Run() =>
                    5.TwiceX() + ":" + Extras.Twice(21) + ":" + 5.PadV() + ":" + 21.Pad(2);
            }
            """;

        var (files, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            producer,
            consumer
        );

        var use = files["app/use.ts"];

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.ExtensionHelperNameClash))
            .IsEmpty();

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        await Assert.That(use).Contains("twiceX$pkg(21)");
        await Assert.That(use).Contains("padV$pkg(21, 2)");
        await Assert.That(use).DoesNotContain("twiceX(21)");
        await Assert.That(use).DoesNotContain("padV(21, 2)");

        var libFiles = TranspileHelper.Transpile(producer);
        var (exitCode, output) = await Support.StrictTypeCheck.Run(files, ("metanui-ui", libFiles));

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);

        const string driver = """
            import { Use } from './app/use.ts';

            console.log(Use.run());
            """;

        var actual = await Support.BunTestRunner.Run(files, driver, ("metanui-ui", libFiles));

        await Assert.That(actual).IsEqualTo("1005:42:2005:23");
    }

    [Test]
    public async Task ConsumerModuleVariable_NeverCausesMS0021AndAliasesProducerFastPaths()
    {
        const string producer = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("metanui-ui")]

            namespace Ui;

            [NoContainer]
            public static class Extras
            {
                public static int Twice(int x) => x * 2;

                public static int Twice(string s) => s.Length * 2;
            }

            public static class IntExt
            {
                public static int Pad(this int x, int v) => x + v;

                public static int Pad(this int x, string s) => x + s.Length;
            }
            """;

        const string consumer = """
            using Metano.Annotations;
            using Ui;

            [assembly: TranspileAssembly]

            namespace App;

            [NoContainer]
            public static class State
            {
                public static int TwiceX = 99;

                public static int PadV = 88;
            }

            public static class Use
            {
                public static string Run() =>
                    State.TwiceX + ":" + Extras.Twice(21) + ":" + State.PadV + ":" + 21.Pad(2);
            }
            """;

        var (files, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            producer,
            consumer
        );

        var use = files["app/use.ts"];

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.ExtensionHelperNameClash))
            .IsEmpty();

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        await Assert.That(files["app/state.ts"]).Contains("export let twiceX");
        await Assert.That(files["app/state.ts"]).Contains("export let padV");
        await Assert.That(use).Contains("twiceX$pkg(21)");
        await Assert.That(use).Contains("padV$pkg(21, 2)");

        await Assert
            .That(use)
            .Contains("import { padV as padV$pkg, twiceX as twiceX$pkg } from \"metanui-ui/ui\";");

        var libFiles = TranspileHelper.Transpile(producer);
        var (exitCode, output) = await Support.StrictTypeCheck.Run(files, ("metanui-ui", libFiles));

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);

        const string driver = """
            import { Use } from './app/use.ts';

            console.log(Use.run());
            """;

        var actual = await Support.BunTestRunner.Run(files, driver, ("metanui-ui", libFiles));

        await Assert.That(actual).IsEqualTo("99:42:88:23");
    }

    [Test]
    public async Task ConsumerRenamedClass_BindsConsumerClassAndAliasesProducerFastPaths()
    {
        const string producer = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("metanui-ui")]

            namespace Ui;

            [NoContainer]
            public static class Extras
            {
                public static int Twice(int x) => x * 2;

                public static int Twice(string s) => s.Length * 2;
            }

            public static class IntExt
            {
                public static int Pad(this int x, int v) => x + v;

                public static int Pad(this int x, string s) => x + s.Length;
            }
            """;

        const string consumer = """
            using Metano.Annotations;
            using Ui;

            [assembly: TranspileAssembly]

            namespace App;

            [Name("twiceX")]
            public sealed class RenamedTwice
            {
                public int Value => 7;
            }

            [Name("padV")]
            public sealed class RenamedPad
            {
                public int Value => 8;
            }

            public static class Use
            {
                public static string Run() =>
                    new RenamedTwice().Value
                    + ":"
                    + Extras.Twice(21)
                    + ":"
                    + new RenamedPad().Value
                    + ":"
                    + 21.Pad(2);
            }
            """;

        var (files, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            producer,
            consumer
        );

        var use = files["app/use.ts"];

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        await Assert.That(use).Contains("new twiceX()");
        await Assert.That(use).Contains("new padV()");
        await Assert.That(use).Contains("twiceX$pkg(21)");
        await Assert.That(use).Contains("padV$pkg(21, 2)");

        await Assert
            .That(use)
            .Contains("import { padV as padV$pkg, twiceX as twiceX$pkg } from \"metanui-ui/ui\";");

        var libFiles = TranspileHelper.Transpile(producer);
        var (exitCode, output) = await Support.StrictTypeCheck.Run(files, ("metanui-ui", libFiles));

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);

        const string driver = """
            import { Use } from './app/use.ts';

            console.log(Use.run());
            """;

        var actual = await Support.BunTestRunner.Run(files, driver, ("metanui-ui", libFiles));

        await Assert.That(actual).IsEqualTo("7:42:8:23");
    }

    [Test]
    public async Task ConsumerPrivateStaticHelper_IsNotHijackedAndAliasesProducerFastPaths()
    {
        const string producer = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("metanui-ui")]

            namespace Ui;

            [NoContainer]
            public static class Extras
            {
                public static int Twice(int x) => x * 2;

                public static int Twice(string s) => s.Length * 2;
            }

            public static class IntExt
            {
                public static int Pad(this int x, int v) => x + v;

                public static int Pad(this int x, string s) => x + s.Length;
            }
            """;

        const string consumer = """
            using Metano.Annotations;
            using Ui;

            [assembly: TranspileAssembly]

            namespace App;

            [NoContainer]
            public static class Use
            {
                private static int TwiceX(int x) => x + 500;

                private static int PadV(int x) => x + 600;

                public static string Run() =>
                    TwiceX(1) + ":" + Extras.Twice(21) + ":" + PadV(2) + ":" + 21.Pad(2);
            }
            """;

        var (files, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            producer,
            consumer
        );

        var use = files["app/use.ts"];

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        await Assert.That(use).Contains("function twiceX(");
        await Assert.That(use).Contains("function padV(");
        await Assert.That(use).Contains("twiceX$pkg(21)");
        await Assert.That(use).Contains("padV$pkg(21, 2)");

        await Assert
            .That(use)
            .Contains("import { padV as padV$pkg, twiceX as twiceX$pkg } from \"metanui-ui/ui\";");

        var libFiles = TranspileHelper.Transpile(producer);
        var (exitCode, output) = await Support.StrictTypeCheck.Run(files, ("metanui-ui", libFiles));

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);

        const string driver = """
            import { run } from './app/use.ts';

            console.log(run());
            """;

        var actual = await Support.BunTestRunner.Run(files, driver, ("metanui-ui", libFiles));

        await Assert.That(actual).IsEqualTo("501:42:602:23");
    }

    [Test]
    public async Task CrossPackageMethodGroup_BindsFastPathAndPromotesPackageDependency()
    {
        const string consumer = """
            using Metano.Annotations;
            using Ui;

            [assembly: TranspileAssembly]

            namespace App;

            public static class Use
            {
                public static int Run()
                {
                    Func<int, int> f = Extras.Twice;

                    return f(21);
                }
            }
            """;

        var (files, transformer) = TranspileWithTransformer(Library, consumer);
        var use = files["app/use.ts"];

        await Assert.That(use).Contains("import { twiceX } from \"metanui-ui/ui\";");
        await Assert.That(use).Contains("const f = twiceX;");
        await Assert.That(transformer.CrossPackageDependencies["metanui-ui"]).IsEqualTo("^3.2.0");

        var libFiles = TranspileHelper.Transpile(Library);
        var (exitCode, output) = await Support.StrictTypeCheck.Run(files, ("metanui-ui", libFiles));

        await Assert.That(output).IsEmpty();
        await Assert.That(exitCode).IsEqualTo(0);

        const string driver = """
            import { Use } from './app/use.ts';

            console.log(Use.run());
            """;

        var actual = await Support.BunTestRunner.Run(files, driver, ("metanui-ui", libFiles));

        await Assert.That(actual).IsEqualTo("42");
    }

    [Test]
    public async Task MetadataOnlyReference_TsModuleFunctionClaims_ReturnsNullAndEmpty()
    {
        var libCompilation = TranspileHelper.CompileLibrary(Library, "TestLibrary");
        using var stream = new MemoryStream();
        var emitted = libCompilation.Emit(stream);

        await Assert.That(emitted.Success).IsTrue();

        var metadataRef = MetadataReference.CreateFromImage(stream.ToArray());

        var metadataConsumer = CSharpCompilation.Create(
            "MetadataConsumer",
            [
                CSharpSyntaxTree.ParseText(
                    "using Ui; public class C { public int Run() => Extras.Twice(1); }"
                ),
            ],
            TranspileHelper.BaseReferences.Append(metadataRef),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
        );

        TranspileHelper.RegisterRetargetingConsumer(metadataConsumer);

        var claims = TsModuleFunctionClaims.Compute(
            metadataConsumer,
            metadataConsumer.Assembly,
            shapeOriginResolver: null
        );

        var extrasType = metadataConsumer.GetTypeByMetadataName("Ui.Extras")!;
        var overloadRef = new IrOverloadRef(IrTypeKeys.Of(extrasType), "Twice", 0);

        await Assert.That(claims.ClaimOf(overloadRef)).IsNull();
        await Assert.That(claims.ClaimedNamesOf(extrasType)).IsEmpty();

        var sourceConsumer = TranspileHelper.CompileConsumer(MetanuiConsumer, libCompilation);
        TranspileHelper.RegisterRetargetingConsumer(sourceConsumer);

        var sourceClaims = TsModuleFunctionClaims.Compute(
            sourceConsumer,
            sourceConsumer.Assembly,
            shapeOriginResolver: null
        );

        var sourceExtrasType = sourceConsumer.GetTypeByMetadataName("Ui.Extras")!;
        var sourceOverloadRef = new IrOverloadRef(IrTypeKeys.Of(sourceExtrasType), "Twice", 0);

        await Assert.That(sourceClaims.ClaimOf(sourceOverloadRef)).IsNotNull();
        await Assert.That(sourceClaims.ClaimedNamesOf(sourceExtrasType)).IsNotEmpty();
    }

    private static (
        Dictionary<string, string> Files,
        Metano.Compiler.TypeScript.Transformation.TypeTransformer Transformer
    ) TranspileWithTransformer(string library, string consumer)
    {
        var compilation = TranspileHelper.CompileConsumer(
            consumer,
            TranspileHelper.CompileLibrary(library)
        );

        var transformer = TranspileHelper.NewTransformer(compilation);
        var printer = new Printer(moduleSpecifiers: transformer.ModuleSpecifiers);

        var files = transformer
            .TransformAll()
            .ToDictionary(file => file.FileName, file => printer.Print(file));

        return (files, transformer);
    }

    /// <summary>The names the file imports from <paramref name="module"/>.</summary>
    private static IReadOnlyList<string> ImportedNames(string file, string module)
    {
        var pattern =
            $@"import\s+(?:type\s+)?\{{([^}}]*)\}}\s+from\s+""{Regex.Escape(module)}""\s*;";

        var names = new List<string>();

        foreach (Match match in Regex.Matches(file, pattern, RegexOptions.Singleline))
        {
            foreach (var entry in match.Groups[1].Value.Split(','))
            {
                var trimmed = entry.Trim();

                if (trimmed.StartsWith("type ", StringComparison.Ordinal))
                    trimmed = trimmed[5..].Trim();

                if (trimmed.Length > 0)
                    names.Add(trimmed);
            }
        }

        return names;
    }
}
