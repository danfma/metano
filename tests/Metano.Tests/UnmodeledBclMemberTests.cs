using Metano.Compiler.Diagnostics;

namespace Metano.Tests;

/// <summary>
/// BCL members the lowering cannot model report MS0001 instead of emitting an undefined
/// property or a missing method: the <c>DateTime</c> kind members (a <c>PlainDateTime</c> has
/// no kind) and the <c>HashCode</c> overloads the runtime accumulator lacks.
/// </summary>
public class UnmodeledBclMemberTests
{
    [Test]
    [Arguments("d.Kind", "'DateTime.Kind' is not supported")]
    [Arguments("d.ToUniversalTime()", "'DateTime.ToUniversalTime' is not supported")]
    [Arguments("d.ToLocalTime()", "'DateTime.ToLocalTime' is not supported")]
    [Arguments(
        "DateTime.SpecifyKind(d, DateTimeKind.Utc)",
        "'DateTime.SpecifyKind' is not supported"
    )]
    public async Task DateTimeKindMembers_ReportMs0001(string expression, string message)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [Transpile]
            public class Stamps
            {
                public object Run(DateTime d) => {{expression}};
            }
            """
        );

        var report = await Assert.That(diagnostics).HasSingleItem();

        await Assert.That(report.Code).IsEqualTo(DiagnosticCodes.UnsupportedFeature);
        await Assert.That(report.Message).Contains(message);
    }

    [Test]
    [Arguments(
        "Func<DateTime> f = d.ToUniversalTime;",
        "'DateTime.ToUniversalTime' is not supported"
    )]
    [Arguments("Func<DateTime> f = d.ToLocalTime;", "'DateTime.ToLocalTime' is not supported")]
    [Arguments("var f = (d.ToUniversalTime);", "'DateTime.ToUniversalTime' is not supported")]
    [Arguments(
        "var f = new Func<DateTime>(d.ToUniversalTime);",
        "'DateTime.ToUniversalTime' is not supported"
    )]
    [Arguments(
        "Func<DateTime, DateTimeKind, DateTime> f = DateTime.SpecifyKind;",
        "'DateTime.SpecifyKind' is not supported"
    )]
    [Arguments(
        "Func<DateTime, DateTimeKind, DateTime> f = SpecifyKind;",
        "'DateTime.SpecifyKind' is not supported"
    )]
    [Arguments(
        "Action<ReadOnlySpan<byte>> f = new HashCode().AddBytes;",
        "'HashCode.AddBytes' is not supported"
    )]
    [Arguments(
        "Action f = token.ThrowIfCancellationRequested;",
        "'CancellationToken.ThrowIfCancellationRequested' is not supported"
    )]
    [Arguments("Consume(d.ToUniversalTime);", "'DateTime.ToUniversalTime' is not supported")]
    [Arguments(
        "Func<ValueTask> f = cursor.DisposeAsync;",
        "'IAsyncEnumerator.DisposeAsync' is not supported"
    )]
    [Arguments(
        "Action<string, IEqualityComparer<string>> f = new HashCode().Add;",
        "'HashCode.Add' with an IEqualityComparer"
    )]
    public async Task UnmodeledMethodGroups_ReportOnceAndEmitAPlaceholder(
        string statement,
        string message
    )
    {
        var source = $$"""
            using System;
            using System.Collections.Generic;
            using System.Threading;
            using System.Threading.Tasks;
            using static System.DateTime;
            using Metano.Annotations;

            [Transpile]
            public class Stamps
            {
                public void Run(
                    DateTime d,
                    CancellationToken token,
                    IAsyncEnumerator<int> cursor
                )
                {
                    {{statement}}
                }

                private static void Consume(Func<DateTime> read) { }
            }
            """;

        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(source);
        var (dartFiles, dartDiagnostics) = TranspileHelper.TranspileDart(source);

        var report = await Assert.That(diagnostics).HasSingleItem();

        await Assert.That(report.Code).IsEqualTo(DiagnosticCodes.UnsupportedFeature);
        await Assert.That(report.Message).Contains(message);
        await Assert
            .That(files["stamps.ts"])
            .Contains(
                "(() => throwError(new Error(\"Unsupported expression: UnmodeledBclMethodGroup\"))) as "
            );

        var dartReport = await Assert.That(dartDiagnostics).HasSingleItem();

        await Assert.That(dartReport.Message).Contains(message);
        await Assert
            .That(dartFiles.Values.Single())
            .Contains(
                "=> (throw UnsupportedError('Unsupported expression: UnmodeledBclMethodGroup')))"
            );
    }

    [Test]
    public async Task StaticFieldMethodGroup_ThrowsWhenInvokedNotWhenLoaded()
    {
        const string source = """
            using System;
            using Metano.Annotations;

            [Transpile]
            public class Stamps
            {
                public static readonly Func<DateTime, DateTimeKind, DateTime> Specify =
                    DateTime.SpecifyKind;
            }
            """;

        var (files, _) = TranspileHelper.TranspileWithDiagnostics(source);
        var (dartFiles, _) = TranspileHelper.TranspileDart(source);

        await Assert
            .That(files["stamps.ts"])
            .Contains(
                "(() => throwError(new Error(\"Unsupported expression: UnmodeledBclMethodGroup\"))) "
                    + "as (arg1: Temporal.PlainDateTime, arg2: DateTimeKind) => Temporal.PlainDateTime"
            );
        await Assert
            .That(dartFiles.Values.Single())
            .Contains(
                "((arg1, arg2) => (throw UnsupportedError('Unsupported expression: UnmodeledBclMethodGroup')))"
            );
    }

    [Test]
    public async Task ModeledMethodGroups_ReportNothing()
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile]
            public class Hashes
            {
                public int Run(string a)
                {
                    var hash = new HashCode();
                    Action<string> add = hash.Add;
                    Func<double, double> root = Math.Sqrt;
                    add(a);

                    return (int)root(hash.ToHashCode());
                }
            }
            """
        );

        await Assert.That(diagnostics).IsEmpty();
        await Assert.That(files["hashes.ts"]).Contains("delegateBind(hash, hash.add)");
        await Assert.That(files["hashes.ts"]).Contains("Math.sqrt");
        await Assert.That(files["hashes.ts"]).DoesNotContain("Unsupported expression");
    }

    [Test]
    [Arguments(
        "hash.Add(a, StringComparer.Ordinal)",
        "string a",
        "'HashCode.Add' with an IEqualityComparer"
    )]
    [Arguments(
        "hash.AddBytes(new byte[] { 1, 2 })",
        "string a",
        "'HashCode.AddBytes' is not supported"
    )]
    public async Task HashCodeOverloads_ReportMs0001(
        string statement,
        string parameter,
        string message
    )
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            [Transpile]
            public class Hashes
            {
                public int Run({{parameter}})
                {
                    var hash = new HashCode();
                    {{statement}};

                    return hash.ToHashCode();
                }
            }
            """
        );

        await Assert
            .That(
                diagnostics.Count(diagnostic =>
                    diagnostic.Code == DiagnosticCodes.UnsupportedFeature
                    && diagnostic.Message.Contains(message)
                )
            )
            .IsEqualTo(1);
    }

    [Test]
    public async Task HashCodeAdd_WithoutAComparerReportsNothing()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            [Transpile]
            public class Hashes
            {
                public int Run(string a)
                {
                    var hash = new HashCode();
                    hash.Add(a);

                    return hash.ToHashCode();
                }
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnsupportedFeature))
            .IsEmpty();
    }
}
