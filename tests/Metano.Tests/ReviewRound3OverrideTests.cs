using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

public class ReviewRound3OverrideTests
{
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task A1_SingleInterfaceImplementationBesideReservedName_IsAnError(
        bool declaresOverride
    )
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [Transpile]
            public class Widget { public virtual string Run() => "widget"; }
            [Transpile]
            public class Middle : Widget { public override string Run() => "middle"; }
            [Transpile]
            public interface IRunner { string Run(int x); }
            [Transpile]
            public class Custom : Middle, IRunner
            {
                {{(declaresOverride ? "public override string Run() => \"custom\";" : "")}}
                public string Run(int x) => "int";
            }
            [Transpile]
            public static class Calls
            {
                public static string Call() { IRunner runner = new Custom(); return runner.Run(1); }
            }
            """
        );

        var errors = diagnostics
            .Where(d => d.Code == "MS0001" && d.Severity == MetanoDiagnosticSeverity.Error)
            .ToList();

        await Assert.That(errors).IsNotEmpty();
        await Assert.That(errors.Any(d => d.Message.Contains("Custom.Run"))).IsTrue();

        foreach (var error in errors)
            await Assert
                .That(error.Location!.SourceTree!.GetText().ToString(error.Location.SourceSpan))
                .IsEqualTo("Run");
    }

    [Test]
    public async Task A2_InterfaceDispatcherOverAnInheritedPlainName_IsAnError()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile]
            public class Widget { public virtual string Build() => "widget"; }
            [Transpile]
            public interface IBuilder
            {
                string Build(int x);
                string Build(string x);
            }
            [Transpile]
            public class Custom : Widget, IBuilder
            {
                public string Build(int x) => "int";
                public string Build(string x) => "string";
            }
            [Transpile]
            public static class Calls
            {
                public static string Call() { Widget widget = new Custom(); return widget.Build(); }
            }
            """
        );

        await Assert
            .That(
                diagnostics.Any(d =>
                    d.Code == "MS0001" && d.Severity == MetanoDiagnosticSeverity.Error
                )
            )
            .IsTrue();
    }

    [Test]
    public async Task A4_UnavailableMetadataDispatcher_IsAnErrorForCallAndDelegate()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithLibraryImageAndDiagnostics(
            """
            using Metano.Annotations;
            [assembly: TranspileAssembly]
            [assembly: EmitPackage("acme-lib")]
            public class Root { public virtual string Run() => "root"; }
            public class Middle : Root
            {
                public override string Run() => "middle";
                public string Run(int x) => "int";
            }
            """,
            """
            [Transpile]
            public static class Calls
            {
                public static string Call() => new Middle().Run(1);
                public static System.Func<int, string> Bind() => new Middle().Run;
            }
            """
        );

        var unsupported = diagnostics.Where(d => d.Code == "MS0001").ToList();

        await Assert.That(unsupported.Count).IsEqualTo(2);

        foreach (var diagnostic in unsupported)
            await Assert.That(diagnostic.Severity).IsEqualTo(MetanoDiagnosticSeverity.Error);

        var policy = new DiagnosticPolicy(NoWarn: new HashSet<string> { "MS0001" });

        await Assert.That(DiagnosticPolicy.Default.Apply(unsupported).Count).IsEqualTo(2);
        await Assert.That(policy.Apply(unsupported).Count).IsEqualTo(2);
    }
}
