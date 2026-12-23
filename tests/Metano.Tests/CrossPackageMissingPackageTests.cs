using Metano.Compiler.Diagnostics;
using static Metano.Tests.Support.ReferencedProjects;

namespace Metano.Tests;

/// <summary>
/// #961 (baseline FR-062): a referenced project that is no package has nothing to import
/// from. MS0007 is reported for the references that are left in the emitted modules; a
/// reference that lowers away reports nothing.
/// </summary>
public class CrossPackageMissingPackageTests
{
    private const string MarkedOnly = """
        using System;
        using Metano.Annotations;
        using Metano.Annotations.TypeScript;

        namespace Lib;

        [Transpile]
        public static class Consts
        {
            [Emit("($0 * 2)")]
            public static int Dbl(int value) => throw new NotSupportedException();

            [Emit("($0 + 1)")]
            public static int Inc(this int value) => throw new NotSupportedException();

            extension(int value)
            {
                [Emit("($0 * 3)")]
                public int Triple() => throw new NotSupportedException();
            }
        }

        [Transpile]
        public class Tool
        {
            [Emit("($0 - 1)")]
            public static int Dec(int value) => throw new NotSupportedException();
        }

        [Transpile, PlainObject]
        public record Dto(int X, string Name);

        [Transpile, NoContainer]
        public static class Amb
        {
            public const int K = 3;

            [External, Name("Infinity")]
            public static double Infinite => throw new NotSupportedException();
        }

        [NoContainer]
        public static class Globals
        {
            [Name("parseInt")]
            public static int Parse(string text) => throw new NotSupportedException();

            [External, Name("NaN")]
            public static double NotANumber => throw new NotSupportedException();
        }

        [Transpile, NoContainer]
        public static class Tpl
        {
            [Emit("($0 + 10)")]
            public static int Plus(int value) => throw new NotSupportedException();

            [Ignore]
            public static int Hidden() => 0;

            public class Box { }

            [NoContainer]
            public static class Deep
            {
                public static int F() => 1;

                public static int P => 2;
            }
        }

        [Transpile, Ignore(TargetLanguage.TypeScript)]
        public static class DotNetOnly
        {
            public static int F() => 1;
        }
        """;

    private const string Unpublished = """
        using System;
        using System.Runtime.CompilerServices;
        using Metano.Annotations;
        using Metano.Annotations.TypeScript;

        [assembly: TranspileAssembly]
        [assembly: InternalsVisibleTo("TestConsumer")]

        namespace Lib;

        [External, Name("Date")]
        public class JsDate
        {
            public int GetFullYear() => throw new NotSupportedException();
        }

        public static class Inlined
        {
            [Inline]
            public static int Next => 43;

            [Emit("($0 * 2)")]
            public static int Twice(int value) => throw new NotSupportedException();

            [Import("dirname", "node:path")]
            public static string Dir(string path) => throw new NotSupportedException();
        }

        [Import("posix", "node:path")]
        public static class Paths
        {
            [Name("basename")]
            public static string Basename(string path) => throw new NotSupportedException();
        }

        internal static class Secret
        {
            internal static int F() => 1;
        }
        """;

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ReferencesThatLowerAway_NeedNoPackage(bool images)
    {
        var consumer = Consumer(
            """
            public static string Run()
            {
                var dto = new Dto(1, "a");

                var numbers = $"{Consts.Dbl(2)},{4.Inc()},{5.Triple()},{Tool.Dec(3)},{Tpl.Plus(1)}";
                var hosted = $"{Globals.Parse("7")},{Globals.NotANumber},{Amb.Infinite}";

                return $"{numbers},{dto.X}{dto.Name},{hosted}";
            }
            """
        );

        var output = await RunUse(consumer, images, [("", MarkedOnly)]);

        await Assert.That(output).IsEqualTo("4,5,15,2,11,1a,7,NaN,Infinity");
    }

    [Test]
    [Arguments(false, "public static Dto Run(Dto dto) => dto;", "Lib.Dto")]
    [Arguments(true, "public static Dto Run(Dto dto) => dto;", "Lib.Dto")]
    [Arguments(false, "public static int Run() => Amb.K;", "Lib.Amb")]
    [Arguments(true, "public static int Run() => Amb.K;", "Lib.Amb")]
    [Arguments(false, "public static object Run() => new Tpl.Box();", "Lib.Tpl")]
    [Arguments(true, "public static object Run() => new Tpl.Box();", "Lib.Tpl")]
    [Arguments(false, "public static int Run() => Tpl.Deep.F();", "Lib.Tpl")]
    [Arguments(true, "public static int Run() => Tpl.Deep.F();", "Lib.Tpl")]
    [Arguments(false, "public static int Run() => Tpl.Deep.P;", "Lib.Tpl")]
    [Arguments(true, "public static int Run() => Tpl.Deep.P;", "Lib.Tpl")]
    public async Task ReferenceLeftInTheModule_IsAnError(bool images, string member, string type)
    {
        var (_, diagnostics) = TranspileAgainst(Consumer(member), images, [("", MarkedOnly)]);

        await AssertReportsMissingPackage(diagnostics, type);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ImportTypeOfAProjectThatIsNotAPackage_IsAnError(bool images)
    {
        var consumer = Consumer("""public static string Run() => Paths.Basename("x/a");""");

        var (_, diagnostics) = TranspileAgainst(consumer, images, [("", Unpublished)]);

        await AssertReportsMissingPackage(diagnostics, "Lib.Paths");
    }

    [Test]
    [Arguments(false, "money.js")]
    [Arguments(true, "money.js")]
    [Arguments(false, "")]
    [Arguments(true, "")]
    public async Task TypeTheConsumerBindsItself_NeedsNoPackageOfItsProject(
        bool images,
        string package
    )
    {
        const string library = """
            using Metano.Annotations;

            namespace Lib;

            [Transpile]
            public class Other { }

            public class Money { }
            """;

        var consumer = $$"""
            using Metano.Annotations;
            using Lib;

            [assembly: TranspileAssembly]
            [assembly: ExportFromBcl(typeof(Money), FromPackage = "{{package}}", ExportedName = "Money")]

            namespace App;

            public static class Use
            {
                public static Money Same(Money money) => money;
            }
            """;

        var (files, diagnostics) = TranspileAgainst(consumer, images, [("", library)]);

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        await Assert
            .That(files["app/use.ts"].Contains("import type { Money } from \"money.js\";"))
            .IsEqualTo(package.Length > 0);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ConstraintNoProjectDeclares_IsDropped(bool images)
    {
        const string library = """
            using Metano.Annotations;

            namespace Lib;

            [Transpile]
            public class Other { }

            public interface IShape { }
            """;

        var consumer = Consumer("public static T Keep<T>(T value) where T : IShape => value;");

        var (files, diagnostics) = TranspileAgainst(consumer, images, [("", library)]);

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        await Assert.That(files["app/use.ts"]).DoesNotContain("IShape");
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ConstraintOfAProjectThatIsNotAPackage_IsAnError(bool images)
    {
        const string library = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace Lib;

            public interface IShape { }
            """;

        var consumer = Consumer("public static T Keep<T>(T value) where T : IShape => value;");

        var (_, diagnostics) = TranspileAgainst(consumer, images, [("", library)]);

        await AssertReportsMissingPackage(diagnostics, "Lib.IShape");
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task InternalFunctionSeenByTheConsumer_IsAnError(bool images)
    {
        var (_, diagnostics) = TranspileAgainst(
            Consumer("public static int Run() => Secret.F();"),
            images,
            [("", Unpublished)]
        );

        await AssertReportsMissingPackage(diagnostics, "Lib.Secret");
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TypeIgnoredByTheTarget_ReportsOnlyThat(bool images)
    {
        var (_, diagnostics) = TranspileAgainst(
            Consumer("public static int Run() => DotNetOnly.F();"),
            images,
            [("", MarkedOnly)]
        );

        await Assert
            .That(
                diagnostics
                    .Where(d => d.Severity == MetanoDiagnosticSeverity.Error)
                    .Select(d => d.Code)
                    .Distinct()
            )
            .IsEquivalentTo([DiagnosticCodes.IgnoreReferencedByTranspiledCode]);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task BindingsThatNameNoPackage_NeedNone(bool images)
    {
        // An [Inline] body exists in source only, so an image leaves no way to expand it.
        var inlined = images ? "0" : "Inlined.Next";

        var consumer = Consumer(
            $$"""
            public static string Run(JsDate date) =>
                $"{date.GetFullYear()},{{{inlined}}},{Inlined.Twice(1)},{Inlined.Dir("a/b")}";
            """
        );

        var (files, diagnostics) = TranspileAgainst(consumer, images, [("", Unpublished)]);

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        var output = await Support.BunTestRunner.Run(
            files,
            """
            import { Use } from './app/use.ts';

            console.log(Use.run(new Date(2020, 1, 1)));
            """
        );

        await Assert.That(output).IsEqualTo($"2020,{(images ? 0 : 43)},2,a");
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task OwnTypeNamedAsOneOfAReferencedProject_IsTheOneBound(bool images)
    {
        const string library = """
            using Metano.Annotations;

            namespace Lib;

            [Transpile]
            public static class Calc
            {
                public static int Twice(int value) => value * 2;
            }

            [Transpile]
            public record Todo(string Title);
            """;

        const string consumer = """
            using Metano.Annotations;

            [assembly: TranspileAssembly]

            namespace Lib
            {
                public static class Calc
                {
                    public static int Twice(int value) => value * 3;
                }

                public record Todo(string Title);
            }

            namespace App
            {
                public static class Use
                {
                    public static string Run() =>
                        $"{Lib.Calc.Twice(21)},{new Lib.Todo("own").Title}";
                }
            }
            """;

        // The reference has the consumer's own assembly name, as the packaged consumer of
        // the build smoke test has.
        var (files, diagnostics) = TranspileAgainst(
            consumer,
            images,
            [("", library)],
            libraryAssemblyName: "TestConsumer"
        );

        await Assert
            .That(diagnostics.Where(d => d.Severity == MetanoDiagnosticSeverity.Error))
            .IsEmpty();

        var output = await Support.BunTestRunner.Run(
            files,
            """
            import { Use } from './app/use.ts';

            console.log(Use.run());
            """
        );

        await Assert.That(output).IsEqualTo("63,own");
    }

    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task CallIntoAProjectThatIsNotAPackage_IsAnError(bool images, bool emitPackage)
    {
        var packageAttribute = emitPackage ? "[assembly: EmitPackage(\"pkg-a\")]" : "";

        var library = $$"""
            using Metano.Annotations;

            {{packageAttribute}}

            namespace Lib;

            [Transpile]
            public static class Loose
            {
                public static int Twice(int value) => value * 2;
            }
            """;

        var (_, diagnostics) = TranspileAgainst(
            Consumer("public static int Run() => Loose.Twice(21);"),
            images,
            [("", library)]
        );

        await AssertReportsMissingPackage(diagnostics, "Lib.Loose");
    }

    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task ExtensionCallIntoAProjectThatIsNotAPackage_IsAnError(bool images, bool block)
    {
        var member = block
            ? "extension(int value) { public int Twice() => value * 2; }"
            : "public static int Twice(this int value) => value * 2;";

        var attributes = block ? "Transpile, NoContainer" : "Transpile";

        var library = $$"""
            using Metano.Annotations;

            namespace Lib;

            [{{attributes}}]
            public static class Loose
            {
                {{member}}
            }
            """;

        var (_, diagnostics) = TranspileAgainst(
            Consumer("public static int Run() => 21.Twice();"),
            images,
            [("", library)]
        );

        await AssertReportsMissingPackage(diagnostics, "Lib.Loose");
    }

    /// <summary>A consumer whose <c>App.Use</c> holds <paramref name="member"/>.</summary>
    private static string Consumer(string member) =>
        $$"""
            using Metano.Annotations;
            using Lib;

            [assembly: TranspileAssembly]

            namespace App;

            public static class Use
            {
                {{member}}
            }
            """;

    private static async Task AssertReportsMissingPackage(
        IReadOnlyList<MetanoDiagnostic> diagnostics,
        string type
    ) =>
        await Assert
            .That(
                diagnostics.Any(d =>
                    d.Severity == MetanoDiagnosticSeverity.Error
                    && d.Code == DiagnosticCodes.CrossPackageResolution
                    && d.Message.Contains($"'{type}'")
                )
            )
            .IsTrue();
}
