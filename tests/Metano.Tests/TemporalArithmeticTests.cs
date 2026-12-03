using Metano.Compiler.Diagnostics;
using Metano.Compiler.IR;
using Metano.Compiler.TypeScript.Bridge;

namespace Metano.Tests;

public class TemporalArithmeticTests
{
    [Test]
    public async Task UnmappedTemporalDiagnostic_UsesStableCode()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System;
            [assembly: TranspileAssembly]
            public static class Arithmetic
            {
                public static string Text(DateTime date) => date.ToLongDateString();
            }
            """
        );

        await Assert.That(diagnostics.Single().Code).IsEqualTo("MS0076");
    }

    [Test]
    public async Task MemberCallee_KeepsMaterializedCallPrelude()
    {
        var owner = new IrTypeReference("Factory");

        var declaringType = new IrNamedTypeRef(
            "Factory",
            Semantics: new IrNamedTypeSemantics(IrNamedTypeKind.Class, IsTranspilable: true)
        );

        var callee = new IrMemberAccess(new IrIdentifier("discarded"), "Invoke")
        {
            BoundStaticCall = new IrBoundStaticCall(
                owner,
                declaringType,
                IsContainerless: false,
                HasExtensionMembers: false,
                MaterializedCall: new IrCallExpression(new IrIdentifier("createDelegate"), [])
            ),
        };

        var mapped = IrToTsExpressionBridge.Map(
            new IrCallExpression(callee, []),
            IrToTsBridgeContext.For(null)
        );

        var text = new Metano.Compiler.TypeScript.Printer().PrintExpressionFragment(mapped);

        await Assert.That(text).Contains("createDelegate()");
        await Assert.That(text).DoesNotContain("discarded");
    }

    [Test]
    [Arguments("DateOnly")]
    [Arguments("DateTime")]
    public async Task UnmappedTemporalMethodGroup_ReportsOneDiagnostic(string type)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            using System;
            [assembly: TranspileAssembly]
            public static class Arithmetic
            {
                public static Func<string> Text({{type}} date) => date.ToLongDateString;
            }
            """
        );

        await Assert
            .That(diagnostics.Count(d => d.Code == DiagnosticCodes.UnmappedTemporalMember))
            .IsEqualTo(1);
    }

    [Test]
    public async Task UnmappedTemporalInvocation_ReportsOneDiagnostic()
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            """
            using System;
            [assembly: TranspileAssembly]
            public static class Arithmetic
            {
                public static string Text(DateTime date) => date.ToLongDateString();
            }
            """
        );

        await Assert
            .That(diagnostics.Count(d => d.Code == DiagnosticCodes.UnmappedTemporalMember))
            .IsEqualTo(1);
    }

    [Test]
    [Arguments("DateOnly")]
    [Arguments("TimeOnly")]
    [Arguments("DateTime")]
    public async Task TypedEquals_UsesNativeMappingWithoutWarning(string type)
    {
        var (files, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            using System;
            [assembly: TranspileAssembly]
            public static class Arithmetic
            {
                public static bool Equal({{type}} left, {{type}} right) => left.Equals(right);
            }
            """
        );

        await Assert.That(files["arithmetic.ts"]).Contains("left.equals(right)");

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnmappedTemporalMember))
            .IsEmpty();
    }

    [Test]
    [Arguments("DateOnly", true)]
    [Arguments("TimeOnly", true)]
    [Arguments("DateTime", true)]
    [Arguments("DateTimeOffset", true)]
    [Arguments("TimeSpan", false)]
    public async Task ParameterlessToString_DiagnosesOnlyUnmappedText(string type, bool warns)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            using System;
            [assembly: TranspileAssembly]
            public static class Arithmetic
            {
                public static string Text({{type}} value) => value.ToString();
            }
            """
        );

        await Assert
            .That(diagnostics.Any(d => d.Code == DiagnosticCodes.UnmappedTemporalMember))
            .IsEqualTo(warns);
    }

    [Test]
    [Arguments("DateOnly", "FromDateTime(new DateTime(2024, 1, 1))")]
    [Arguments("TimeOnly", "FromDateTime(new DateTime(2024, 1, 1))")]
    [Arguments("DateTime", "FromFileTimeUtc(0)")]
    [Arguments("DateTimeOffset", "FromUnixTimeSeconds(0)")]
    [Arguments("TimeSpan", "FromHours(2, 30)")]
    [Arguments("DateOnly", "MinValue")]
    [Arguments("DateTime", "MaxValue")]
    public async Task UnmappedStaticTemporalMember_ReportsDiagnostic(string type, string operation)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            using System;
            [assembly: TranspileAssembly]
            public static class Arithmetic
            {
                public static object Apply() => {{type}}.{{operation}};
            }
            """
        );

        await Assert
            .That(diagnostics.Any(d => d.Code == DiagnosticCodes.UnmappedTemporalMember))
            .IsTrue();
    }

    [Test]
    public async Task UtcNow_UsesUtcZone()
    {
        var files = TranspileHelper.Transpile(
            """
            using System;
            [assembly: TranspileAssembly]
            public static class Arithmetic
            {
                public static DateTimeOffset Now() => DateTimeOffset.UtcNow;
            }
            """
        );

        await Assert
            .That(files["arithmetic.ts"])
            .Contains("Temporal.Now.zonedDateTimeISO(\"UTC\")");
    }

    [Test]
    [Arguments("DateOnly", "AddDays(1)", "addCalendarUnits(value, 1, \"days\")")]
    [Arguments("DateOnly", "AddMonths(1)", "addCalendarUnits(value, 1, \"months\")")]
    [Arguments("DateOnly", "AddYears(-1)", "addCalendarUnits(value, -1, \"years\")")]
    [Arguments("DateTime", "AddMonths(1)", "addCalendarUnits(value, 1, \"months\")")]
    [Arguments("DateTime", "AddYears(-1)", "addCalendarUnits(value, -1, \"years\")")]
    [Arguments("DateTimeOffset", "AddMonths(1)", "addCalendarUnits(value, 1, \"months\")")]
    [Arguments("DateTimeOffset", "AddYears(1)", "addCalendarUnits(value, 1, \"years\")")]
    [Arguments("DateTime", "AddHours(1.5)", "addDateTimeUnits(value, 1.5, 36000000000)")]
    [Arguments("DateTime", "AddDays(0.5)", "addDateTimeUnits(value, 0.5, 864000000000)")]
    [Arguments("DateTime", "AddMinutes(0.5)", "addDateTimeUnits(value, 0.5, 600000000)")]
    [Arguments("DateTime", "AddSeconds(0.5)", "addDateTimeUnits(value, 0.5, 10000000)")]
    [Arguments("DateTime", "AddMilliseconds(0.5)", "addDateTimeUnits(value, 0.5, 10000)")]
    [Arguments("DateTime", "AddMicroseconds(0.5)", "addDateTimeUnits(value, 0.5, 10)")]
    [Arguments("DateTimeOffset", "AddDays(0.5)", "addDateTimeUnits(value, 0.5, 864000000000)")]
    [Arguments("DateTimeOffset", "AddHours(0.5)", "addDateTimeUnits(value, 0.5, 36000000000)")]
    [Arguments("DateTimeOffset", "AddMinutes(0.5)", "addDateTimeUnits(value, 0.5, 600000000)")]
    [Arguments("DateTimeOffset", "AddSeconds(0.5)", "addDateTimeUnits(value, 0.5, 10000000)")]
    [Arguments("DateTimeOffset", "AddMilliseconds(0.5)", "addDateTimeUnits(value, 0.5, 10000)")]
    [Arguments("DateTimeOffset", "AddMicroseconds(0.5)", "addDateTimeUnits(value, 0.5, 10)")]
    [Arguments("DateTime", "AddTicks(1)", "addDateTimeTicks(value, 1n)")]
    [Arguments("DateTimeOffset", "AddTicks(1)", "addDateTimeTicks(value, 1n)")]
    [Arguments(
        "DateTime",
        "Add(TimeSpan.Zero)",
        "addDateTimeTicks(value, durationTicks(timeSpanZero))"
    )]
    [Arguments(
        "DateTimeOffset",
        "Add(TimeSpan.Zero)",
        "addDateTimeTicks(value, durationTicks(timeSpanZero))"
    )]
    [Arguments(
        "DateTime",
        "Subtract(TimeSpan.Zero)",
        "addDateTimeTicks(value, -durationTicks(timeSpanZero))"
    )]
    [Arguments(
        "DateTimeOffset",
        "Subtract(TimeSpan.Zero)",
        "addDateTimeTicks(value, -durationTicks(timeSpanZero))"
    )]
    [Arguments(
        "DateTime",
        "Subtract(value)",
        "durationFromTicks(dateTimeDifference(value, value))"
    )]
    [Arguments(
        "DateTimeOffset",
        "Subtract(value)",
        "durationFromTicks(dateTimeDifference(value, value))"
    )]
    [Arguments("TimeOnly", "Add(TimeSpan.Zero)", "addTimeOnly(value, timeSpanZero)")]
    [Arguments("TimeOnly", "AddHours(1.5)", "addTimeOnlyUnits(value, 1.5, 36000000000)")]
    [Arguments("TimeOnly", "AddMinutes(-0.5)", "addTimeOnlyUnits(value, -0.5, 600000000)")]
    [Arguments("TimeSpan", "Negate()", "negateTimeSpan(value)")]
    [Arguments("TimeSpan", "Duration()", "absoluteTimeSpan(value)")]
    [Arguments("TimeSpan", "Multiply(1.5)", "scaleTimeSpan(value, 1.5)")]
    [Arguments("TimeSpan", "Add(value)", "addTimeSpan(value, value)")]
    [Arguments("TimeSpan", "Subtract(value)", "addTimeSpan(value, value, true)")]
    [Arguments("TimeSpan", "Divide(1.5)", "scaleTimeSpan(value, 1.5, true)")]
    [Arguments("TimeSpan", "Divide(value)", "timeSpanRatio(value, value)")]
    public async Task Arithmetic_UsesDeclarativeMappings(string type, string operation, string call)
    {
        var files = TranspileHelper.Transpile(
            $$"""
            using System;
            [assembly: TranspileAssembly]
            public static class Arithmetic
            {
                public static object Apply({{type}} value) => value.{{operation}};
            }
            """
        );

        await Assert.That(files["arithmetic.ts"]).Contains(call);
    }

    [Test]
    [Arguments("DateOnly", "ToDateTime(new TimeOnly(1, 0))")]
    [Arguments("DateOnly", "DayOfWeek")]
    [Arguments("DateTime", "ToFileTime()")]
    [Arguments("DateTime", "TimeOfDay")]
    [Arguments("DateTimeOffset", "ToUnixTimeSeconds()")]
    [Arguments("DateTimeOffset", "Offset")]
    [Arguments("TimeOnly", "IsBetween(new TimeOnly(1, 0), new TimeOnly(2, 0))")]
    [Arguments("TimeOnly", "AddHours(1, out _)")]
    [Arguments("TimeSpan", "TotalSeconds")]
    [Arguments("DateOnly", "CompareTo(value)")]
    [Arguments("TimeOnly", "CompareTo(value)")]
    [Arguments("DateTime", "CompareTo(value)")]
    [Arguments("DateTimeOffset", "CompareTo(value)")]
    [Arguments("TimeSpan", "CompareTo(value)")]
    [Arguments("DateTimeOffset", "Equals(value)")]
    public async Task UnmappedTemporalMember_ReportsDiagnostic(string type, string operation)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            using System;
            [assembly: TranspileAssembly]
            public static class Arithmetic
            {
                public static object Apply({{type}} value) => value.{{operation}};
            }
            """
        );

        await Assert
            .That(diagnostics.Any(d => d.Code == DiagnosticCodes.UnmappedTemporalMember))
            .IsTrue();
    }

    [Test]
    [Arguments("DateOnly", "Year")]
    [Arguments("TimeOnly", "Minute")]
    [Arguments("DateTime", "DayOfYear")]
    [Arguments("DateTimeOffset", "Hour")]
    [Arguments("TimeSpan", "Seconds")]
    public async Task MatchingTemporalProperty_DoesNotReportDiagnostic(string type, string property)
    {
        var (_, diagnostics) = TranspileHelper.TranspileWithDiagnostics(
            $$"""
            using System;
            [assembly: TranspileAssembly]
            public static class Arithmetic
            {
                public static object Apply({{type}} value) => value.{{property}};
            }
            """
        );

        await Assert
            .That(diagnostics.Where(d => d.Code == DiagnosticCodes.UnmappedTemporalMember))
            .IsEmpty();
    }
}
