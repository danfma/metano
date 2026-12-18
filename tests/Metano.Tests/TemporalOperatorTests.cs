using Metano.Annotations;
using Metano.Compiler.Diagnostics;
using Metano.Compiler.Extraction;
using Metano.Compiler.IR;
using Metano.Tests.IR;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Metano.Tests;

/// <summary>
/// FR-117 (#867): a C# operator of a Temporal-backed type lowers to a runtime helper, never to
/// JavaScript arithmetic or identity on a Temporal object, and one with no helper reports
/// MS0076.
/// </summary>
public class TemporalOperatorTests
{
    [Test]
    [Arguments(
        "Temporal.PlainDateTime",
        "TimeSpan Apply(DateTime a, DateTime b) => a - b;",
        "durationFromTicks(dateTimeDifference(a, b))"
    )]
    [Arguments(
        "Temporal.PlainDateTime",
        "DateTime Apply(DateTime a, TimeSpan b) => a + b;",
        "addDateTimeTicks(a, durationTicks(b))"
    )]
    [Arguments(
        "Temporal.PlainDateTime",
        "DateTime Apply(DateTime a, TimeSpan b) => a - b;",
        "addDateTimeTicks(a, -durationTicks(b))"
    )]
    [Arguments(
        "Temporal.ZonedDateTime",
        "TimeSpan Apply(DateTimeOffset a, DateTimeOffset b) => a - b;",
        "durationFromTicks(dateTimeDifference(a, b))"
    )]
    [Arguments(
        "Temporal.ZonedDateTime",
        "DateTimeOffset Apply(DateTimeOffset a, TimeSpan b) => a + b;",
        "addDateTimeTicks(a, durationTicks(b))"
    )]
    [Arguments(
        "Temporal.ZonedDateTime",
        "DateTimeOffset Apply(DateTimeOffset a, TimeSpan b) => a - b;",
        "addDateTimeTicks(a, -durationTicks(b))"
    )]
    [Arguments(
        "Temporal.PlainTime",
        "TimeSpan Apply(TimeOnly a, TimeOnly b) => a - b;",
        "subtractTimeOnly(a, b)"
    )]
    [Arguments(
        "Temporal.Duration",
        "TimeSpan Apply(TimeSpan a, TimeSpan b) => a + b;",
        "addTimeSpan(a, b)"
    )]
    [Arguments(
        "Temporal.Duration",
        "TimeSpan Apply(TimeSpan a, TimeSpan b) => a - b;",
        "addTimeSpan(a, b, true)"
    )]
    [Arguments("Temporal.Duration", "TimeSpan Apply(TimeSpan a) => -a;", "negateTimeSpan(a)")]
    [Arguments("Temporal.Duration", "TimeSpan Apply(TimeSpan a) => +a;", "return a;")]
    [Arguments(
        "Temporal.Duration",
        "TimeSpan Apply(TimeSpan a, double f) => a * f;",
        "scaleTimeSpan(a, f)"
    )]
    [Arguments(
        "Temporal.Duration",
        "TimeSpan Apply(double f, TimeSpan a) => f * a;",
        "multiplyByTimeSpan(f, a)"
    )]
    [Arguments(
        "Temporal.Duration",
        "TimeSpan Apply(TimeSpan a, double f) => a / f;",
        "scaleTimeSpan(a, f, true)"
    )]
    [Arguments(
        "Temporal.Duration",
        "double Apply(TimeSpan a, TimeSpan b) => a / b;",
        "timeSpanRatio(a, b)"
    )]
    [Arguments(
        "Temporal.PlainDateTime",
        "bool Apply(DateTime a, DateTime b) => a == b;",
        "valueEquals(a, b)"
    )]
    [Arguments(
        "Temporal.PlainDateTime",
        "bool Apply(DateTime a, DateTime b) => a != b;",
        "!valueEquals(a, b)"
    )]
    [Arguments(
        "Temporal.PlainDate",
        "bool Apply(DateOnly a, DateOnly b) => a == b;",
        "valueEquals(a, b)"
    )]
    [Arguments(
        "Temporal.PlainTime",
        "bool Apply(TimeOnly a, TimeOnly b) => a != b;",
        "!valueEquals(a, b)"
    )]
    [Arguments(
        "Temporal.Duration",
        "bool Apply(TimeSpan a, TimeSpan b) => a == b;",
        "valueEquals(a, b)"
    )]
    [Arguments(
        "Temporal.ZonedDateTime",
        "bool Apply(DateTimeOffset a, DateTimeOffset b) => a == b;",
        "dateTimeOffsetEquals(a, b)"
    )]
    [Arguments(
        "Temporal.ZonedDateTime",
        "bool Apply(DateTimeOffset? a, DateTimeOffset? b) => a != b;",
        "!dateTimeOffsetEquals(a, b)"
    )]
    [Arguments(
        "Temporal.PlainDateTime",
        "bool Apply(DateTime? a, DateTime? b) => a == b;",
        "valueEquals(a, b)"
    )]
    [Arguments("Temporal.PlainDateTime", "bool Apply(DateTime? a) => a == null;", "a == null")]
    [Arguments(
        "Temporal.PlainDateTime",
        "DateTime? Apply(DateTime? a, TimeSpan b) => a + b;",
        "a == null ? null : addDateTimeTicks(a, durationTicks(b))"
    )]
    [Arguments(
        "Temporal.PlainDateTime",
        "TimeSpan? Apply(DateTime? a, DateTime? b) => a - b;",
        "a == null || b == null ? null : durationFromTicks(dateTimeDifference(a, b))"
    )]
    [Arguments(
        "Temporal.Duration",
        "TimeSpan? Apply(TimeSpan? a) => -a;",
        "a == null ? null : negateTimeSpan(a)"
    )]
    public async Task Operator_UsesRuntimeHelper(
        string expectedTsType,
        string method,
        string expectedEmission
    )
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            using System;
            [assembly: TranspileAssembly]
            public static class Operators
            {
                public static {{method}}
            }
            """
        );

        var output = files["operators.ts"];

        await Assert.That(output).Contains($"a: {expectedTsType}");
        await Assert.That(output).Contains(expectedEmission);

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnmappedTemporalMember))
            .IsEmpty();
    }

    [Test]
    public async Task CompoundAssignment_StoresTheHelperResult()
    {
        var files = TranspileHelper.Transpile(
            """
            using System;
            [assembly: TranspileAssembly]
            public class Schedule
            {
                public DateTime Start { get; set; }

                public TimeSpan Shift(TimeSpan span, TimeSpan total, TimeSpan? maybe)
                {
                    Start += span;
                    Start -= span;
                    total += span;
                    total -= span;
                    total *= 2;
                    total /= 2;
                    maybe += span;

                    return total;
                }
            }
            """
        );

        var output = files["schedule.ts"];

        await Assert
            .That(output)
            .Contains("this.start = addDateTimeTicks(this.start, durationTicks(span))");

        await Assert
            .That(output)
            .Contains("this.start = addDateTimeTicks(this.start, -durationTicks(span))");

        await Assert.That(output).Contains("total = addTimeSpan(total, span)");
        await Assert.That(output).Contains("total = addTimeSpan(total, span, true)");
        await Assert.That(output).Contains("total = scaleTimeSpan(total, 2)");
        await Assert.That(output).Contains("total = scaleTimeSpan(total, 2, true)");

        await Assert
            .That(output)
            .Contains("maybe = maybe == null ? null : addTimeSpan(maybe, span)");
    }

    [Test]
    public async Task ElapsedDays_ReadsTheTimeSpanTheOperatorReturns()
    {
        var files = TranspileHelper.Transpile(
            """
            using System;
            [assembly: TranspileAssembly]
            public static class Operators
            {
                public static long Ticks(DateTime a, DateTime b) => (a - b).Ticks;
            }
            """
        );

        await Assert
            .That(files["operators.ts"])
            .Contains("durationTicks(durationFromTicks(dateTimeDifference(a, b)))");
    }

    [Test]
    [Arguments("public static DateTimeOffset Apply(DateTime a) => a;")]
    [Arguments("public static DateTimeOffset Apply(DateTime a) => (DateTimeOffset)a;")]
    [Arguments("public static bool Apply(DateTimeOffset a, DateTime b) => a == b;")]
    public async Task DateTimeToOffsetConversion_ReportsDiagnostic(string method)
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            using System;
            [assembly: TranspileAssembly]
            public static class Operators
            {
                {{method}}
            }
            """
        );

        await Assert
            .That(
                diagnostics.Count(d =>
                    d.Code == DiagnosticCodes.UnmappedTemporalMember
                    && d.Message.Contains("System.DateTimeOffset.op_Implicit")
                )
            )
            .IsEqualTo(1);

        await Assert.That(files["operators.ts"]).Contains("op_Implicit(");
    }

    [Test]
    [Arguments("public static DateTimeOffset Apply(DateTime? a, DateTimeOffset b) => a ?? b;")]
    [Arguments(
        "public static void Apply(DateTime[] all) { foreach (DateTimeOffset o in all) { } }"
    )]
    [Arguments("public static bool Apply(DateTime a, DateTimeOffset b) => (a, 1) == (b, 1);")]
    [Arguments("public static bool Apply(DateTime a, DateTimeOffset b) => (a) == b;")]
    [Arguments("public static DateTimeOffset Apply(DateTime a) => (a);")]
    [Arguments("public static DateTimeOffset Apply(DateTime a) => checked(a);")]
    [Arguments("public static DateTimeOffset Apply(DateTime a) => a!;")]
    [Arguments("public static DateTimeOffset Apply(DateTime a, TimeSpan s) => (a + s);")]
    public async Task ConversionOnTheParentOperation_ReportsOneDiagnostic(string method)
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            using System;
            [assembly: TranspileAssembly]
            public static class Operators
            {
                {{method}}
            }
            """
        );

        await Assert
            .That(diagnostics.Count(d => d.Code == DiagnosticCodes.UnmappedTemporalMember))
            .IsEqualTo(1);

        await Assert.That(files["operators.ts"].Split("op_Implicit(").Length).IsEqualTo(2);
    }

    [Test]
    public async Task QueryableTree_ReportsEachTemporalOperator()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System;
            using System.Linq;
            [assembly: TranspileAssembly]
            public static class Operators
            {
                public static IQueryable<DateTime> Recent(
                    IQueryable<DateTime> all,
                    DateTime since,
                    TimeSpan window
                ) => all.Where(at => at - since < window && at != since);
            }
            """
        );

        var reported = diagnostics
            .Where(d => d.Code == DiagnosticCodes.UnmappedTemporalMember)
            .Select(d => d.Message.Split('\'')[1])
            .Order(StringComparer.Ordinal);

        await Assert
            .That(string.Join(", ", reported))
            .IsEqualTo(
                "System.DateTime.op_Inequality, System.DateTime.op_Subtraction, "
                    + "System.TimeSpan.op_LessThan"
            );
    }

    [Test]
    public async Task TupleEquality_ComparesTemporalElementsByValue()
    {
        var result = TranspileHelper.Transpile(
            """
            using System;
            [assembly: TranspileAssembly]
            public static class Operators
            {
                public static bool Same(DateTime a, TimeSpan s, DateTimeOffset o) =>
                    (a, s, o) == (a, s, o);
            }
            """
        );

        await Assert
            .That(result["operators.ts"])
            .Contains("valueEquals(a, a) && valueEquals(s, s) && dateTimeOffsetEquals(o, o)");
    }

    [Test]
    public async Task MethodGroup_IsNotTakenForAConversionOperator()
    {
        var result = TranspileHelper.Transpile(
            """
            using System;
            [assembly: TranspileAssembly]
            public static class Operators
            {
                public static Func<TimeSpan, TimeSpan> Adder(TimeSpan a) => a.Add;
            }
            """
        );

        await Assert.That(result["operators.ts"]).Contains("return delegateBind(a, a.add);");
        await Assert.That(result["operators.ts"]).DoesNotContain("Temporal.Duration.add(");
    }

    [Test]
    [Arguments("static (DateTimeOffset, int) Apply() => Source();")]
    [Arguments("static (DateTimeOffset, int)? Apply() => Source();")]
    [Arguments("static ((DateTimeOffset, int), int) Apply() => Nested();")]
    [Arguments("static void Apply() { (DateTimeOffset, int) t = Source(); }")]
    [Arguments("static (DateTimeOffset, int) Apply() => ((DateTimeOffset, int))Source();")]
    [Arguments("static (DateTimeOffset, int) Apply(bool c) => c ? Source() : Source();")]
    [Arguments(
        "static (DateTimeOffset, int) Apply((DateTime, int)? m) => m ?? (default(DateTimeOffset), 0);"
    )]
    [Arguments(
        "static void Apply() => Take(Source()); static void Take((DateTimeOffset, int) t) { }"
    )]
    [Arguments("static void Apply() { (DateTimeOffset a, int b) = Source(); }")]
    [Arguments("static void Apply() { DateTimeOffset a; int b; (a, b) = Source(); }")]
    [Arguments("static void Apply(Stamp stamp) { (DateTimeOffset a, int b) = stamp; }")]
    [Arguments("static void Apply() { ((DateTimeOffset a, int b), int c) = (Source(), 1); }")]
    [Arguments("static void Apply() { ((DateTimeOffset, int) p, int c) = (Source(), 1); }")]
    [Arguments(
        "static void Apply(List<(DateTime, int)> all) { foreach ((DateTimeOffset a, int b) in all) { } }"
    )]
    [Arguments(
        "static void Apply(List<(DateTime, int)> all) { foreach ((DateTimeOffset, int) p in all) { } }"
    )]
    [Arguments("static DateTimeOffset[] Apply(DateTime[] all) => [.. all];")]
    [Arguments("static (DateTimeOffset, int)[] Apply(List<(DateTime, int)> all) => [.. all];")]
    public async Task ElementConversion_ReportsOneDiagnostic(string members)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            using System;
            using System.Collections.Generic;
            [assembly: TranspileAssembly]
            public record Stamp(DateTime At, int Order);
            public static class Operators
            {
                static (DateTime, int) Source() => (DateTime.UnixEpoch, 0);
                static ((DateTime, int), int) Nested() => (Source(), 0);
                {{members}}
            }
            """
        );

        var reported = diagnostics
            .Where(d =>
                d.Code == DiagnosticCodes.UnmappedTemporalMember
                && d.Message.Contains("System.DateTimeOffset.op_Implicit")
            )
            .ToList();

        await Assert.That(reported.Count).IsEqualTo(1);
        await Assert.That(reported[0].Location!.IsInSource).IsTrue();
    }

    [Test]
    public async Task CastTupleLiteral_ReportsOnlyTheEmittedConversion()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System;
            [assembly: TranspileAssembly]
            public static class Operators
            {
                public static (DateTimeOffset, int) Apply(DateTime a) =>
                    ((DateTimeOffset, int))(a, 1);
            }
            """
        );

        await Assert
            .That(diagnostics.Count(d => d.Code == DiagnosticCodes.UnmappedTemporalMember))
            .IsEqualTo(1);
    }

    [Test]
    public async Task CoreIr_NamesTheCSharpTypeAsTheOperatorReceiver()
    {
        var compilation = IrTestHelper.Compile(
            """
            public static class Operators
            {
                public static TimeSpan Apply(TimeSpan a, TimeSpan b) => a + b;
            }
            """
        );
        var tree = compilation.SyntaxTrees.Single();
        var body = tree.GetRoot()
            .DescendantNodes()
            .OfType<ArrowExpressionClauseSyntax>()
            .Single()
            .Expression;
        var extractor = new IrExpressionExtractor(
            compilation.GetSemanticModel(tree),
            new IrExtractionContext { LowersTemporalOperators = true }
        );

        var call = (IrCallExpression)extractor.Extract(body);
        var receiver = (IrTypeReference)((IrMemberAccess)call.Target).Target;

        await Assert.That(receiver.Name).IsEqualTo(nameof(TimeSpan));
        await Assert.That(receiver.Namespace).IsEqualTo(nameof(System));
    }

    [Test]
    public async Task DartTarget_KeepsTheNativeOperator()
    {
        var (files, _) = DartTranspileHelper.Transpile(
            """
            using System;
            [assembly: TranspileAssembly]
            public static class Operators
            {
                public static TimeSpan Apply(TimeSpan a, TimeSpan b) => a + b;
            }
            """
        );

        await Assert.That(string.Join("\n", files.Values)).Contains("a + b");
    }
}
