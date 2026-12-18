using Metano.Annotations;
using Metano.Compiler.Diagnostics;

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

        await Assert.That(result["operators.ts"]).Contains("return a.add.bind(a);");
        await Assert.That(result["operators.ts"]).DoesNotContain("Temporal.Duration.add(");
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
