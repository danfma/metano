using Metano.Compiler.Diagnostics;
using Metano.Compiler.TypeScript;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Metano.Tests;

/// <summary>
/// #961 (spec 013 FR-018, FR-032, DECIDED-24): a call into an overloaded
/// module function or extension method of a project-referenced package binds to
/// the fast path its barrel claimed, imported from the package, instead of the
/// variadic dispatcher. A producer read from metadata only keeps the
/// dispatcher, and a fast-path name another function of the consumer already
/// holds never binds to the wrong function.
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

    [Test]
    public async Task RetargetedProjectReference_BindsTheFastPathsLikeTheSourceOne()
    {
        var retargeted = TranspileHelper.CompileLibraryToBeRetargeted(Library);
        var source = TranspileHelper.CompileLibrary(Library);

        var referenced = TranspileHelper
            .CompileConsumer(MetanuiConsumer, retargeted)
            .GetAssemblyOrModuleSymbol(
                TranspileHelper.CompileConsumer(MetanuiConsumer, retargeted).References.Last()
            );

        await Assert.That(referenced is ISourceAssemblySymbol).IsFalse();

        var viaRetargeted = TranspileHelper.TranspileConsumerAndDiagnostics(
            MetanuiConsumer,
            retargeted
        );

        var viaSource = TranspileHelper.TranspileConsumerAndDiagnostics(MetanuiConsumer, source);

        await Assert
            .That(viaRetargeted.Files["app/use.ts"])
            .Contains("for_SourceKeyItem<BenchRow, number>(src,");
        await Assert.That(viaRetargeted.Files["app/use.ts"]).Contains("twiceX(21)");
        await Assert.That(viaRetargeted.Files["app/use.ts"]).Contains("paddingHV(grid, 1, 2)");
        await Assert
            .That(viaRetargeted.Files["app/use.ts"])
            .IsEqualTo(viaSource.Files["app/use.ts"]);
        await Assert.That(viaRetargeted.Diagnostics.Count).IsEqualTo(viaSource.Diagnostics.Count);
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
    /// fast paths claimed: the call keeps the producer's dispatcher, so it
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

        await Assert.That(use).Contains("twice(21)");
        await Assert.That(use).Contains("for_<BenchRow, number>(src,");
        await Assert.That(use).Contains("show(true, \"a\", \"b\")");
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
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("acme-lib")]

            namespace Lib;

            [NoContainer]
            public static class Echoes
            {
                public static string Echo<T>(T value) => "one";

                public static string Echo<T>(T value, int times) => "two";
            }

            public class Widget { }

            public static class Widgets
            {
                public static string Tag<T>(this Widget w, T v) => "a";

                public static string Tag<T>(this Widget w, T v, int n) => "b";
            }
            """;

        const string consumer = """
            using Metano.Annotations;
            using Lib;
            using static Lib.Echoes;

            [assembly: TranspileAssembly]

            namespace App;

            public static class Use
            {
                public static string Run() =>
                    Echo(new { A = 1 })
                    + Echo("x")
                    + Echo(1, 2)
                    + new Widget().Tag(new { A = 1 })
                    + new Widget().Tag("x");
            }
            """;

        var (files, diagnostics) = TranspileHelper.TranspileWithLibraryAndDiagnostics(
            library,
            consumer
        );
        var use = files["app/use.ts"];

        await Assert.That(use).Contains("echo(throwError(");
        await Assert.That(use).Contains("echoValue<string>(\"x\")");
        await Assert.That(use).Contains("echoValueTimes<number>(1, 2)");
        await Assert.That(use).Contains("tag(new Widget(), throwError(");
        await Assert.That(use).DoesNotContain("tag(new Widget(), \"x\")");
        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();
    }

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
                public static string Run(Widget w) =>
                    w.Describe(5)
                    + ","
                    + w.Describe(5, 3)
                    + ","
                    + w.Describe<int>("l", 1, 2)
                    + ","
                    + w.Describe("l", 1, 2)
                    + ","
                    + w.Describe<int>("l");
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
            .IsEqualTo("d1,d3,l2,l2,l0");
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
        var line = file.Split('\n')
            .Select(text => text.TrimEnd('\r'))
            .First(text => text.StartsWith("import {") && text.EndsWith($"from \"{module}\";"));

        return line[(line.IndexOf('{') + 1)..line.IndexOf('}')]
            .Split(',')
            .Select(name => name.Trim().Replace("type ", ""))
            .Where(name => name.Length > 0)
            .ToList();
    }
}
