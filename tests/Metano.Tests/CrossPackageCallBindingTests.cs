using Metano.Compiler.Diagnostics;
using static Metano.Tests.Support.ReferencedProjects;

namespace Metano.Tests;

/// <summary>
/// #961 (spec 013 FR-032): a call into a referenced package reaches the function C#
/// bound. Cases over a referenced package transpile against project references and
/// against metadata-only images; those that claim what the output does run it.
/// </summary>
public class CrossPackageCallBindingTests
{
    private const string PackageA = """
        using Metano.Annotations;

        [assembly: TranspileAssembly]
        [assembly: EmitPackage("pkg-a")]

        namespace PkgA;

        [NoContainer]
        public static class CalcA
        {
            public static string Twice(int x) => "a-int";

            public static string Twice(string s) => "a-string";

            public static string Shout(int x) => "a-shout";

            public static string Tag(this int x) => "a-tag";
        }
        """;

    private const string PackageB = """
        using Metano.Annotations;

        [assembly: TranspileAssembly]
        [assembly: EmitPackage("pkg-b")]

        namespace PkgB;

        [NoContainer]
        public static class CalcB
        {
            public static string Twice(int x) => "b-int";

            public static string Twice(double d) => "b-double";

            public static string Shout(int x) => "b-shout";

            public static string Tag(this string x) => "b-tag";
        }
        """;

    private const string NestedContainers = """
        using Metano.Annotations;

        [assembly: TranspileAssembly]
        [assembly: EmitPackage("pkg-a")]

        namespace PkgA;

        [NoContainer]
        public static class Top
        {
            public static string Root() => "root";

            [NoContainer]
            public static class Under
            {
                public static string Foo() => "under";
            }
        }

        public class Generic<T>
        {
            [NoContainer]
            public static class Inside
            {
                public static string Bar() => "generic";
            }
        }

        public static class Outer
        {
            public static class Middle
            {
                [NoContainer]
                public static class Inner
                {
                    public static int Count = 5;

                    public static string Baz() => "baz";

                    public static string Again() => Baz();
                }
            }
        }

        public sealed record Box(int Value)
        {
            [NoContainer]
            public static class Tools
            {
                public static string Qux() => "record";
            }
        }
        """;

    private const string NestedCalls =
        "PkgA.Top.Root() + PkgA.Top.Under.Foo() + PkgA.Generic<int>.Inside.Bar() + PkgA.Box.Tools.Qux() "
        + "+ Baz() + Again() + group() + Count";

    private const string QueriedContainers = """
        using Metano.Annotations;

        [assembly: TranspileAssembly]
        [assembly: EmitPackage("pkg-a")]

        namespace PkgA
        {
            [ExportedAsModule]
            public static class Extras
            {
                public static int Counter = 10;

                public static int Twice(int value) => value * 2;

                public static int Twice(string value) => value.Length * 2;

                public static int Thrice(int value) => value * 3;

                [NoContainer]
                public static class Deep
                {
                    public static int Next(int value) => value + 1;
                }
            }
        }
        """;

    private const string Queries = """
        public static IQueryable<int> Overload(IQueryable<int> items) =>
            items.Select(x => Extras.Twice(x));

        public static IQueryable<int> Single(IQueryable<int> items) =>
            items.Select(x => Extras.Thrice(x));

        public static IQueryable<int> Field(IQueryable<int> items) =>
            items.Select(x => x + Extras.Counter);

        public static IQueryable<int> Nested(IQueryable<int> items) =>
            items.Select(x => Extras.Deep.Next(x));

        public static IQueryable<int> Fused(IQueryable<int> items) =>
            items
                .Where(x => Extras.Twice(x) > 2)
                .Where(x => Extras.Twice("ab") + Extras.Thrice(x) > 10);
        """;

    private const string QueryDriver = """
        import { compileLambdaBody } from 'metano-runtime/system/linq';
        import { Use } from './app/use.ts';

        const stages = Symbol.for('metano-runtime/system/linq:stages');
        const source = [1, 2, 3];

        for (const query of [Use.overload, Use.single, Use.field, Use.nested]) {
          const result = query(source) as any;
          const tree = compileLambdaBody(result[stages][0].queryable);
          console.log(JSON.stringify([Array.from(result), source.map(tree)]));
        }

        const fused = Use.fused(source) as any;
        const predicate = compileLambdaBody(fused[stages][0].queryable);
        console.log(JSON.stringify([Array.from(fused), source.filter(predicate)]));
        """;

    private const string QueryResults =
        "[[2,4,6],[2,4,6]]\n"
        + "[[3,6,9],[3,6,9]]\n"
        + "[[11,12,13],[11,12,13]]\n"
        + "[[2,3,4],[2,3,4]]\n"
        + "[[3],[3]]";

    private static readonly (string Package, string Source)[] TwoPackages =
    [
        ("pkg-a", PackageA),
        ("pkg-b", PackageB),
    ];

    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task SameNameInTwoPackages_EachCallReachesItsOwnPackage(bool images, bool reversed)
    {
        const string consumer = """
            using System;
            using Metano.Annotations;
            using PkgA;
            using PkgB;

            [assembly: TranspileAssembly]

            namespace App;

            public static class Use
            {
                public static string Run()
                {
                    Func<int, string> a = CalcA.Shout;
                    Func<int, string> b = CalcB.Shout;

                    return CalcA.Twice(1) + "," + CalcB.Twice(1) + "," + CalcA.Shout(1) + ","
                        + CalcB.Shout(1) + "," + a(1) + "," + b(1) + "," + 1.Tag() + ","
                        + "s".Tag();
                }
            }
            """;

        var libraries = reversed ? TwoPackages.Reverse().ToArray() : TwoPackages;

        var output = await RunUse(consumer, images, libraries);

        await Assert
            .That(output)
            .IsEqualTo("a-int,b-int,a-shout,b-shout,a-shout,b-shout,a-tag,b-tag");
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task NameTheConsumerDeclaresToo_ReferencedCallReachesThePackage(bool images)
    {
        const string consumer = """
            using Metano.Annotations;
            using PkgB;

            [assembly: TranspileAssembly]

            namespace App;

            [NoContainer]
            public static class Mine
            {
                public static string Shout(int x) => "own-shout";
            }

            public static class Use
            {
                public static string Run() => Mine.Shout(1) + "," + CalcB.Shout(1);
            }
            """;

        var output = await RunUse(consumer, images, [("pkg-b", PackageB)]);

        await Assert.That(output).IsEqualTo("own-shout,b-shout");
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ExtensionBlockMemberOfAContainerlessClass_IsImportedFromItsPackage(
        bool images
    )
    {
        const string library = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("pkg-a")]

            namespace PkgA;

            [NoContainer]
            public static class Blocks
            {
                extension(int value)
                {
                    public string Blocky() => "block" + value;
                }
            }
            """;

        const string consumer = """
            using Metano.Annotations;
            using PkgA;

            [assembly: TranspileAssembly]

            namespace App;

            public static class Use
            {
                public static string Run() => 1.Blocky();
            }
            """;

        var output = await RunUse(consumer, images, [("pkg-a", library)]);

        await Assert.That(output).IsEqualTo("block1");
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task MembersOfANestedContainerlessClass_AreReachedThroughTheirContainer(
        bool images
    )
    {
        var consumer = $$"""
            using System;
            using Metano.Annotations;
            using static PkgA.Outer.Middle.Inner;

            [assembly: TranspileAssembly]

            namespace App;

            public static class Use
            {
                public static string Run()
                {
                    Func<string> group = Baz;

                    return {{NestedCalls}};
                }
            }
            """;

        var output = await RunUse(consumer, images, [("pkg-a", NestedContainers)]);

        await Assert.That(output).IsEqualTo("rootundergenericrecordbazbazbaz5");
    }

    [Test]
    public async Task MembersOfANestedContainerlessClassOfTheProject_AreReachedThroughIt()
    {
        var source =
            NestedContainers.Replace("[assembly: EmitPackage(\"pkg-a\")]", "")
            + """

                public static class Use
                {
                    public static string Run() =>
                        Outer.Middle.Inner.Baz() + Top.Under.Foo() + Generic<int>.Inside.Bar();
                }
                """;

        var files = TranspileHelper.Transpile(source);

        const string driver = """
            import { Use } from './pkg-a/use.ts';

            console.log(Use.run());
            """;

        var output = await Support.BunTestRunner.Run(files, driver);

        await Assert.That(output).IsEqualTo("bazundergeneric");
    }

    [Test]
    [Arguments(
        "public static string Twice(int x) => \"\"; public static string Twice(string s) => s;",
        ""
    )]
    [Arguments(
        "public static string Twice(int x) => \"\";",
        "[NoContainer] public static class Other { public static string Twice(int x) => \"\"; }"
    )]
    public async Task TwoNestedFunctionsOfOneName_AreAnError(string members, string sibling)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [assembly: TranspileAssembly]

            public static class Outer
            {
                [NoContainer]
                public static class Inner
                {
                    {{members}}
                }

                {{sibling}}
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .Contains(d =>
                d.Code == DiagnosticCodes.UnsupportedFeature
                && d.Message.Contains("is declared twice in the namespace of 'Outer'")
            );
    }

    [Test]
    [Arguments(
        "[NoContainer] private static class A { public static int Same(int x) => x; "
            + "public static int Same(string x) => 0; }",
        "A.Same(1) + A.Same(\"\")"
    )]
    [Arguments(
        "[NoContainer] private static class A { public static int Same(int x) => x; } "
            + "[NoContainer] private static class B { public static int Same(int x) => x + 1; }",
        "A.Same(1) + B.Same(1)"
    )]
    [Arguments(
        "[NoContainer] private static class A { public const int Same = 1; } "
            + "[NoContainer] private static class B { public const int Same = 2; }",
        "A.Same + B.Same"
    )]
    public async Task TwoModuleLocalMembersOfOneName_AreAnError(string nested, string sum)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [assembly: TranspileAssembly]

            public static class Outer
            {
                {{nested}}

                public static int Run() => {{sum}};
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .Contains(d =>
                d.Code == DiagnosticCodes.UnsupportedFeature
                && d.Message.Contains("declared twice in the module of 'Outer'")
            );
    }

    [Test]
    [Arguments("public")]
    [Arguments("private")]
    public async Task NameOnAnOverloadOfANestedContainerlessClass_DeclaresItUnderThatName(
        string accessibility
    )
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [assembly: TranspileAssembly]

            public static class Outer
            {
                [NoContainer]
                {{accessibility}} static class Inner
                {
                    public static int Shown(int x) => x;

                    [Name("shownText")]
                    public static int Shown(string x) => 100;
                }

                public static int Total() => Inner.Shown(1) + Inner.Shown("");
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        var output = await Support.BunTestRunner.Run(
            files,
            """
            import { Outer } from './outer.ts';

            console.log(Outer.total());
            """
        );

        await Assert.That(output).IsEqualTo("101");
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ExpressionTreeOverAReferencedContainer_CallsWhatTheClosureCalls(bool images)
    {
        var consumer = $$"""
            using System.Linq;
            using Metano.Annotations;
            using PkgA;

            [assembly: TranspileAssembly]

            namespace App;

            public static class Use
            {
                {{Queries}}
            }
            """;

        var (files, diagnostics) = TranspileAgainst(
            consumer,
            images,
            [("pkg-a", QueriedContainers)]
        );

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        var library =
            (IReadOnlyDictionary<string, string>)TranspileHelper.Transpile(QueriedContainers);

        var output = await Support.BunTestRunner.Run(files, QueryDriver, [("pkg-a", library)]);

        await Assert.That(output).IsEqualTo(QueryResults);
    }

    [Test]
    public async Task ExpressionTreeOverAContainerOfTheProject_CallsWhatTheClosureCalls()
    {
        var source = $$"""
            using System.Linq;
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace App
            {
                [ExportedAsModule]
                public static class Extras
                {
                    public static int Counter = 10;

                    public static int Twice(int value) => value * 2;

                    public static int Twice(string value) => value.Length * 2;

                    public static int Thrice(int value) => value * 3;

                    [NoContainer]
                    public static class Deep
                    {
                        public static int Next(int value) => value + 1;
                    }
                }

                public static class Use
                {
                    {{Queries}}
                }
            }
            """;

        var files = TranspileHelper.Transpile(source);
        var output = await Support.BunTestRunner.Run(files, QueryDriver);

        await Assert.That(output).IsEqualTo(QueryResults);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ExpressionTreeOverAModuleVariable_ReadsItAsTheClosureDoes(bool images)
    {
        const string library = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]
            [assembly: EmitPackage("pkg-a")]

            namespace PkgA;

            [NoContainer]
            public static class Extras
            {
                public static int Counter = 10;

                public static void Bump() => Counter++;
            }
            """;

        const string consumer = """
            using System.Linq;
            using Metano.Annotations;
            using PkgA;

            [assembly: TranspileAssembly]

            namespace App;

            public static class Use
            {
                public static IQueryable<int> Query(IQueryable<int> items) =>
                    items.Select(x => x + Extras.Counter);

                public static void Change() => Extras.Bump();
            }
            """;

        var (files, _) = TranspileAgainst(consumer, images, [("pkg-a", library)]);

        var output = await Support.BunTestRunner.Run(
            files,
            """
            import { compileLambdaBody } from 'metano-runtime/system/linq';
            import { Use } from './app/use.ts';

            const result = Use.query([1]) as any;
            const tree = compileLambdaBody(result[Symbol.for('metano-runtime/system/linq:stages')][0].queryable);
            Use.change();
            console.log(JSON.stringify([Array.from(result), [1].map(tree)]));
            """,
            [("pkg-a", TranspileHelper.Transpile(library))]
        );

        await Assert.That(output).IsEqualTo("[[12],[12]]");
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ExpressionTreeOverTwoContainersOfOneName_CapturesBoth(bool images)
    {
        static string Library(string package, int factor) =>
            $$"""
                using Metano.Annotations;

                [assembly: TranspileAssembly]
                [assembly: EmitPackage("{{package}}")]

                namespace Shared;

                [NoContainer]
                public static class Calc
                {
                    public static int Scale(int value) => value * {{factor}};
                }
                """;

        const string consumer = """
            extern alias a;
            extern alias b;
            using System.Linq;
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace App;

            public static class Use
            {
                public static IQueryable<int> Query(IQueryable<int> items) =>
                    items.Select(x => a::Shared.Calc.Scale(x) + b::Shared.Calc.Scale(x));
            }
            """;

        var (files, _) = TranspileAgainst(
            consumer,
            images,
            [("pkg-a", Library("pkg-a", 2)), ("pkg-b", Library("pkg-b", 100))],
            aliases: ["a", "b"]
        );

        var output = await Support.BunTestRunner.Run(
            files,
            """
            import { compileLambdaBody } from 'metano-runtime/system/linq';
            import { Use } from './app/use.ts';

            const result = Use.query([1, 2]) as any;
            const tree = compileLambdaBody(result[Symbol.for('metano-runtime/system/linq:stages')][0].queryable);
            console.log(JSON.stringify([Array.from(result), [1, 2].map(tree)]));
            """,
            [
                ("pkg-a", TranspileHelper.Transpile(Library("pkg-a", 2))),
                ("pkg-b", TranspileHelper.Transpile(Library("pkg-b", 100))),
            ]
        );

        await Assert.That(output).IsEqualTo("[[102,204],[102,204]]");
    }

    [Test]
    public async Task ExplicitTreeOverAnEmitTemplate_IsAnErrorOnlyWhereTheTreeIsRead()
    {
        const string source = """
            using System;
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            [NoContainer]
            public static class Sql
            {
                [Emit("($0 * 2)")]
                public static int Twice(int value) => value * 2;
            }

            public static class Probe
            {
                public static int Run([Queryable] Func<int, int> selector) => selector(1);

                public static int Call() => Run(x => Sql.Twice(x));
            }
            """;

        var (_, typeScript) = TranspileHelper.TranspileWithDiagnostics(source);
        var (_, dart) = DartTranspileHelper.Transpile(source);

        await Assert
            .That(typeScript)
            .Contains(d => d.Code == DiagnosticCodes.UnsupportedQueryableBody);

        await Assert
            .That(dart)
            .DoesNotContain(d => d.Code == DiagnosticCodes.UnsupportedQueryableBody);
    }

    [Test]
    public async Task ExpressionTreeOverAnEmitTemplateOfAContainer_IsLeftToTheClosure()
    {
        var files = TranspileHelper.Transpile(
            """
            using System.Linq;
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace App
            {
                [ExportedAsModule]
                public static class Extras
                {
                    [Emit("($0 * 7)")]
                    public static int Seven(int value) => value * 7;
                }

                public static class Use
                {
                    public static IQueryable<int> Run(IQueryable<int> items) =>
                        items.Select(x => Extras.Seven(x));
                }
            }
            """
        );

        var output = await Support.BunTestRunner.Run(
            files,
            """
            import { Use } from './app/use.ts';

            const result = Use.run([1, 2]) as any;
            const stage = result[Symbol.for('metano-runtime/system/linq:stages')][0];
            console.log(JSON.stringify([Array.from(result), stage.queryable ?? null]));
            """
        );

        await Assert.That(output).IsEqualTo("[[7,14],null]");
    }
}
