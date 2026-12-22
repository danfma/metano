using Metano.Compiler.Diagnostics;
using Metano.Compiler.TypeScript;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Metano.Tests;

/// <summary>
/// #961 (spec 013 FR-032): a call into a referenced package reaches the function C#
/// bound. Each case transpiles against project references and against metadata-only
/// images, runs the emitted code and compares it with what .NET prints.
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
            .That(
                diagnostics.Where(d =>
                    d.Code == DiagnosticCodes.UnsupportedFeature
                    && d.Severity == MetanoDiagnosticSeverity.Error
                )
            )
            .IsNotEmpty();
    }

    /// <summary>
    /// Transpiles <paramref name="consumer"/> against <paramref name="libraries"/> and
    /// prints what <c>Use.run()</c> returns when the output runs.
    /// </summary>
    private static async Task<string> RunUse(
        string consumer,
        bool images,
        (string Package, string Source)[] libraries
    )
    {
        var (files, diagnostics) = TranspileAgainst(consumer, images, libraries);

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        var packages = libraries
            .Select(library =>
                (
                    library.Package,
                    (IReadOnlyDictionary<string, string>)TranspileHelper.Transpile(library.Source)
                )
            )
            .ToArray();

        const string driver = """
            import { Use } from './app/use.ts';

            console.log(Use.run());
            """;

        return await Support.BunTestRunner.Run(files, driver, packages);
    }

    private static (
        Dictionary<string, string> Files,
        IReadOnlyList<MetanoDiagnostic> Diagnostics
    ) TranspileAgainst(string consumer, bool images, (string Package, string Source)[] libraries)
    {
        var references = libraries.Select(
            (library, index) => ReferenceTo(library.Source, "Library" + index, images)
        );

        var compilation = CSharpCompilation.Create(
            "TestConsumer",
            [CSharpSyntaxTree.ParseText(consumer, new CSharpParseOptions(LanguageVersion.Preview))],
            TranspileHelper.BaseReferences.Concat(references),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
        );

        var errors = compilation
            .GetDiagnostics()
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ToList();

        if (errors.Count > 0)
            throw new InvalidOperationException(string.Join("\n", errors));

        var (ir, transformer) = TranspileHelper.NewTransformerWithIr(compilation);
        var printer = new Printer(moduleSpecifiers: transformer.ModuleSpecifiers);

        var files = transformer
            .TransformAll()
            .ToDictionary(file => file.FileName, file => printer.Print(file));

        return (files, ir.Diagnostics.Concat(transformer.Diagnostics).ToList());
    }

    private static MetadataReference ReferenceTo(string source, string assemblyName, bool image)
    {
        var library = TranspileHelper.CompileLibrary(source, assemblyName);

        if (!image)
            return library.ToMetadataReference();

        using var stream = new MemoryStream();
        var emitted = library.Emit(stream);

        if (!emitted.Success)
            throw new InvalidOperationException(string.Join("\n", emitted.Diagnostics));

        return MetadataReference.CreateFromImage(stream.ToArray());
    }
}
